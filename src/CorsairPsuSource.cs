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
        ICorsairPsuLease TryAcquireUnique(ushort vendor, ushort product, TimeSpan timeout);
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

        internal IndependentSensorSelection.Batch Read()
        {
            var batch = new IndependentSensorSelection.Batch();
            Diagnostic = null;
            if (transport == null)
                return batch;
            var timer = Stopwatch.StartNew();
            try
            {
                using (var lease = transport.TryAcquireUnique(VendorId, ProductId, Timeout))
                {
                    if (lease == null || lease.VendorId != VendorId || lease.ProductId != ProductId)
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
                    if (timer.Elapsed > Timeout || !TryDecode(reply, out watts))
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
                            Sensor = "Corsair RM1000i",
                            Label = "PSU Power Out",
                            Metric = SensorMetric.PsuOutput,
                            Unit = "W",
                            Value = watts,
                        },
                    };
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
            watts = 0;
            if (
                reply == null
                || reply.Length != ReportSize
                || reply[0] != 0
                || reply[1] != CommandLength
                || reply[2] != TotalWatts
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
            // Allow brief excursions over the 1000 W rating while rejecting bad data.
            if (value < 0 || value > 1200)
                return false;
            watts = value;
            return true;
        }
    }
}
