using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using EmberRGB;

internal static class SensorSourcesTests
{
    sealed class CpuSource : ICpuTemperatureSource
    {
        public int Requests,
            Closed;
        public bool Fail;

        public SensorReading Read(string model, int packages)
        {
            Requests++;
            if (Fail)
                throw new IOException("Unavailable");
            return new SensorReading
            {
                Sensor = model,
                Provider = "LibreHardwareMonitor",
                Metric = SensorMetric.CpuTemperature,
                Unit = "°C",
                Value = 41,
            };
        }

        public void Dispose()
        {
            Closed++;
        }
    }

    sealed class Source : ISensorSource
    {
        public string Name { get; set; }
        public List<SensorReading> Rows = new List<SensorReading>();
        public bool Unavailable;
        public int Requests,
            Closed;
        public GpuSensorRequest LastRequest;

        public List<SensorReading> Read(GpuSensorRequest request)
        {
            Requests++;
            LastRequest = request;
            if (Unavailable)
                throw new IOException("Fixture source disconnected");
            foreach (var row in Rows)
                HwInfoSource.IdentifyGpu(row);
            return Rows;
        }

        public void Dispose()
        {
            Closed++;
        }
    }

    static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    static MonitorSnapshot Read(
        SensorSources sources,
        double now,
        bool dashboard,
        string selected = null,
        bool ambiguous = false
    )
    {
        var sample = new MonitorSnapshot();
        sources.Read(sample, now, dashboard, selected, ambiguous);
        MonitoringSampler.FillSensors(sample, null, null);
        return sample;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    static void CheckNativeNvidiaFixture(string path)
    {
        const string model = "NVIDIA GeForce RTX 4080",
            luid = "0x00000000_0x00000042";
        Func<string, IntPtr> load = name =>
            LoadLibraryEx(Path.GetFullPath(path), IntPtr.Zero, 0x00000100 | 0x00000800);
        var shared = new Source { Name = "HWiNFO", Unavailable = true };
        using (var driver = new NvidiaSensorSource(load))
        using (var sources = new SensorSources(shared, driver))
        {
            var sample = new MonitorSnapshot();
            sources.Read(sample, 0, true, model, true, luid, 0x10de);
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.GpuHotspot == 92
                    && sample.GpuMemoryAllocated == 8 * 1073741824L
                    && sample.GpuMemoryTotal == 16 * 1073741824L
                    && sample.Sensors.All(r => r.IsLuidBound && r.Device == luid)
                    && !sample.GpuPower.HasValue,
                "NVAPI must bind the second same-model GPU by Windows LUID and skip model-only NVML readings"
            );
            Check(
                sample.GpuDiagnostic.Contains("matched by Windows adapter")
                    && sample.GpuDiagnostic.Contains("ambiguous"),
                "NVIDIA diagnostics lost adapter selection"
            );
        }
        using (var driver = new NvidiaSensorSource(load))
        {
            var rows = driver.Read(
                new GpuSensorRequest
                {
                    Model = model,
                    Luid = luid,
                    Missing = GpuFields.Power,
                }
            );
            Check(
                rows.Count == 1
                    && rows[0].Value == 94.25
                    && rows[0].Metric == SensorMetric.GpuPower
                    && !rows[0].IsLuidBound,
                "NVML did not marshal a real native power-field response or overstated identity"
            );
        }
        using (var driver = new NvidiaSensorSource(load))
        {
            var rows = driver.Read(
                new GpuSensorRequest
                {
                    Model = model,
                    Luid = "0x00000000_0x00000043",
                    Missing = GpuFields.Hotspot | GpuFields.MemoryAllocated,
                }
            );
            Check(
                rows.Count == 0 && driver.Diagnostic.Contains("no GPU matched"),
                "NVAPI accepted different LUIDs as the selected GPU"
            );
        }
    }

