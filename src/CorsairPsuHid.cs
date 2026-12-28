using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    internal sealed class CorsairPsuHid : ICorsairPsuTransport
    {
        internal bool AllowShared { get; set; }
        readonly Stopwatch discoveryClock = Stopwatch.StartNew();
        readonly Func<ushort, IEnumerable<HidInfo>> enumerate;
        HidInfo endpoint;
        long discoverAfter;

        public CorsairPsuHid() : this(vendor => Hid.Enumerate(vendor)) { }

        internal CorsairPsuHid(Func<ushort, IEnumerable<HidInfo>> enumerate)
        {
            this.enumerate = enumerate;
        }

        // A process check avoids interrupting known pollers between their HID opens.
        // The exclusive Windows handle is the second check, including unknown owners.
        static readonly HashSet<string> owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "HWiNFO",
            "HWiNFO32",
            "HWiNFO64",
            "iCUE",
            "Corsair.Service",
            "Corsair.Service.CpuIdRemote",
            "CorsairLink4",
            "CorsairLink4.Service",
            "LibreHardwareMonitor",
            "OpenHardwareMonitor",
            "FanControl",
            "AIDA64",
            "AIDA64.Business",
            "SIV64X",
            "SIV32X",
            "liquidctl",
        };

        internal static bool KnownOwner(string name)
        {
            return owners.Contains(name);
        }

        internal static bool Matches(HidInfo info)
        {
            return info != null
                && info.Vid == CorsairPsuSource.VendorId
                && CorsairPsuSource.Identify(info.Pid) != null
                && info.UsagePage == 0xff00
                && info.Usage == 1
                && info.InputLength == 65
                && info.OutputLength == 65
                && info.FeatureLength == 0
                && !String.IsNullOrWhiteSpace(Hid.InstanceFromPath(info.Path));
        }

        static bool IsStreamDeckFeedReader(Process process)
        {
            if (!String.Equals(process.ProcessName, "hwinfo", StringComparison.OrdinalIgnoreCase))
                return false;
            try
            {
                string reader = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Elgato\StreamDeck\Plugins\com.exension.hwinfo.sdPlugin\hwinfo.exe"
                );
                return String.Equals(process.MainModule.FileName, reader, StringComparison.OrdinalIgnoreCase);
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        internal void ForgetEndpoint()
        {
            endpoint = null;
        }

        internal HidInfo FindEndpoint(ushort vendor, long now, bool force = false)
        {
            if (!force && endpoint != null && now < discoverAfter)
                return endpoint;
            ForgetEndpoint();
            var devices = enumerate(vendor).Where(Matches).Take(2).ToArray();
            if (devices.Length == 0)
                throw new IOException("No supported Corsair PSU USB interface detected");
            if (devices.Length > 1)
                throw new IOException("Multiple Corsair PSU interfaces found. Connect one PSU for USB telemetry");
            endpoint = devices[0];
            discoverAfter = now + 5000;
            return endpoint;
        }

        public ICorsairPsuLease TryAcquireUnique(ushort vendor, TimeSpan timeout)
        {
            if (vendor != CorsairPsuSource.VendorId)
                return null;
            var clock = Stopwatch.StartNew();
            var processes = Process.GetProcesses();
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (KnownOwner(process.ProcessName) && !IsStreamDeckFeedReader(process))
                            throw new IOException("PSU monitor already running: " + process.ProcessName);
                    }
                    catch (InvalidOperationException) { }
                }
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
            var device = FindEndpoint(vendor, discoveryClock.ElapsedMilliseconds);
            if (clock.Elapsed >= timeout)
                throw new TimeoutException();
            try
            {
                return new Lease(device, Hid.OpenExclusive(device), null);
            }
            catch (Win32Exception e)
            {
                ForgetEndpoint();
                if (!AllowShared || e.NativeErrorCode != 32 || clock.Elapsed >= timeout)
                    throw;
            }
            // Revalidate the unique interface before falling back to opt-in shared access.
            var sharedDevice = FindEndpoint(vendor, discoveryClock.ElapsedMilliseconds, true);
            if (!String.Equals(sharedDevice.Path, device.Path, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Corsair PSU changed during discovery; retrying on the next sample.");
            // Cooperative serialization for EmberRGB clients only. Other vendors may not use this mutex.
            var mutex = new Mutex(false, @"Global\EmberRGB-CorsairPsu-Telemetry-v1");
            bool locked = false,
                leased = false;
            try
            {
                try
                {
                    locked = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    locked = true;
                }
                if (!locked)
                    throw new IOException("Another EmberRGB session is reading the PSU");
                if (clock.Elapsed >= timeout)
                    throw new TimeoutException();
                var lease = new Lease(sharedDevice, Hid.OpenSharedMonitoring(sharedDevice), mutex);
                leased = true;
                return lease;
            }
            finally
            {
                if (!leased)
                {
                    if (locked)
                        mutex.ReleaseMutex();
                    mutex.Dispose();
                }
            }
        }

        sealed class Lease : ICorsairPsuLease
        {
            readonly FileStream stream;
            readonly SafeFileHandle handle;
            readonly Mutex mutex;
            public ushort VendorId
            {
                get { return CorsairPsuSource.VendorId; }
            }
            public ushort ProductId
            {
                get { return product; }
            }
            public string DeviceKey { get; private set; }

            [DllImport("hid.dll")]
            static extern bool HidD_FlushQueue(SafeFileHandle file);

            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool CancelIoEx(SafeFileHandle file, IntPtr request);

            readonly ushort product;
            bool initialized;

            internal Lease(HidInfo device, FileStream stream, Mutex mutex)
            {
                product = device.Pid;
                DeviceKey = Hid.InstanceFromPath(device.Path).ToUpperInvariant();
                this.stream = stream;
                this.mutex = mutex;
                handle = stream.SafeFileHandle;
            }

            void Wait(Task operation, Stopwatch clock, TimeSpan timeout)
            {
                var left = timeout - clock.Elapsed;
                if (
                    left > TimeSpan.Zero
                    && Task.WhenAny(operation, Task.Delay(left)).GetAwaiter().GetResult() == operation
                )
                {
                    operation.GetAwaiter().GetResult();
                    return;
                }
                CancelIoEx(handle, IntPtr.Zero);
                operation.ContinueWith(
                    t =>
                    {
                        var ignored = t.Exception;
                    },
                    TaskContinuationOptions.OnlyOnFaulted
                );
                throw new TimeoutException("Corsair PSU HID transaction timed out.");
            }

            byte[] Report(byte[] request, Stopwatch clock, TimeSpan timeout)
            {
                Wait(stream.WriteAsync(request, 0, request.Length), clock, timeout);
                var reply = new byte[65];
                var read = stream.ReadAsync(reply, 0, reply.Length);
                Wait(read, clock, timeout);
                if (read.Result != reply.Length)
                    throw new IOException("Incomplete Corsair PSU HID report.");
                return reply;
            }

            public byte[] Exchange(byte[] request, TimeSpan timeout)
            {
                if (
                    request == null
                    || request.Length != 65
                    || request[0] != 0
                    || request[1] != 3
                    || !CorsairPsuSource.IsQuery(request[2])
                    || request.Skip(3).Any(b => b != 0)
                )
                    throw new IOException("Unsupported Corsair PSU query.");
                var clock = Stopwatch.StartNew();
                if (!HidD_FlushQueue(handle))
                    throw new IOException("Cannot clear old Corsair PSU reports.");
                if (initialized)
                    return Report(request, clock, timeout);
                // The pinned LibreHardwareMonitor protocol initializes telemetry with a
                // swapped command/length report. No rail selector or control is sent.
                var init = new byte[65];
                init[1] = 0xfe;
                init[2] = 3;
                var ack = Report(init, clock, timeout);
                if (ack[0] != 0 || ack[1] != 0xfe || ack[2] != 3)
                    throw new IOException("Corsair PSU initialization was not acknowledged.");
                initialized = true;
                return Report(request, clock, timeout);
            }

            public void Dispose()
            {
                try
                {
                    stream.Dispose();
                }
                finally
                {
                    if (mutex != null)
                    {
                        mutex.ReleaseMutex();
                        mutex.Dispose();
                    }
                }
            }
        }
    }
}
