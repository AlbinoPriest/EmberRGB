using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace EmberRGB
{
    // The transport must identify exactly one endpoint, hold exclusive ownership
    // through the exchange, and discard pending/stale replies on failure.
    internal interface ICorsairPsuTransport
    {
        ICorsairPsuLease TryAcquireUnique(ushort vendor, TimeSpan timeout);
    }

    internal interface ICorsairPsuLease : IDisposable
    {
        ushort VendorId { get; }
        ushort ProductId { get; }
        string DeviceKey { get; }
        byte[] Exchange(byte[] request, TimeSpan timeout);
    }

    internal sealed class CorsairPsuSource
    {
        internal const ushort VendorId = 0x1B1C,
            ProductId = 0x1C0D;
        internal const string Provider = "Corsair HID";
        // USB IDs from LHM 0.9.6 CorsairPsuGroup and liquidctl corsair_hid_psu.
        internal sealed class Model
        {
            internal readonly string Name;
            internal readonly int RatedWatts;
            internal Model(string name, int watts) { Name = "Corsair " + name; RatedWatts = watts; }
        }

        static readonly Dictionary<ushort, Model> models = new Dictionary<ushort, Model>
        {
            { 0x1c03, new Model("HX550i", 550) }, { 0x1c04, new Model("HX650i", 650) },
            { 0x1c05, new Model("HX750i", 750) }, { 0x1c06, new Model("HX850i", 850) },
            { 0x1c07, new Model("HX1000i", 1000) }, { 0x1c08, new Model("HX1200i", 1200) },
            { 0x1c09, new Model("RM550i", 550) }, { 0x1c0a, new Model("RM650i", 650) },
            { 0x1c0b, new Model("RM750i", 750) }, { 0x1c0c, new Model("RM850i", 850) },
            { ProductId, new Model("RM1000i", 1000) }, { 0x1c1e, new Model("HX1000i (2022)", 1000) },
            { 0x1c1f, new Model("HX1500i", 1500) }, { 0x1c23, new Model("HX1200i ATX 3.1", 1200) },
            { 0x1c27, new Model("HX1200i ATX 3.1", 1200) }
        };

        internal static Model Identify(ushort product)
        {
            Model model;
            return models.TryGetValue(product, out model) ? model : null;
        }

        static readonly byte[] detailCommands = { 0x8d, 0x8e, 0x90, 0x88, 0x89 };
        static readonly string[] labels = { "PSU VRM", "PSU case", "PSU fan", "AC voltage", "AC current" };
        static readonly string[] units = { "°C", "°C", "RPM", "V", "A" };
        static readonly double[] upper = { 150, 150, 20000, 300, 40 };
        internal static bool IsQuery(byte command)
        {
            return command == TotalWatts || Array.IndexOf(detailCommands, command) >= 0;
        }

        const int ReportSize = 65;
        const byte CommandLength = 3,
            TotalWatts = 0xEE;
        static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);
        readonly ICorsairPsuTransport transport;
        internal string Diagnostic { get; private set; }

        internal CorsairPsuSource(ICorsairPsuTransport transport)
        {
            this.transport = transport;
        }

        string discovered;
        internal IndependentSensorSelection.Batch Read(bool details = false, bool discover = false)
        {
            var batch = new IndependentSensorSelection.Batch();
            Diagnostic = null;
            if (transport == null)
                return batch;
            var timer = Stopwatch.StartNew();
            try
            {
                using (var lease = transport.TryAcquireUnique(VendorId, Timeout))
                {
                    var model = lease == null ? null : Identify(lease.ProductId);
                    if (model == null || lease.VendorId != VendorId)
                        return batch;
                    string key = lease.DeviceKey;
                    var remaining = Timeout - timer.Elapsed;
                    if (String.IsNullOrWhiteSpace(key) || remaining <= TimeSpan.Zero)
                        return batch;
                    var request = new byte[ReportSize];
                    request[1] = CommandLength;
                    request[2] = TotalWatts;
                    byte[] reply = lease.Exchange(request, remaining);
                    var acquired = DateTime.UtcNow;
                    double watts;
                    if (timer.Elapsed > Timeout || !Decode(reply, TotalWatts, 0, model.RatedWatts * 1.2, out watts))
                    {
                        Diagnostic = "PSU returned an invalid or late USB reply";
                        return batch;
                    }
                    batch.AcquiredUtc = acquired;
                    batch.Readings = new List<SensorReading>
                    {
                        new SensorReading
                        {
                            Key = Provider + ":" + key + ":output",
                            Device = Provider + ":" + key,
                            Provider = Provider,
                            Sensor = model.Name,
                            Label = "PSU Power Out",
                            Metric = SensorMetric.PsuOutput,
                            Unit = "W",
                            Value = watts,
                        },
                    };
                    if (details || (discover && discovered != key))
                    {
                        discovered = key;
                        // One lease and one deadline. A failed optional command cannot
                        // erase a verified DC sample or carry forward a previous result.
                        for (int i = 0; i < detailCommands.Length; ++i)
                        {
                            remaining = Timeout - timer.Elapsed;
                            if (remaining.TotalMilliseconds < 15)
                                break;
                            request[2] = detailCommands[i];
                            try { reply = lease.Exchange(request, remaining); }
                            catch (IOException) { break; }
                            catch (TimeoutException) { break; }
                            double value;
                            if (timer.Elapsed > Timeout || !Decode(reply, request[2], i < 2 ? -30 : 0, upper[i], out value))
                                break;
                            batch.Readings.Add(new SensorReading
                            {
                                Key = Provider + ":" + key + ":" + request[2].ToString("X2"),
                                Device = Provider + ":" + key, Provider = Provider, Sensor = model.Name,
                                Label = labels[i], Unit = units[i], Value = value, Metric = SensorMetric.Unknown
                            });
                        }
                    }
                }
                batch.Succeeded = true;
                return batch;
            }
            catch (IOException e)
            {
                Diagnostic = e.Message;
            }
            catch (TimeoutException)
            {
                Diagnostic = "PSU USB query timed out";
            }
            catch (UnauthorizedAccessException)
            {
                Diagnostic = "Windows denied PSU USB access";
            }
            catch (Win32Exception e)
            {
                Diagnostic =
                    e.NativeErrorCode == 32
                        ? "PSU USB is in use (sharing violation 32)"
                        : "PSU USB access failed (Windows " + e.NativeErrorCode + ")";
            }
            return new IndependentSensorSelection.Batch();
        }

        // Report framing and command echos are documented by LibreHardwareMonitor's
        // Corsair UsbApi.cs (v0.9.6). LINEAR11 packs a signed five-bit exponent
        // and a signed eleven-bit mantissa in a little-endian word.
        internal static bool TryDecode(byte[] reply, out double watts)
        {
            return Decode(reply, TotalWatts, 0, 1200, out watts);
        }

        static bool Decode(byte[] reply, byte command, double minimum, double maximum, out double watts)
        {
            watts = 0;
            if (
                reply == null
                || reply.Length != ReportSize
                || reply[0] != 0
                || reply[1] != CommandLength
                || reply[2] != command
            )
                return false;
            int encoded = reply[3] | (reply[4] << 8);
            int exponent = encoded >> 11;
            int mantissa = encoded & 0x7FF;
            if (exponent >= 16)
                exponent -= 32;
            if (mantissa >= 1024)
                mantissa -= 2048;
            double value = mantissa * Math.Pow(2, exponent);
            if (value < minimum || value > maximum)
                return false;
            watts = value;
            return true;
        }
    }
}
