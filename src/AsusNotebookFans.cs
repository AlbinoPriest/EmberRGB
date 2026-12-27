using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    // ASUS System Control Interface device-status reads for GA402RK. Only these
    // three telemetry endpoints are accepted and the device handle is read-only.
    internal sealed class AsusNotebookFans : IDisposable
    {
        internal enum Endpoint : uint
        {
            CpuFan = 0x00110013,
            GpuFan = 0x00110014,
            CpuTemperature = 0x00120094,
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(
            string path,
            uint access,
            uint share,
            IntPtr security,
            uint creation,
            uint flags,
            IntPtr template
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(
            SafeFileHandle handle,
            uint code,
            byte[] input,
            uint inSize,
            [Out] byte[] output,
            uint outSize,
            out uint count,
            IntPtr overlapped
        );

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly byte[] output = new byte[16];
        SafeFileHandle handle;
        long nextRead;
        double? cpu,
            gpu,
            temperature;
        int lastDemand;

        internal static bool Supported(string model)
        {
            return AsusNotebookTelemetry.Supports(model);
        }

        internal static double? Decode(Endpoint field, uint value)
        {
            return AsusNotebookTelemetry.Decode((AsusNotebookTelemetry.Endpoint)field, value);
        }

        internal static byte[] StatusRequest(Endpoint endpoint)
        {
            if (
                endpoint != Endpoint.CpuFan
                && endpoint != Endpoint.GpuFan
                && endpoint != Endpoint.CpuTemperature
            )
                throw new ArgumentOutOfRangeException("endpoint");
            byte[] data = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(0x53545344u), 0, data, 0, 4); // DSTS
            Buffer.BlockCopy(BitConverter.GetBytes(8u), 0, data, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)endpoint), 0, data, 8, 4);
            return data;
        }

        double? Read(Endpoint endpoint)
        {
            uint length;
            if (
                !DeviceIoControl(
                    handle,
                    0x0022240c,
                    StatusRequest(endpoint),
                    16,
                    output,
                    (uint)output.Length,
                    out length,
                    IntPtr.Zero
                )
                || length < 4
            )
                return null;
            return Decode(endpoint, BitConverter.ToUInt32(output, 0));
        }

        public void Apply(
            MonitorSnapshot sample,
            string board,
            bool needCpu,
            bool needGpu,
            bool needTemperature
        )
        {
            int demand = (needCpu ? 1 : 0) | (needGpu ? 2 : 0) | (needTemperature ? 4 : 0);
            if (demand == 0 || !Supported(board))
            {
                Dispose();
                return;
            }
            long now = clock.ElapsedMilliseconds;
            if (lastDemand != demand)
            {
                nextRead = 0;
                lastDemand = demand;
            }
            if (now >= nextRead)
            {
                cpu = gpu = temperature = null;
                if (handle == null)
                    handle = CreateFile(@"\\.\ATKACPI", 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!handle.IsInvalid)
                {
                    if (needCpu)
                        cpu = Read(Endpoint.CpuFan);
                    if (needGpu)
                        gpu = Read(Endpoint.GpuFan);
                    if (needTemperature)
                        temperature = Read(Endpoint.CpuTemperature);
                }
                bool any = cpu.HasValue || gpu.HasValue || temperature.HasValue;
                if (!any)
                {
                    handle.Dispose();
                    handle = null;
                }
                nextRead = now + (any ? 3000 : 30000);
            }
            if (needCpu && cpu.HasValue)
            {
                sample.CpuFan = cpu;
                sample.CpuFanSource = "ASUS firmware · CPU fan tachometer (100 RPM increments)";
            }
            if (needGpu && gpu.HasValue)
            {
                sample.GpuFanIsChassis = true;
                sample.GpuFan = gpu;
                sample.GpuFanSource = "ASUS firmware · chassis GPU fan tachometer (100 RPM increments)";
            }
            if (needTemperature && temperature.HasValue)
            {
                sample.CpuTemperature = temperature;
                sample.CpuTemperatureSource = "ASUS firmware · CPU temperature";
            }
            if (cpu.HasValue || gpu.HasValue || temperature.HasValue)
                sample.SensorStatus =
                    sample.SensorStatus != null
                    && sample.SensorStatus.StartsWith("Live sensors · ", StringComparison.Ordinal)
                        ? sample.SensorStatus + " + ASUS firmware"
                        : "Live sensors · ASUS firmware";
        }

        public void Dispose()
        {
            if (handle != null)
            {
                handle.Dispose();
                handle = null;
            }
            cpu = gpu = temperature = null;
            nextRead = 0;
            lastDemand = 0;
        }
    }
}
