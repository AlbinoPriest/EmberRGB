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
        public Func<byte,byte[]> Detail;
        public Exception Failure, AcquireFailure;
        public bool Busy,
            CloseFails;
        public int Requests,
            Closed;

        public ICorsairPsuLease TryAcquireUnique(ushort vendor, TimeSpan timeout)
        {
            Check(
                vendor == VendorId
                    && timeout == TimeSpan.FromMilliseconds(250),
                "Incorrect device request or deadline"
            );
            if (AcquireFailure != null)
                throw AcquireFailure;
            return Busy ? null : this;
        }

        public byte[] Exchange(byte[] request, TimeSpan timeout)
        {
            Requests++;
            Check(
                request.Length == 65 && request[0] == 0 && request[1] == 3 && (request[2] == 0xEE || (Detail != null && Array.IndexOf(new byte[]{0x8d,0x8e,0x90,0x88,0x89},request[2]) >= 0)),
                "Incorrect output query"
            );
            for (int i = 3; i < request.Length; i++)
                Check(request[i] == 0, "Unexpected query parameter");
            Check(timeout > TimeSpan.Zero && timeout <= TimeSpan.FromMilliseconds(250), "Unbounded exchange");
            if (Failure != null)
                throw Failure;
            return request[2] == 0xee ? Reply : Detail(request[2]);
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
        var first = new HidInfo
        {
            Path = @"\\?\hid#vid_1b1c&pid_1c0d#first#{fixture}",
            Vid = 0x1b1c,
            Pid = 0x1c0d,
            UsagePage = 0xff00,
            Usage = 1,
            InputLength = 65,
            OutputLength = 65,
        };
        var second = new HidInfo
        {
            Path = @"\\?\hid#vid_1b1c&pid_1c1e#second#{fixture}",
            Vid = first.Vid,
            Pid = 0x1c1e,
            UsagePage = first.UsagePage,
            Usage = first.Usage,
            InputLength = first.InputLength,
            OutputLength = first.OutputLength,
        };
        var devices = new[] { first };
        int discoveries = 0;
        var hid = new CorsairPsuHid(vendor =>
        {
            Check(vendor == first.Vid, "Discovery device vendor");
            discoveries++;
            return devices;
        });
        Check(hid.FindEndpoint(first.Vid, 0) == first && discoveries == 1, "First discovery");
        Check(hid.FindEndpoint(first.Vid, 4999) == first && discoveries == 1, "Reuse recent discovery");
        devices = new[] { second };
        Check(hid.FindEndpoint(first.Vid, 5000) == second && discoveries == 2, "Expiry revalidates device identity");
        devices = new[] { first };
        hid.ForgetEndpoint();
        Check(hid.FindEndpoint(first.Vid, 5100) == first && discoveries == 3, "Open failure invalidates discovery");
        devices = new[] { first, second };
        try
        {
            hid.FindEndpoint(first.Vid, 5200, true);
            throw new Exception("Sharing must reject ambiguous fresh discovery");
        }
        catch (IOException) { }
        devices = new[] { second };
        Check(hid.FindEndpoint(first.Vid, 5300) == second && discoveries == 5, "Ambiguous discovery clears old identity");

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
        var expanded = new Fixture { DeviceKey = "hx", ProductId = 0x1c1f, Reply = Report(1,750) };
        expanded.Detail = command =>
        {
            var response = Report(0, command == 0x90 ? 0 : 20);
            response[2] = command;
            return response;
        };
        var hx = new CorsairPsuSource(expanded);
        var readings = hx.Read(false,true).Readings;
        Check(readings.Count == 6 && readings[0].Sensor.Contains("HX1500i") && readings[0].Value == 1500
            && readings[1].Unit == "°C" && readings[3].Value == 0 && readings[3].Unit == "RPM"
            && readings[4].Unit == "V" && readings[5].Unit == "A", "HXi detailed telemetry");
        Check(hx.Read(false,true).Readings.Count == 1 && expanded.Requests == 7, "Idle extra polling");
        expanded.Detail = command => Report(0,5);
        Check(hx.Read(true).Readings.Count == 1, "Optional echo failure should preserve DC only");
        expanded.ProductId = 0x1c09;
        Check(!hx.Read().Succeeded, "Model-specific watt limit");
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
        fixture.ProductId = 0x1C11;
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
        fixture.Detail = expandedCommand =>
        {
            var response = Report(0, 20);
            response[2] = expandedCommand;
            return response;
        };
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
                    && System.Linq.Enumerable.Any(dashboard.Sensors, r => r.Label == "PSU fan" && r.Unit == "RPM")
                    && !dashboard.PsuPowerIn.HasValue
                    && dashboard.PsuOutputSource.Contains(CorsairPsuSource.Provider),
                "Independent watts did not reach the dashboard snapshot as DC output"
            );
            fixture.AcquireFailure = new IOException("Multiple Corsair PSU interfaces found");
            dashboard = new MonitorSnapshot();
            selector.Read(dashboard, 2, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(!dashboard.PsuPowerOut.HasValue && dashboard.PsuDiagnostic == fixture.AcquireFailure.Message,
                "Ambiguous device retained stale watts or lost its failure reason");
            fixture.AcquireFailure = null;
            selector.Read(new MonitorSnapshot(), 3, true);
            Check(fixture.Requests == calls + 6, "PSU source failed to back off");
            dashboard = new MonitorSnapshot();
            selector.Read(dashboard, 33, true);
            MonitoringSampler.FillSensors(dashboard, null, null);
            Check(dashboard.PsuPowerOut == 60.5 && dashboard.PsuDiagnostic == null,
                "Independent PSU source failed to recover or retained a stale failure reason");
        }
        Console.WriteLine(
            "PASS: Corsair RMi/HXi power, detail discovery, frame, identity, deadline, provenance and failure fixtures. No hardware accessed."
        );
    }
}