    static void CheckSingleNativeNvidiaFixture(string path)
    {
        Func<string, IntPtr> isolated = name =>
            LoadLibraryEx(Path.GetFullPath(path), IntPtr.Zero, 0x00000100 | 0x00000800);
        using (var driver = new NvidiaSensorSource(isolated))
        {
            var wrong = new GpuSensorRequest
            {
                Model = "NVIDIA GeForce RTX 4080",
                Luid = "0x00000000_0x00000043",
                Missing = GpuFields.Power,
            };
            Check(
                driver.Read(wrong).Count == 0 && driver.Read(wrong).Count == 0,
                "Power fallback ignored a contradictory adapter identity"
            );
        }
        const string model = "NVIDIA GeForce RTX 4080",
            luid = "0x00000000_0x00000041";
        Func<string, IntPtr> load = name =>
            LoadLibraryEx(Path.GetFullPath(path), IntPtr.Zero, 0x00000100 | 0x00000800);
        using (var driver = new NvidiaSensorSource(load))
        using (var sources = new SensorSources(new Source { Name = "HWiNFO", Unavailable = true }, driver))
        {
            var sample = new MonitorSnapshot();
            sources.Read(sample, 0, true, model, true, luid, 0x10de);
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.GpuHotspot == 77
                    && sample.GpuTemperature == 44
                    && sample.GpuClock == 2100
                    && sample.GpuMemoryClock == 1200
                    && sample.GpuPower == 94.25
                    && sample.GpuMemoryAllocated == 4 * 1073741824L
                    && sample.GpuMemoryTotal == 16 * 1073741824L
                    && sample.Sensors.All(r => r.IsLuidBound && r.Device == luid),
                "A uniquely verified physical GPU must retain all NVML fields and the fallback memory pair despite duplicate Windows adapters"
            );
        }
        using (var driver = new NvidiaSensorSource(load))
        {
            var rows = driver.Read(
                new GpuSensorRequest
                {
                    Model = model,
                    Luid = luid,
                    ModelAmbiguous = true,
                    Missing = GpuFields.GraphicsClock,
                }
            );
            Check(
                rows.Count == 1 && rows[0].IsLuidBound && rows[0].Value == 2100,
                "Clock-only requests must verify the selected physical GPU before using NVML"
            );
        }
    }

    static void CheckWddmTelemetry()
    {
        const string luid = "0xfedcba98_0x76543210";
        uint high,
            low;
        Check(
            WddmSensorSource.TryLuid(luid, out high, out low) && high == 0xfedcba98 && low == 0x76543210,
            "WDDM physical LUID halves reversed"
        );
        Check(
            !WddmSensorSource.TryLuid("GPU 0", out high, out low),
            "Unverified adapter index accepted as a LUID"
        );
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            const string sys = @"C:\Windows\System32",
                root = sys + @"\DriverStore\FileRepository";
            const string package = root + @"\nv_dispi.inf_amd64_1234";
            Check(
                WddmSensorSource.DriverPackageNvml(sys, package + @"\nvldumdx.dll") == package + @"\nvml.dll"
                    && WddmSensorSource.DriverPackageNvml(
                        sys,
                        @"\SystemRoot\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_1234\nvldumdx.dll"
                    )
                        == package + @"\nvml.dll"
                    && WddmSensorSource.DriverPackageNvml(sys, root + @"-external\nvldumdx.dll") == null
                    && WddmSensorSource.DriverPackageNvml(sys, package + @"\..\..\..\..\Temp\nvldumdx.dll")
                        == null
                    && WddmSensorSource.DriverPackageNvml(sys, @"nvldumdx.dll") == null,
                "NVML protected driver package path"
            );
        }
        var rows = new List<SensorReading>();
        WddmSensorSource.AddAdapterRows(rows, "AMD Radeon", luid, GpuFields.All, 461, 1800000000, 0, 5100);
        Check(
            rows.Count == 3 && rows.All(r => r.Device == luid && r.Provider == WddmSensorSource.Provider),
            "WDDM device attribution"
        );
        Check(
            rows.Single(r => r.Metric == SensorMetric.GpuTemperature).Value == 46.1
                && rows.Single(r => r.Metric == SensorMetric.GpuMemoryClock).Value == 1800
                && rows.Single(r => r.Metric == SensorMetric.GpuFanRpm).Value == 0,
            "WDDM units and stopped fan"
        );
        rows.Clear();
        WddmSensorSource.AddAdapterRows(rows, "AMD Radeon", luid, GpuFields.All, 0, 0, 0, 0);
        Check(rows.Count == 0, "Unsupported zero-filled driver data produced sensor readings");
        WddmSensorSource.AddAdapterRows(
            rows,
            "AMD Radeon",
            luid,
            GpuFields.Temperature,
            451,
            1800000000,
            2000,
            5100
        );
        Check(
            rows.Count == 1 && rows[0].Metric == SensorMetric.GpuTemperature,
            "WDDM replaced another provider's readings"
        );
    }

    static void CheckNvidiaTelemetry()
    {
        Check(
            NvidiaSensorSource.VerifiedSinglePhysical(true, 1, 1)
                && !NvidiaSensorSource.VerifiedSinglePhysical(false, 1, 1)
                && !NvidiaSensorSource.VerifiedSinglePhysical(true, 2, 1)
                && !NvidiaSensorSource.VerifiedSinglePhysical(true, 1, 2),
            "Model-ambiguous NVML telemetry requires one LUID-verified physical device in both APIs."
        );
        const string model = "NVIDIA GeForce RTX 4080",
            luid = "0x00000000_0x00000041";
        Check(
            NvidiaSensorSource.DecodeHotspot(model, 19776) == 77.25
                && !NvidiaSensorSource.DecodeHotspot(model, 0).HasValue
                && !NvidiaSensorSource.DecodeHotspot(model, -256).HasValue
                && !NvidiaSensorSource.DecodeHotspot("NVIDIA GeForce RTX 5080", 19776).HasValue,
            "NVAPI hotspot channel, scale, or unsupported data"
        );
        var strict = new GpuSensorRequest
        {
            Model = model,
            Luid = luid,
            ModelAmbiguous = true,
        };
        var verified = new SensorReading
        {
            Sensor = model,
            Device = luid,
            IsLuidBound = true,
            Value = 75,
            Unit = "°C",
        };
        Check(strict.AcceptsReading(verified), "Verified LUID was blocked by a duplicate GPU model");
        verified.IsLuidBound = false;
        Check(!strict.AcceptsReading(verified), "Duplicate GPU models accepted a model-only sensor");
        verified.IsLuidBound = true;
        verified.Device = "0x00000000_0x00000042";
        Check(
            !strict.AcceptsReading(verified),
            "A different physical Windows adapter passed the identity check"
        );
        var power = new NvidiaSensorSource.FieldValue
        {
            Field = 185,
            Type = 1,
            Value = 123456,
        };
        Check(NvidiaSensorSource.DecodePower(power) == 123.456, "NVML field milliwatts conversion");
        power.Status = 3;
        Check(
            !NvidiaSensorSource.DecodePower(power).HasValue,
            "Unsupported power field became a watt reading"
        );
        Check(
            System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.ExtendedMemory)) == 80
                && Marshal.SizeOf(typeof(NvidiaSensorSource.LogicalGpu)) == 568
                && System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.FieldValue)) == 40
                && System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.ThermalSensors))
                    == 168,
            "NVIDIA driver ABI sizes"
        );
        const ulong gib = 1073741824;
        var request = new GpuSensorRequest
        {
            Model = model,
            Luid = luid,
            Missing = GpuFields.MemoryAvailable,
        };
        var rows = new List<SensorReading>();
        Check(
            !NvidiaSensorSource.AddMemory(rows, request, model, "Fixture NVIDIA", 16 * gib, 12 * gib, 5 * gib)
                && rows.Count == 0,
            "Inconsistent video-memory totals became readings"
        );
        Check(
            NvidiaSensorSource.AddMemory(rows, request, model, "Fixture NVIDIA", 16 * gib, 12 * gib, 4 * gib)
                && rows.All(row =>
                    row.Sensor == model && row.Device == luid && row.Provider == "Fixture NVIDIA"
                ),
            "NVIDIA metrics lost physical adapter identity"
        );
        var sample = new MonitorSnapshot { Sensors = rows };
        MonitoringSampler.FillSensors(sample, null, null);
        Check(
            sample.GpuMemoryAllocated == 4 * gib && sample.GpuMemoryTotal == 16 * gib,
            "VRAM size or units changed between driver and dashboard"
        );

        var shared = new Source { Name = "HWiNFO", Unavailable = true };
        var driver = new Source { Name = "Fixture NVIDIA", Rows = rows };
        using (var sources = new SensorSources(shared, driver))
        {
            sample = new MonitorSnapshot();
            sources.Read(sample, 0, true, model, false, luid, 0x10de);
            Check(
                driver.LastRequest.Luid == luid && sample.Sensors.Count == 2,
                "Selected LUID was lost before reaching the driver"
            );
            sample = new MonitorSnapshot();
            sources.Read(sample, 1, true, model, false, "0x00000000_0x00000042", 0x10de);
            Check(
                sample.Sensors.Count == 0 && driver.Closed == 1,
                "Telemetry from a different physical adapter was reused after switching"
            );
        }
    }

    static void CheckLaptopTelemetry()
    {
        var wattsExcluded = AmdSensorSource.Decode(
            "AMD Radeon Graphics",
            new ushort[] { 1, 2, 8, 14, 27, 32 },
            new[] { 1, 2240, 2, 1600, 8, 52, 14, 0, 27, 72, 32, 65, 23, 80, 0, 0 }
        );
        var snapshot = new MonitorSnapshot { Sensors = wattsExcluded };
        MonitoringSampler.FillSensors(snapshot, null, null);
        Check(
            snapshot.GpuClock == 2240
                && snapshot.GpuMemoryClock == 1600
                && snapshot.GpuTemperature == 52
                && snapshot.GpuHotspot == 72
                && snapshot.CpuTemperature == 65
                && snapshot.GpuFan == 0
                && !snapshot.GpuPower.HasValue
                && snapshot.CpuTemperatureSource.Contains("AMD"),
            "ADL supported channel, units, stopped fan and source"
        );
        var invalid = AmdSensorSource.Decode(
            "AMD",
            new ushort[] { 1, 8 },
            new[] { 1, -1, 8, 255, 27, 85, 0, 0 }
        );
        Check(invalid.Count == 0, "Invalid and unadvertised AMD fields became readings");
        var adapters = new[]
        {
            new AmdSensorSource.Adapter
            {
                Index = 4,
                Present = 1,
                Vendor = 0x1002,
                Bus = 3,
                Name = "AMD Radeon Graphics",
            },
            new AmdSensorSource.Adapter
            {
                Index = 5,
                Exists = 1,
                Vendor = 0x1002,
                Bus = 3,
                Name = "AMD Radeon Graphics",
            },
        };
        Check(
            AmdSensorSource.Select(adapters, "AMD Radeon Graphics") == 4,
            "Duplicate display indices on one physical PCI function"
        );
        adapters[1].Bus = 8;
        Check(
            !AmdSensorSource.Select(adapters, "AMD Radeon Graphics").HasValue,
            "Duplicate AMD model crossed adapters"
        );
        var clock = new[]
        {
            new WindowsProcessorClock.Record
            {
                Number = 0,
                Maximum = 4800,
                Current = 2800,
            },
            new WindowsProcessorClock.Record
            {
                Number = 1,
                Maximum = 4800,
                Current = 3100,
            },
        };
        Check(WindowsProcessorClock.Highest(clock) == 3100, "Windows clock unit or aggregation");
        clock[0].Current = 0;
        Check(!WindowsProcessorClock.Highest(clock).HasValue, "Missing Windows clock converted to zero");
        Check(
            AsusNotebookFans.Supported("ROG Zephyrus G14 GA402RK_GA402RK")
                && !AsusNotebookFans.Supported("GA402RKA"),
            "ASUS model gate"
        );
        Check(
            AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan, 0x1001a) == 2600
                && AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.GpuFan, 0x10000) == 0
                && !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan, 0).HasValue
                && !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan, 0x1ffff).HasValue,
            "Firmware presence/scale/range"
        );
        Check(
            AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuTemperature, 0x1003b) == 59
                && !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuTemperature, 0x100ff).HasValue,
            "CPU firmware temperature units or unsupported sentinel"
        );
        var chassis = new SensorReading
        {
            Sensor = "ASUS EC: GA402RK",
            Label = "GPU Fan",
            Unit = "RPM",
            Value = 2400,
            Provider = "HWiNFO",
        };
        chassis.Metric = HwInfoSource.Classify(chassis);
        var chassisSample = new MonitorSnapshot();
        chassisSample.Sensors.Add(chassis);
        MonitoringSampler.FillSensors(chassisSample, null, null);
        Check(
            chassisSample.GpuFanIsChassis && chassisSample.GpuFan == 2400 && !chassis.IsGpuMetric,
            "Firmware tachometer incorrectly bound to a graphics adapter"
        );
        var packet = AsusNotebookFans.StatusRequest(AsusNotebookFans.Endpoint.CpuTemperature);
        Check(
            BitConverter.ToUInt32(packet, 0) == 0x53545344
                && BitConverter.ToUInt32(packet, 4) == 8
                && BitConverter.ToUInt32(packet, 8) == 0x00120094
                && BitConverter.ToUInt32(packet, 12) == 0,
            "ASUS status command must stay read-only"
        );
        Check(
            System.Runtime.InteropServices.Marshal.SizeOf(typeof(AmdSensorSource.Adapter)) == 1572
                && System.Runtime.InteropServices.Marshal.SizeOf(typeof(WindowsProcessorClock.Record)) == 24,
            "Driver ABI record sizes"
        );
        bool rejected = false;
        try
        {
            AsusNotebookFans.StatusRequest((AsusNotebookFans.Endpoint)42);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejected = true;
        }
        Check(rejected, "Unexpected ASUS endpoint accepted");
        var ryzen = new SensorReading
        {
            Sensor = "CPU [#0]: AMD Ryzen 9 6900HS: Enhanced",
            Label = "CPU (Tctl/Tdie)",
            Unit = "°C",
            Value = 56,
        };
        Check(HwInfoSource.Classify(ryzen) == SensorMetric.CpuTemperature, "Ryzen Tctl/Tdie mapping");
    }

    static void CheckLibreBoard()
    {
        const string board = AsusBoardTelemetry.Board;
        Check(
            LibreBoardTelemetry.FanRpm(0xff, 0xff) == 0
                && !LibreBoardTelemetry.FanRpm(0, 0).HasValue
                && Math.Abs(LibreBoardTelemetry.FanRpm(42, 6).Value - 1000) < 0.001,
            "Tachometer scale, valid stopped fan and invalid counter"
        );
        var fan = LibreBoardTelemetry.Map(board, "nct6798d/fan/1", "CPU Fan", 0, false);
        var pump = LibreBoardTelemetry.Map(board, "nct6798d/fan/5", "Waterpump", 283, false);
        var water = LibreBoardTelemetry.Map(board, "ec/water-in", "Water In", 25, true);
        Check(
            fan != null
                && pump != null
                && water != null
                && water.Unit == "°C"
                && fan.Unit == "RPM"
                && LibreBoardTelemetry.Map(board, "ec/water-in", "Water In", -40, true) == null,
            "Cooling units and absent coolant probe"
        );
        var now = DateTime.UtcNow;
        var frame = CpuSensorBroker.Encode(new[] { fan, pump, water }, now);
        var parsed = CpuSensorBroker.Decode(frame, null, 0, now, board);
        Check(
            parsed.Count == 3
                && parsed[0].Device == board
                && parsed[0].Metric == SensorMetric.CpuHeaderFan
                && parsed.All(row => row.Provider == LibreHardwareSensorMapper.Provider),
            "Physical board identity and provider provenance"
        );
        Check(
            CpuSensorBroker.Decode(frame, null, 0, now, "Another board").Count == 0
                && CpuSensorBroker.Decode(frame, null, 0, now.AddSeconds(4), board).Count == 0
                && CpuSensorBroker
                    .Decode(CpuSensorBroker.Encode(new[] { fan, fan }, now), null, 0, now, board)
                    .Count == 0
                && CpuSensorBroker.Decode(frame, null, 0, now.AddSeconds(-1), board).Count == 0,
            "Foreign, stale, duplicate and future sensor frames"
        );
        var oldPump = AsusBoardTelemetry.Map(board, 100925603, "W_PUMP+", 285);
        var oldWater = AsusBoardTelemetry.Map(board, 100859962, "Water In T Sensor", 251);
        var oldFan = AsusBoardTelemetry.Map(board, 100925459, "CPU Fan", 975);
        var merged = LibreBoardTelemetry.PreferDirect(
            new[] { fan, pump, water },
            new[] { oldFan, oldPump, oldWater }
        );
        Check(
            merged.Count == 3
                && merged.All(row => row.Provider == LibreHardwareSensorMapper.Provider)
                && LibreBoardTelemetry.MatchesSavedKey(pump, oldPump.Key)
                && LibreBoardTelemetry.MatchesSavedKey(water, oldWater.Key)
                && !LibreBoardTelemetry.MatchesSavedKey(pump, oldFan.Key),
            "Provider precedence and saved choices"
        );
        var outlet = LibreBoardTelemetry.MapEc(board, "Water Out", true, 24, 0, false, -40, 1, 0);
        var probe = LibreBoardTelemetry.MapEc(board, "T Sensor", true, 21, 0, false, -40, 1, 0);
        var optional = LibreBoardTelemetry.MapEc(
            board,
            "CPU Optional Fan",
            false,
            3,
            232,
            false,
            int.MaxValue,
            1,
            0
        );
        Check(
            outlet != null
                && outlet.Metric == SensorMetric.Unknown
                && probe != null
                && probe.Metric == SensorMetric.Unknown
                && optional.Metric == SensorMetric.Fan
                && optional.Value == 1000
                && LibreBoardTelemetry
                    .MapEc(board, "Water Pump", false, 232, 3, true, int.MaxValue, 1, 0)
                    .Value == 1000
                && LibreBoardTelemetry.MapEc(board, "Water In", true, 216, 0, false, -40, 1, 0) == null
                && LibreBoardTelemetry.MapEc(board, "Water Out", true, 127, 0, false, 127, 1, 0) == null
                && LibreBoardTelemetry.MapEc(board, "CPU", true, 22, 0, false, -40, 1, 0) == null
                && LibreBoardTelemetry.MapEc(board, "Water Flow", false, 0, 45, false, -1, 1, 0) == null
                && LibreBoardTelemetry.MapEc(board, "CPU Optional Fan", false, 255, 255, false, -1, 1, 0)
                    == null
                && LibreBoardTelemetry.Map(board, "ec/water-in", "Water Out", 25, true) == null,
            "EC descriptor units, byte order, sentinels, and distinct physical sensors"
        );
        var combined = CpuSensorBroker.Decode(
            CpuSensorBroker.Encode(new[] { outlet, probe, optional }, now),
            null,
            0,
            now,
            board
        );
        var cooling = new MonitorSnapshot { Sensors = combined };
        MonitoringSampler.FillSensors(cooling, null, null);
        Check(
            combined.Count == 3 && !cooling.CoolantTemperature.HasValue && !cooling.CpuFan.HasValue,
            "Outlet, external temperature and CPU OPT must never replace inlet or CPU fan"
        );
        var requests = new List<string>();
        Func<string, List<SensorReading>> receive = name =>
        {
            requests.Add(name);
            return new List<SensorReading> { water, oldFan };
        };
        Check(
            CpuSensorBroker.SelectBoardPipe(board, false, receive).Single() == water
                && requests.Single() == CpuSensorBroker.BoardPipe,
            "Direct-only mode must never request or return an ASUS COM reading"
        );
        requests.Clear();
        Check(
            CpuSensorBroker
                .SelectBoardPipe(
                    board,
                    false,
                    name =>
                    {
                        requests.Add(name);
                        return new List<SensorReading>();
                    }
                )
                .Count == 0
                && requests.Single() == CpuSensorBroker.BoardPipe,
            "Unavailable helper must not silently activate legacy readings"
        );
        requests.Clear();
        Check(
            CpuSensorBroker.SelectBoardPipe(board, true, receive).Contains(oldFan)
                && requests.Single() == CpuSensorBroker.LegacyBoardPipe,
            "Opt-in works with existing bundled helpers"
        );
        int calls = 0;
        var oldOutlet = AsusBoardTelemetry.Map(board, 100859963, "Water Out T Sensor", 240);
        Func<string, IList<SensorReading>> fallback = device =>
        {
            calls++;
            return new[] { oldFan, oldOutlet, oldWater };
        };
        Check(
            LibreBoardTelemetry.WithOptionalAsus(board, new[] { fan, water }, fallback).Count == 2
                && LibreBoardTelemetry.WithOptionalAsus("Another board", new[] { water }, fallback).Count == 1
                && calls == 0,
            "Complete or unsupported boards skip ASUS COM"
        );
        var supplemented = LibreBoardTelemetry.WithOptionalAsus(board, new[] { water, outlet }, fallback);
        Check(
            calls == 1
                && supplemented.Count == 3
                && supplemented.Contains(oldFan)
                && supplemented.Contains(outlet)
                && supplemented.Contains(water),
            "Only missing channels should come from the opt-in source"
        );
        var recovered = LibreBoardTelemetry.PreferDirect(new[] { fan, fan }, new[] { oldFan });
        Check(
            recovered.Single() == oldFan
                && LibreBoardTelemetry.PreferDirect(new[] { fan }, new[] { oldFan }).Single() == fan,
            "Ambiguous sample falls back and the next valid sample recovers"
        );
    }

    static void Main(string[] args)
    {
        CheckLibreBoard();
        if (args.Length == 2 && args[0] == "--live-board-baseline")
        {
            var rows = CpuSensorBroker.TryReadBoard(AsusBoardTelemetry.Board);
            System.IO.File.WriteAllLines(
                args[1],
                rows.Select(row => row.Label + "\t" + row.Value + "\t" + row.Unit + "\t" + row.Provider)
            );
            if (rows.Count == 0)
                throw new Exception("No baseline board readings.");
            return;
        }
        const string notebook = "GA402RK";
        var notebookCpu = AsusNotebookTelemetry.Map(notebook, AsusNotebookTelemetry.Endpoint.CpuFan, 0x1001a);
        var notebookGpu = AsusNotebookTelemetry.Map(notebook, AsusNotebookTelemetry.Endpoint.GpuFan, 0x10019);
        var notebookTime = DateTime.UtcNow;
        var notebookFrame = CpuSensorBroker.Encode(new[] { notebookCpu, notebookGpu }, notebookTime);
        var notebookReadings = CpuSensorBroker.Decode(notebookFrame, null, 0, notebookTime, notebook);
        var notebookSample = new MonitorSnapshot { Sensors = notebookReadings };
        MonitoringSampler.FillSensors(notebookSample, null, null);
        Check(
            notebookSample.CpuFan == 2600
                && notebookSample.GpuFan == 2500
                && notebookSample.GpuFanIsChassis
                && notebookReadings.All(row =>
                    row.Provider == AsusNotebookTelemetry.Source && !row.IsGpuMetric
                ),
            "Notebook firmware RPM must reach cooling without masquerading as GPU telemetry"
        );
        Check(
            CpuSensorBroker.Decode(notebookFrame, null, 0, notebookTime, AsusBoardTelemetry.Board).Count == 0
                && AsusNotebookTelemetry.Map(notebook, AsusNotebookTelemetry.Endpoint.CpuFan, 0xFFFFFFFE)
                    == null,
            "Unrelated boards and unsupported firmware results must be rejected"
        );
        notebookSample.Sensors.Single(row => row.Metric == SensorMetric.ChassisCpuFan).Value = 2050;
        Check(
            !AsusNotebookTelemetry.Validate(notebookSample.Sensors[0], notebook),
            "Tachometer precision must agree with the firmware endpoint"
        );
        var inlet = AsusBoardTelemetry.Map(AsusBoardTelemetry.Board, 100859962, "Water In T Sensor", 251);
        var fan = AsusBoardTelemetry.Map(AsusBoardTelemetry.Board, 100925459, "CPU Fan", 0);
        Check(
            inlet != null
                && inlet.Value == 25.1
                && inlet.Metric == SensorMetric.WaterIn
                && fan != null
                && fan.Value == 0
                && fan.Metric == SensorMetric.CpuHeaderFan,
            "ASUS temperature and fan units"
        );
        Check(
            AsusBoardTelemetry.Map(
                AsusBoardTelemetry.Board,
                100859963,
                "Water Out T Sensor",
                unchecked((uint)-3000)
            ) == null
                && AsusBoardTelemetry.Map(AsusBoardTelemetry.Board, 100925459, "W_PUMP+", 500) == null
                && AsusBoardTelemetry.Map("Other board", 100925459, "CPU Fan", 500) == null,
            "Unplugged, mismatched and unknown sensors"
        );
        var boardTime = DateTime.UtcNow;
        var boardFrame = CpuSensorBroker.Encode(new[] { inlet, fan }, boardTime);
        Check(
            CpuSensorBroker.Decode(boardFrame, null, 0, boardTime, AsusBoardTelemetry.Board).Count == 2
                && CpuSensorBroker.Decode(boardFrame, null, 0, boardTime, "Other board").Count == 0
                && CpuSensorBroker
                    .Decode(boardFrame, null, 0, boardTime.AddSeconds(4), AsusBoardTelemetry.Board)
                    .Count == 0,
            "Board telemetry must have a matching board and a fresh sample"
        );
        var thermal = WindowsCoolingSensors.MapTemperature(@"ACPI\ThermalZone\TZ00_0", 3021, true);
        Check(
            thermal != null
                && Math.Abs(thermal.Value - 28.95) < 0.001
                && thermal.Metric == SensorMetric.Unknown,
            "Firmware temperatures must be converted from tenths of a kelvin without implying a specific sensor"
        );
        Check(
            WindowsCoolingSensors.MapTemperature("TZ00", 0, true) == null
                && WindowsCoolingSensors.MapTemperature("TZ00", 3021, false) == null
                && WindowsCoolingSensors.MapTachometer("FAN", null, null) == null,
            "Unknown or inactive firmware sensors must remain unavailable"
        );
        var tachometer = WindowsCoolingSensors.MapTachometer("FAN", null, 0);
        Check(
            tachometer != null && tachometer.Metric == SensorMetric.Fan && tachometer.Value == 0,
            "A measured stopped fan must be distinct from an unavailable reading"
        );
        const string intelModel = "13th Gen Intel Core i7-13700K";
        var captured = DateTime.UtcNow;
        var brokerRow = new SensorReading
        {
            Key = "LibreHardwareMonitor:/intelcpu/0/power/0",
            Sensor = "CPU [#0]: " + intelModel,
            Label = "CPU Package Power",
            Unit = "W",
            Metric = SensorMetric.CpuPower,
            Value = 71,
        };
        var brokerFrame = CpuSensorBroker.Encode(new[] { brokerRow }, captured);
        Check(
            CpuSensorBroker.Decode(brokerFrame, intelModel, 1, captured).Single().Value == 71
                && CpuSensorBroker.Decode(brokerFrame, intelModel, 1, captured.AddSeconds(4)).Count == 0
                && CpuSensorBroker.Decode(brokerFrame, intelModel, 2, captured).Count == 0
                && CpuSensorBroker.Decode(brokerFrame, "Intel Core i9-14900K", 1, captured).Count == 0,
            "Protected CPU responses need fresh, attributable readings"
        );
        brokerRow.Unit = "MHz";
        Check(
            CpuSensorBroker
                .Decode(CpuSensorBroker.Encode(new[] { brokerRow }, captured), intelModel, 1, captured)
                .Count == 0,
            "A protected CPU response must have the correct unit"
        );
        Check(
            LibreCpuSource.IsMeasuredIntelClock(5300, 3400.00001)
                && !LibreCpuSource.IsMeasuredIntelClock(3400, 3400.00001)
                && !LibreCpuSource.IsMeasuredIntelClock(5300, 0)
                && !LibreCpuSource.IsMeasuredIntelClock(0, 3400)
                && !LibreCpuSource.IsMeasuredIntelClock(Double.NaN, 3400),
            "Intel timestamp-clock fallbacks must not look like live core clocks"
        );
        Check(
            LibreCpuSource.Matches(
                "13th Gen Intel(R) Core(TM) i7-13700K",
                "13th Gen Intel Core i7-13700K",
                1
            ),
            "Matching CPU identifiers rejected"
        );
        const string amdModel = "AMD Ryzen 9 6900HS";
        Check(
            LibreCpuSource.PackagePath(amdModel, 1) == "/amdcpu/0"
                && LibreCpuSource.Matches(amdModel, amdModel, 1)
                && !LibreCpuSource.Matches(amdModel, amdModel, 2),
            "AMD hardware identity must be supported for one matched physical package"
        );
        var amdRow = new SensorReading
        {
            Key = "LibreHardwareMonitor:/amdcpu/0/temperature/0",
            Sensor = "CPU [#0]: " + amdModel,
            Label = "Core (Tctl/Tdie)",
            Unit = "°C",
            Metric = SensorMetric.CpuTemperature,
            Value = 61,
        };
        var amdFrame = CpuSensorBroker.Encode(new[] { amdRow }, captured);
        Check(
            CpuSensorBroker.Decode(amdFrame, amdModel, 1, captured).Single().Device == "/amdcpu/0"
                && CpuSensorBroker.Decode(amdFrame, intelModel, 1, captured).Count == 0,
            "AMD readings must retain a vendor-specific identity"
        );
        amdRow.Key = "LibreHardwareMonitor:/intelcpu/0/temperature/0";
        Check(
            CpuSensorBroker
                .Decode(CpuSensorBroker.Encode(new[] { amdRow }, captured), amdModel, 1, captured)
                .Count == 0,
            "A broker frame claiming AMD data on an Intel path must be rejected"
        );
        Check(
            !LibreCpuSource.Matches("13th Gen Intel(R) Core(TM) i7-13700K", "13th Gen Intel Core i7-13700", 1)
                && !LibreCpuSource.Matches(
                    "13th Gen Intel(R) Core(TM) i7-13700K",
                    "13th Gen Intel Core i9-13900K",
                    1
                )
                && !LibreCpuSource.Matches(
                    "13th Gen Intel(R) Core(TM) i7-13700K",
                    "13th Gen Intel Core i7-13700K",
                    2
                )
                && !LibreCpuSource.Matches(amdModel, "AMD Ryzen 9 6900HX", 1),
            "Unverified or ambiguous CPU accepted"
        );
        var preferredCpu = new Source { Name = "HWiNFO" };
        var cpuFallback = new CpuSource();
        preferredCpu.Rows.Add(
            new SensorReading
            {
                Sensor = "CPU [#0]: Intel",
                Provider = "HWiNFO",
                Metric = SensorMetric.CpuTemperature,
                Unit = "°C",
                Value = 38,
            }
        );
        using (
            var selector = new SensorSources(
                preferredCpu,
                new Source { Name = "GPU" },
                null,
                null,
                cpuFallback
            )
        )
        {
            var s = new MonitorSnapshot();
            selector.Read(s, 0, true, cpuModel: "Intel Core i7-13700K", cpuPackages: 1);
            MonitoringSampler.FillSensors(s, null, null);
            Check(
                s.CpuTemperature == 38 && cpuFallback.Requests == 0,
                "Preferred CPU reading should suppress independent polling"
            );
            preferredCpu.Rows.Clear();
            s = new MonitorSnapshot();
            selector.Read(s, 1, true, cpuModel: "Intel Core i7-13700K", cpuPackages: 1);
            MonitoringSampler.FillSensors(s, null, null);
            Check(
                s.CpuTemperature == 41 && cpuFallback.Requests == 1,
                "Independent CPU fallback was not published"
            );
            cpuFallback.Fail = true;
            s = new MonitorSnapshot();
            selector.Read(s, 2, true, cpuModel: "Intel Core i7-13700K", cpuPackages: 1);
            MonitoringSampler.FillSensors(s, null, null);
            Check(
                !s.CpuTemperature.HasValue
                    && s.SensorStatus.Contains("Independent CPU temperature unavailable"),
                "Failed independent read retained old temperature or hid its failure"
            );
            selector.Read(new MonitorSnapshot(), 3, true, cpuModel: "Intel Core i7-13700K", cpuPackages: 1);
            Check(cpuFallback.Requests == 2, "Failed provider did not back off");
            cpuFallback.Fail = false;
            s = new MonitorSnapshot();
            selector.Read(s, 33, true, cpuModel: "Intel Core i7-13700K", cpuPackages: 1);
            MonitoringSampler.FillSensors(s, null, null);
            Check(s.CpuTemperature == 41, "Provider did not recover after backoff");
        }
        if (args.Length > 0)
            CheckNativeNvidiaFixture(args[0]);
        if (args.Length > 1)
            CheckSingleNativeNvidiaFixture(args[1]);
        CheckWddmTelemetry();
        CheckNvidiaTelemetry();
        CheckLaptopTelemetry();
        var shared = new Source { Name = "HWiNFO", Unavailable = true };
        var driver = new Source { Name = "Fixture driver" };
        driver.Rows.Add(
            new SensorReading
            {
                Provider = driver.Name,
                Sensor = "NVIDIA test GPU",
                Metric = SensorMetric.GpuClock,
                Label = "driver-local caption",
                Unit = "MHz",
                Value = 0,
            }
        );
        using (var sources = new SensorSources(shared, driver))
        {
            var sample = Read(sources, 0, true);
            Check(
                sample.GpuClock == 0
                    && sample.GpuName == "NVIDIA test GPU"
                    && sample.SensorStatus.Contains(driver.Name),
                "Normalized driver data, model, source or measured zero lost"
            );
            Check(
                !sample.GpuHotspot.HasValue && !sample.CpuClock.HasValue,
                "Missing sensors became readings"
            );
            Check(
                Read(sources, 1, true).GpuClock == 0 && shared.Requests == 1,
                "Missing shared-memory feed repeatedly probed"
            );
            var settings = Read(sources, 2, false);
            Check(
                !settings.GpuClock.HasValue && driver.Requests == 2 && driver.Closed == 1,
                "Sensor selection kept polling the GPU driver"
            );
            shared.Unavailable = false;
            shared.Rows.Add(
                new SensorReading
                {
                    Provider = shared.Name,
                    Sensor = "GPU [#0]: Previously configured GPU",
                    Metric = SensorMetric.GpuClock,
                    Label = "GPU Clock",
                    Unit = "MHz",
                    Value = 700,
                }
            );
            sample = Read(sources, 31, true);
            Check(
                sample.GpuClock == 700
                    && sample.GpuName == "Previously configured GPU"
                    && (driver.LastRequest.Missing & GpuFields.GraphicsClock) == 0
                    && !driver.LastRequest.AcceptsModel("NVIDIA test GPU"),
                "Existing shared clock was reread or different GPU accepted"
            );
            shared.Unavailable = true;
            driver.Unavailable = true;
            sample = Read(sources, 32, true);
            Check(
                !sample.GpuClock.HasValue && sample.SensorStatus.Contains("unavailable"),
                "Failed sources retained previous metrics"
            );
            driver.Unavailable = false;
            Check(
                !Read(sources, 33, true).GpuClock.HasValue && Read(sources, 63, true).GpuClock == 0,
                "Source reopen cooldown or recovery failed"
            );
        }
        var partial = new Source { Name = "HWiNFO" };
        partial.Rows.Add(
            new SensorReading
            {
                Provider = partial.Name,
                Sensor = "Board",
                Metric = SensorMetric.WaterIn,
                Label = "Water in",
                Unit = "°C",
                Value = 30,
            }
        );
        using (var sources = new SensorSources(partial, driver))
        {
            var sample = Read(sources, 0, true);
            Check(
                sample.GpuClock == 0 && sample.CoolantTemperature == 30 && sample.SensorStatus.Contains("+"),
                "CPU/board-only feed suppressed the driver"
            );
            partial.Rows.Add(
                new SensorReading
                {
                    Provider = partial.Name,
                    Sensor = "GPU [#0]: NVIDIA test GPU",
                    Metric = SensorMetric.GpuClock,
                    Unit = "MHz",
                    Value = -1,
                }
            );
            partial.Rows.Add(
                new SensorReading
                {
                    Provider = partial.Name,
                    Sensor = "GPU [#0]: NVIDIA test GPU",
                    Metric = SensorMetric.GpuPower,
                    Unit = "W",
                    Value = 0,
                }
            );
            sample = Read(sources, 1, true);
            Check(
                sample.GpuPower == 0
                    && sample.GpuClock == 0
                    && (driver.LastRequest.Missing & GpuFields.Power) == 0
                    && (driver.LastRequest.Missing & GpuFields.GraphicsClock) != 0
                    && driver.LastRequest.AcceptsModel("NVIDIA test GPU"),
                "Invalid reading blocked fallback or valid zero was polled again"
            );
            partial.Rows.Add(
                new SensorReading
                {
                    Provider = partial.Name,
                    Sensor = "GPU [#0]: Other GPU",
                    Metric = SensorMetric.GpuTemperature,
                    Unit = "°C",
                    Value = 33,
                }
            );
            int count = driver.Requests;
            sample = Read(sources, 2, true);
            Check(
                !sample.GpuClock.HasValue && driver.Requests == count,
                "Mixed GPU identities received supplemental readings"
            );
        }
        var hybrid = new Source { Name = "HWiNFO" };
        hybrid.Rows.Add(
            new SensorReading
            {
                Provider = hybrid.Name,
                Sensor = "GPU [#0]: Integrated",
                Label = "GPU Power",
                Unit = "W",
                Value = 9,
            }
        );
        hybrid.Rows.Add(
            new SensorReading
            {
                Provider = hybrid.Name,
                Sensor = "GPU [#1]: NVIDIA test GPU",
                Label = "GPU Power",
                Unit = "W",
                Value = 45,
            }
        );
        foreach (var row in hybrid.Rows)
        {
            HwInfoSource.IdentifyGpu(row);
            row.Metric = HwInfoSource.Classify(row);
        }
        using (var sources = new SensorSources(hybrid, driver))
        {
            var sample = Read(sources, 0, true, "NVIDIA test GPU");
            Check(
                sample.GpuPower == 45 && sample.GpuClock == 0 && sample.GpuName == "NVIDIA test GPU",
                "Secondary adapter telemetry was lost or paired with integrated power"
            );
            sample = Read(sources, 1, true, "NVIDIA test GPU", true);
            Check(
                !sample.GpuClock.HasValue && !sample.GpuPower.HasValue,
                "Duplicate Windows adapter models allowed ambiguous deep telemetry"
            );
            hybrid.Rows[0].Sensor = "GPU [#0]: NVIDIA test GPU";
            sample = Read(sources, 2, true, "NVIDIA test GPU");
            Check(
                !sample.GpuPower.HasValue && !sample.GpuClock.HasValue,
                "Different shared GPU indices with identical model were merged"
            );
        }
        var mixed = new MonitorSnapshot();
        mixed.Sensors.Add(
            new SensorReading
            {
                Sensor = "GPU [#0]: Test",
                Label = "GPU Temperature",
                Unit = "°F",
                Value = 78,
            }
        );
        mixed.Sensors.Add(
            new SensorReading
            {
                Sensor = "GPU [#0]: Test",
                Label = "GPU Core Load",
                Unit = "%",
                Value = 101,
            }
        );
        mixed.Sensors.Add(
            new SensorReading
            {
                Sensor = "GPU [#0]: Test",
                Label = "GPU Clock",
                Unit = "MHz",
                Value = Double.NaN,
            }
        );
        mixed.Sensors.Add(
            new SensorReading
            {
                Sensor = "Corsair",
                Device = "A",
                Label = "PSU Power Out",
                Unit = "W",
                Value = 0,
            }
        );
        mixed.Sensors.Add(
            new SensorReading
            {
                Sensor = "Corsair",
                Device = "B",
                Label = "PSU Power In",
                Unit = "W",
                Value = 555,
            }
        );
        MonitoringSampler.FillSensors(mixed, null, null);
        Check(
            !mixed.GpuTemperature.HasValue && !mixed.GpuClock.HasValue && !mixed.Gpu.HasValue,
            "Wrong units or invalid telemetry leaked into dashboard"
        );
        Check(mixed.PsuPowerOut == 0 && !mixed.PsuPowerIn.HasValue, "Same-model PSUs were cross-paired");
        Console.WriteLine(
            "PASS: normalized native metric, zero and missing values, provider recovery/backoff, preferences demand, single owner, unit and device checks."
        );
    }
}
