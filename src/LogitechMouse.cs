using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    // One foreground snapshot. No background reader, pairing, notification or configuration commands.
    internal sealed class PointerTelemetry
    {
        internal string Name, Source;
        internal int? Percent, Dpi, DpiY;
        internal double? ReportHz;
        static readonly int[] ExtendedRates = { 125, 250, 500, 1000, 2000, 4000, 8000 };
        internal bool Charging;
        internal PointingDevice Device;

        internal string Description
        {
            get
            {
                return Source + (Dpi.HasValue ? " · " + Dpi
                    + (DpiY.HasValue && DpiY != Dpi ? " × " + DpiY : "") + " DPI" : "")
                    + (ReportHz.HasValue ? " · " + ReportHz.Value.ToString("0.#") + " Hz" : "")
                    + (Charging ? " · Charging" : "");
            }
        }

        internal static PointerTelemetry Read(PointingInventory inventory, bool details)
        {
            var batteries = ReadAll(inventory, details).Where(d => d.Percent.HasValue).Take(2).ToArray();
            return batteries.Length == 1 ? batteries[0] : null;
        }

        internal static bool SameContainer(string left, string right)
        {
            Guid a, b;
            return Guid.TryParse(left, out a) && Guid.TryParse(right, out b) && a == b
                && a != Guid.Empty && a != new Guid("00000000-0000-0000-ffff-ffffffffffff");
        }

        internal static List<PointerTelemetry> ReadAll(PointingInventory inventory, bool details)
        {
            var readings = new List<PointerTelemetry>();
            if (inventory.Error != null)
                return readings;
            var devices = inventory.Devices.Where(d => !d.Touchpad && !d.ViperReceiver).ToArray();
            readings.AddRange(devices.Where(d => d.WindowsBattery.HasValue).Select(d => new PointerTelemetry
            {
                Device = d, Name = d.Name, Source = "Windows", Percent = d.WindowsBattery,
            }));
            var candidates = devices.Where(d => (d.Instance ?? "").IndexOf("VID_046D&PID_",
                StringComparison.OrdinalIgnoreCase) >= 0 && !d.WindowsBattery.HasValue).ToArray();
            if (candidates.Length == 0)
                return readings;
            if (!details && (inventory.HasReceiver || readings.Count > 1))
                return readings;

            var clock = Stopwatch.StartNew();
            int budget = details ? 900 : 450;
            List<HidInfo> interfaces;
            try
            {
                interfaces = Hid.Enumerate(0x046d);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return readings;
            }
            var endpoints = interfaces.Where(h => candidates.Any(d => Compatible(h, d.Instance)))
                .Select(h => new
                {
                    Hid = h, Container = WindowsPointingDevices.HidContainer(h),
                    Usb = WindowsPointingDevices.UsbHardwareNode(Hid.InstanceFromPath(h.Path)),
                }).ToArray();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var device in candidates)
            {
                if (clock.ElapsedMilliseconds >= budget)
                    break;
                var matching = endpoints.Where(h => Compatible(h.Hid, device.Instance)).ToArray();
                string usb = WindowsPointingDevices.UsbHardwareNode(device.Instance);
                var physical = matching.Where(h =>
                    usb != null && h.Usb != null ? String.Equals(usb, h.Usb, StringComparison.OrdinalIgnoreCase)
                        : SameContainer(device.Container, h.Container)).ToArray();
                // Older USB devices may lack usable container metadata. VID/PID alone is
                // sufficient only with one pointer and one endpoint for that product.
                var endpoint = physical.Length == 1 ? physical[0] : null;
                if (endpoint == null && physical.Length == 0 && matching.Length == 1
                    && (usb == null || matching[0].Usb == null)
                    && (String.IsNullOrEmpty(device.Container) || String.IsNullOrEmpty(matching[0].Container))
                    && candidates.Count(d => Compatible(matching[0].Hid, d.Instance)) == 1)
                    endpoint = matching[0];
                if (endpoint == null || !visited.Add(endpoint.Hid.Path))
                    continue;

                try
                {
                    using (var stream = Hid.OpenSharedMonitoring(endpoint.Hid))
                    {
                        Func<byte[], byte[]> exchange = request => Exchange(stream, clock, budget, request);
                        foreach (var telemetry in ReadSlots(exchange, details))
                        {
                            telemetry.Device = device;
                            readings.Add(telemetry);
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is TimeoutException || e is AggregateException
                        || e is System.ComponentModel.Win32Exception || e is UnauthorizedAccessException))
                        throw;
                }
            }
            return readings;
        }

        internal static IEnumerable<PointerTelemetry> ReadSlots(Func<byte[], byte[]> exchange, bool details)
        {
            var direct = Query(exchange, 0xff, details);
            if (direct != null)
            {
                yield return direct;
                yield break;
            }
            // HID++ 2.0 feature calls only. Receiver configuration and pairing are untouched.
            for (byte slot = 1; slot <= 6; ++slot)
            {
                var pointer = Query(exchange, slot, details);
                if (pointer != null)
                    yield return pointer;
            }
        }

        internal static bool Compatible(HidInfo h, string instance)
        {
            return h.Vid == 0x046d && (h.UsagePage == 0xff00 || h.UsagePage == 0xff43)
                && (byte)h.Usage == 2 && h.InputLength == 20 && h.OutputLength == 20 && h.FeatureLength == 0
                && instance.IndexOf("VID_046D&PID_" + h.Pid.ToString("X4"), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [DllImport("kernel32.dll")]
        static extern bool CancelIoEx(SafeFileHandle file, IntPtr request);

        static byte[] Exchange(FileStream stream, Stopwatch clock, int budget, byte[] request)
        {
            int remaining = budget - (int)clock.ElapsedMilliseconds;
            if (remaining <= 0)
                return null;
            var write = stream.WriteAsync(request, 0, request.Length);
            if (!write.Wait(Math.Min(remaining, 70)))
            {
                CancelIoEx(stream.SafeFileHandle, IntPtr.Zero);
                throw new IOException("HID++ write timed out.");
            }

            int deadline = Math.Min(budget, (int)clock.ElapsedMilliseconds + 65);
            for (int i = 0; i < 12 && clock.ElapsedMilliseconds < deadline; ++i)
            {
                var reply = new byte[20];
                var read = stream.ReadAsync(reply, 0, reply.Length);
                if (!read.Wait(Math.Max(0, deadline - (int)clock.ElapsedMilliseconds)))
                {
                    CancelIoEx(stream.SafeFileHandle, IntPtr.Zero);
                    // Wait for this read to drain before another slot can issue a request.
                    if (Task.WaitAny(new Task[] { read }, 20) < 0)
                        throw new IOException("HID++ read could not be cancelled.");
                    return null;
                }
                if (read.Result != 20 || reply[1] != request[1])
                    continue;
                if ((reply[2] == 0xff || reply[2] == 0x8f) && reply[3] == request[2] && reply[4] == request[3])
                    return null;
                if (reply[0] == 0x11 && reply[2] == request[2] && reply[3] == request[3])
                    return reply;
            }
            return null;
        }

        internal static PointerTelemetry Query(Func<byte[], byte[]> exchange, byte index, bool details)
        {
            int id = Environment.TickCount & 7;
            Func<byte, int, int, byte[]> get = (feature, function, args) =>
            {
                var request = new byte[20];
                request[0] = 0x11;
                request[1] = index;
                request[2] = feature;
                request[3] = (byte)((function << 4) | (1 + id++ % 15));
                request[4] = (byte)(args >> 16);
                request[5] = (byte)(args >> 8);
                request[6] = (byte)args;
                var reply = exchange(request);
                return reply != null && reply.Length == 20 && reply.Take(4).SequenceEqual(request.Take(4))
                    ? reply : null;
            };
            Func<int, byte> lookup = feature =>
            {
                var response = get(0, 0, feature << 8);
                return response == null || response[4] == 0xff ? (byte)0 : response[4];
            };

            byte token = (byte)(Environment.TickCount | 1);
            var ping = get(0, 1, token);
            if (ping == null || ping[4] < 2 || ping[4] > 4 || ping[6] != token)
                return null;
            byte identity = lookup(5);
            var kind = identity == 0 ? null : get(identity, 2, 0);
            if (kind == null || (kind[4] != 3 && kind[4] != 5))
                return null;
            var result = new PointerTelemetry
            {
                Name = kind[4] == 3 ? "Logitech mouse" : "Logitech trackball", Source = "Logitech HID++"
            };
            var length = get(identity, 0, 0);
            if (length != null && length[4] > 0 && length[4] <= 64)
            {
                byte[] name = new byte[length[4]];
                for (int offset = 0; offset < name.Length; offset += 16)
                {
                    var part = get(identity, 1, offset << 16);
                    if (part == null)
                        break;
                    Array.Copy(part, 4, name, offset, Math.Min(16, name.Length - offset));
                }
                string text = Encoding.UTF8.GetString(name).Trim();
                if (text.Length > 0 && !text.Any(Char.IsControl))
                    result.Name = text;
            }
            byte battery = lookup(0x1004);
            var caps = battery == 0 ? null : get(battery, 0, 0);
            bool unified = caps != null && (caps[5] & 2) != 0;
            if (!unified)
                battery = lookup(0x1000);
            var state = battery == 0 ? null : get(battery, unified ? 1 : 0, 0);
            if (state != null && state[4] <= 100 && (unified || state[4] > 0) && state[6] <= 3)
            {
                result.Percent = state[4];
                result.Charging = state[6] == 1 || state[6] == 2;
            }
            if (details)
                ReadMotion(result, lookup, get);
            return result;
        }

        static int? DpiValue(byte[] reply, int offset)
        {
            int current = (reply[offset] << 8) | reply[offset + 1];
            int fallback = (reply[offset + 2] << 8) | reply[offset + 3];
            int dpi = current == 0 ? fallback : current;
            return dpi == 0 || dpi == 0xffff ? (int?)null : dpi;
        }

        static void ReadMotion(PointerTelemetry result, Func<int, byte> lookup,
            Func<byte, int, int, byte[]> get)
        {
            // HID++ 2202 GetSensorDpi (5) and 8061 GetReportRate (2). Keep 2201/8060
            // available when a device lacks the corresponding extended reading.
            byte extendedDpi = lookup(0x2202);
            if (extendedDpi != 0)
            {
                var response = get(extendedDpi, 5, 0);
                if (response != null && response[4] == 0)
                {
                    result.Dpi = DpiValue(response, 5);
                    var capabilities = get(extendedDpi, 1, 0);
                    if (result.Dpi.HasValue && capabilities != null && (capabilities[6] & 1) != 0)
                        result.DpiY = DpiValue(response, 9);
                }
            }
            if (!result.Dpi.HasValue)
            {
                byte standardDpi = lookup(0x2201);
                var response = standardDpi == 0 ? null : get(standardDpi, 2, 0);
                if (response != null && response[4] == 0)
                    result.Dpi = DpiValue(response, 5);
            }

            byte extendedRate = lookup(0x8061);
            var rate = extendedRate == 0 ? null : get(extendedRate, 2, 0);
            if (rate != null && rate[4] < ExtendedRates.Length)
                result.ReportHz = ExtendedRates[rate[4]];
            else
            {
                byte standardRate = lookup(0x8060);
                var interval = standardRate == 0 ? null : get(standardRate, 1, 0);
                if (interval != null && interval[4] >= 1 && interval[4] <= 8)
                    result.ReportHz = 1000.0 / interval[4];
            }
        }
    }
}
