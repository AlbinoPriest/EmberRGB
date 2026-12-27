using System;
using System.Collections.Generic;
using System.IO;
using EmberRGB;

class CorsairPsuSourceTests
{
    sealed class Shared : ISensorSource
    {
        public string Name
        {
            get { return "HWiNFO"; }
        }
        public bool Available = true;

        public List<SensorReading> Read(GpuSensorRequest request)
        {
            return Available
                ? new List<SensorReading>
                {
                    new SensorReading
                    {
                        Provider = Name,
                        Sensor = "Fixture PSU",
                        Metric = SensorMetric.PsuOutput,
                        Value = 75,
                        Unit = "W",
                    },
                }
                : new List<SensorReading>();
        }

        public void Dispose() { }
    }

    sealed class Fixture : ICorsairPsuTransport, ICorsairPsuLease
    {
        public ushort VendorId
        {
            get { return CorsairPsuSource.VendorId; }
        }
        public ushort ProductId { get; set; }
        public string DeviceKey { get; set; }
        public byte[] Reply;
        public Exception Failure;
        public bool Busy,
            CloseFails;
        public int Requests,
            Closed;

        public ICorsairPsuLease TryAcquireUnique(ushort vendor, ushort product, TimeSpan timeout)
        {
            Check(
                vendor == VendorId
                    && product == CorsairPsuSource.ProductId
                    && timeout == TimeSpan.FromMilliseconds(250),
                "Incorrect device request or deadline"
            );
            return Busy ? null : this;
        }

        public byte[] Exchange(byte[] request, TimeSpan timeout)
        {
            Requests++;
            Check(
                request.Length == 65 && request[0] == 0 && request[1] == 3 && request[2] == 0xEE,
                "Incorrect output query"
            );
            for (int i = 3; i < request.Length; i++)
                Check(request[i] == 0, "Unexpected query parameter");
            Check(timeout > TimeSpan.Zero && timeout <= TimeSpan.FromMilliseconds(250), "Unbounded exchange");
            if (Failure != null)
                throw Failure;
            return Reply;
        }

        public void Dispose()
        {
            Closed++;
            if (CloseFails)
                throw new IOException("Fixture release failure");
        }
    }

    static void Check(bool passed, string message)
    {
        if (!passed)
            throw new Exception(message);
    }

    static byte[] Report(int exponent, int mantissa)
    {
        int encoded = ((exponent & 31) << 11) | (mantissa & 2047);
        var reply = new byte[65];
        reply[1] = 3;
        reply[2] = 0xEE;
        reply[3] = (byte)encoded;
        reply[4] = (byte)(encoded >> 8);
        return reply;
    }

    static void Main()
    {
        double watts;
        Check(CorsairPsuSource.TryDecode(Report(-1, 121), out watts) && watts == 60.5, "Fractional watts");
        Check(CorsairPsuSource.TryDecode(Report(1, 500), out watts) && watts == 1000, "Positive exponent");
        Check(CorsairPsuSource.TryDecode(Report(0, 0), out watts) && watts == 0, "Measured zero");
        Check(!CorsairPsuSource.TryDecode(Report(-1, -1), out watts), "Negative watts");
        Check(!CorsairPsuSource.TryDecode(Report(3, 1000), out watts), "Implausible watts");
        Check(!CorsairPsuSource.TryDecode(new byte[5], out watts), "Truncated report");
        var bad = Report(-1, 121);
        bad[0] = 1;
        Check(!CorsairPsuSource.TryDecode(bad, out watts), "Wrong HID report ID");
        bad[0] = 0;
        bad[1] = 2;
        Check(!CorsairPsuSource.TryDecode(bad, out watts), "Wrong echo length");
        bad[1] = 3;
        bad[2] = 0x96;
        Check(!CorsairPsuSource.TryDecode(bad, out watts), "Wrong echo command");

        Check(!new CorsairPsuSource(null).Read().Succeeded, "Unavailable transport published data");
        var fixture = new Fixture
        {
            DeviceKey = "fixture-a",
            ProductId = CorsairPsuSource.ProductId,
            Reply = Report(-1, 121),
        };
        var source = new CorsairPsuSource(fixture);
        fixture.Busy = true;
        Check(!source.Read().Succeeded && fixture.Requests == 0, "Busy or ambiguous device was queried");
        fixture.Busy = false;
        fixture.ProductId = 0x1C0C;
        Check(
            !source.Read().Succeeded && fixture.Requests == 0 && fixture.Closed == 1,
            "Unmatched device was queried"
        );
        fixture.ProductId = CorsairPsuSource.ProductId;
        var sample = source.Read();
        var rows = IndependentSensorSelection.Fresh(sample, DateTime.UtcNow, TimeSpan.FromSeconds(1));
        Check(
            rows.Count == 1
                && rows[0].Metric == SensorMetric.PsuOutput
                && rows[0].Value == 60.5
                && rows[0].Unit == "W"
                && rows[0].Sensor == "Corsair RM1000i"
                && rows[0].Provider == CorsairPsuSource.Provider
                && rows[0].Device == "Corsair HID:fixture-a",
            "Missing output provenance"
        );
        fixture.Failure = new TimeoutException();
        sample = source.Read();
        Check(
            !sample.Succeeded && sample.Readings == null && fixture.Closed == 3,
            "Timeout retained a sample or lease"
        );
        fixture.Failure = null;
        fixture.CloseFails = true;
        sample = source.Read();
        Check(!sample.Succeeded && sample.Readings == null, "Failed release retained a sample");
        fixture.CloseFails = false;
        var shared = new Shared();
        using (var selector = new SensorSources(shared, null, corsairPsu: source))
        {
            var dashboard = new MonitorSnapshot();
            int calls = fixture.Requests;
            selector.Read(dashboard, 0, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(
                dashboard.PsuPowerOut == 75 && fixture.Requests == calls,
                "HWiNFO precedence caused duplicate USB polling"
            );
            shared.Available = false;
            dashboard = new MonitorSnapshot();
            selector.Read(dashboard, 1, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(
                dashboard.PsuPowerOut == 60.5
                    && !dashboard.PsuPowerIn.HasValue
                    && dashboard.PsuOutputSource.Contains(CorsairPsuSource.Provider),
                "Independent watts did not reach the dashboard snapshot as DC output"
            );
            fixture.Busy = true;
            dashboard = new MonitorSnapshot();
            selector.Read(dashboard, 2, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(!dashboard.PsuPowerOut.HasValue, "Busy device retained stale watts");
            fixture.Busy = false;
            selector.Read(new MonitorSnapshot(), 3, true);
            Check(fixture.Requests == calls + 1, "PSU source failed to back off");
            dashboard = new MonitorSnapshot();
            selector.Read(dashboard, 33, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(dashboard.PsuPowerOut == 60.5, "Independent PSU source failed to recover");
        }
        Console.WriteLine(
            "PASS: Corsair RM1000i frame, identity, deadline, provenance and failure fixtures. No hardware accessed."
        );
    }
}
