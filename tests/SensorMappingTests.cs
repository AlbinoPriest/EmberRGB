using System;
using System.Linq;
using EmberRGB;

static class SensorMappingTests
{
    static SensorReading Reading(string sensor, string label, string unit, double value)
    {
        return new SensorReading
        {
            Sensor = sensor,
            Label = label,
            Unit = unit,
            Value = value,
        };
    }

    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static SensorReading Bundled(
        string hardwareType,
        string hardwareId,
        string type,
        string label,
        double? value,
        int index = 0
    )
    {
        return LibreHardwareSensorMapper.Map(
            new LibreHardwareSensorRecord
            {
                HardwareType = hardwareType,
                HardwareIdentifier = hardwareId,
                HardwareName = "Fixture",
                SensorType = type,
                Identifier = hardwareId + "/" + type.ToLowerInvariant() + "/" + index,
                Name = label,
                Value = value,
            }
        );
    }

    static void TestBundledHardware()
    {
        const string intel = "/intelcpu/0",
            amd = "/amdcpu/0",
            ec = "/lpc/ec",
            superIo = "/lpc/nct6798d/0";
        var temp = Bundled("Cpu", intel, "Temperature", "CPU Package", 61);
        var power = Bundled("Cpu", intel, "Power", "CPU Package", 45);
        var performance = Bundled("Cpu", intel, "Clock", "P-Core #1", 5300, 1);
        var efficiency = Bundled("Cpu", intel, "Clock", "E-Core #1", 4100, 2);
        var fan = Bundled("SuperIO", superIo, "Fan", "Fan #1", 750, 1);
        var water = Bundled("EmbeddedController", ec, "Temperature", "Water In", 24);
        Check(
            fan.Metric == SensorMetric.Fan
                && fan.Unit == "RPM"
                && fan.Device == superIo
                && fan.Key == "LibreHardwareMonitor:/lpc/nct6798d/0/fan/1"
                && fan.Provider == LibreHardwareSensorMapper.Provider,
            "Generic motherboard fans must preserve their own selectable sensor identity"
        );
        Check(
            fan.Key == Bundled("SuperIO", superIo, "Fan", "CPU Fan", 755, 1).Key
                && fan.Key != Bundled("SuperIO", superIo, "Fan", "Fan #1", 750, 2).Key,
            "Fan keys must be independent of labels and values"
        );
        var sample = new MonitorSnapshot();
        sample.Sensors.AddRange(new[] { temp, power, performance, efficiency, fan, water });
        MonitoringSampler.FillSensors(sample, null, null);
        Check(
            sample.CpuName == "Fixture"
                && sample.CpuTemperature == 61
                && sample.CpuPower == 45
                && sample.CpuClock == 5300
                && sample.CpuEClock == 4100
                && sample.CpuAverageClock == 4700,
            "Bundled package readings and physical hybrid core clocks must reach the monitoring snapshot"
        );
        Check(
            sample.CoolantTemperature == 24 && !sample.CpuFan.HasValue && !sample.GpuFan.HasValue,
            "Only a verified water inlet may populate coolant and a generic fan must require selection"
        );
        MonitoringSampler.FillSensors(sample, fan.Key, null);
        Check(sample.CpuFan == 750, "The bundled fan must remain selectable by its stable key");
        Check(
            Bundled("Cpu", intel, "Clock", "CPU Core #1", 4500).Metric == SensorMetric.CoreClock
                && Bundled("Cpu", intel, "Clock", "CPU Core", 4500).Metric == SensorMetric.CoreClock
                && Bundled("Cpu", amd, "Clock", "Core #1", 4500).Metric == SensorMetric.CoreClock
                && Bundled("Cpu", amd, "Temperature", "Core (Tctl/Tdie)", 50).Metric
                    == SensorMetric.CpuTemperature
                && Bundled("Cpu", amd, "Temperature", "Core (Tdie)", 50).Metric == SensorMetric.CpuTemperature
                && Bundled("Cpu", amd, "Power", "Package", 42).Metric == SensorMetric.CpuPower,
            "Nonhybrid Intel and Ryzen sensor names must map"
        );
        Check(
            Bundled("Cpu", amd, "Temperature", "Core (Tctl)", 80) == null
                && Bundled("Cpu", intel, "Clock", "Bus Speed", 100) == null
                && Bundled("Cpu", amd, "Clock", "Core #1 (Effective)", 100) == null
                && Bundled("Cpu", intel, "Power", "CPU Cores", 40) == null
                && Bundled("Cpu", "/intelcpu/1", "Temperature", "CPU Package", 60) == null
                && Bundled("GpuNvidia", "/gpu-nvidia/0", "Fan", "GPU Fan", 1000) == null,
            "Unverified CPU and GPU data must not be assigned to existing readings"
        );
        Check(
            Bundled("SuperIO", superIo, "Temperature", "Water In", 24) == null
                && Bundled("EmbeddedController", ec, "Temperature", "Water Out", 24) == null
                && Bundled("EmbeddedController", ec, "Temperature", "Water In", -40) == null
                && Bundled("EmbeddedController", ec, "Temperature", "Water In", null) == null
                && Bundled("Cpu", intel, "Temperature", "CPU Package", Double.NaN) == null
                && Bundled("Cpu", intel, "Power", "CPU Package", Double.PositiveInfinity) == null
                && Bundled("SuperIO", superIo, "Fan", "Fan #1", -1) == null,
            "Unverified labels, missing readings, and invalid values must be excluded"
        );
    }

    static int Main()
    {
        try
        {
            TestBundledHardware();
            string cpu = "CPU [#0]: Fixture",
                gpu = "GPU [#0]: Fixture";
            var sample = new MonitorSnapshot();
            sample.Sensors.AddRange(
                new[]
                {
                    Reading(cpu, "P-core 0 Clock", "MHz", 5300),
                    Reading(cpu, "P-core 1 Clock", "MHz", 5400),
                    Reading(cpu, "E-core 8 Clock", "MHz", 4200),
                    Reading(cpu, "Bus Clock", "MHz", 100),
                    Reading(cpu, "Ring/LLC Clock", "MHz", 4500),
                    Reading(cpu, "P-core 0 T0 Effective Clock", "MHz", 300),
                    Reading(cpu, "Average Effective Clock", "MHz", 350),
                    Reading(cpu, "Total CPU Utility", "%", 12),
                    Reading(cpu + ": Enhanced", "CPU Package Power", "W", 34),
                    Reading(gpu, "GPU Power", "W", 29),
                    Reading(gpu, "GPU Hot Spot Temperature", "°C", 43),
                    Reading(gpu, "GPU Memory Clock", "MHz", 1400),
                    Reading("Corsair RM1000i", "PSU Power Out", "W", 160),
                    Reading("Corsair RM1000i", "PSU Power In (est)", "W", 178),
                    Reading("ASUS EC: Fixture", "Water In T Sensor", "°C", 25),
                }
            );
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.CpuClock == 5400
                    && sample.CpuClockLabel == "Fastest P-core"
                    && sample.CpuAverageClock == (5300 + 5400 + 4200) / 3.0
                    && sample.CpuEffectiveClock == 350
                    && sample.CpuCoreClocks.Count == 3,
                "Bus/ring/effective clocks contaminated physical core MHz"
            );
            Check(
                sample.CpuEClock == 4200 && sample.GpuHotspot == 43 && sample.GpuMemoryClock == 1400,
                "E-core/hotspot/memory-clock readings lost their verified units"
            );
            Check(
                sample.CpuPower == 34
                    && sample.GpuPower == 29
                    && sample.PsuPowerOut == 160
                    && sample.PsuPowerIn == 178
                    && sample.PsuPowerInEstimated
                    && sample.CoolantTemperature == 25,
                "Power or coolant mapping lost a verified sensor"
            );
            Check(
                sample
                    .Sensors.Where(r =>
                        r.Label != "Bus Clock"
                        && r.Label != "Ring/LLC Clock"
                        && r.Label != "P-core 0 T0 Effective Clock"
                    )
                    .All(MonitoringSampler.UsedSensor),
                "The filtered decoder excludes required detail readings"
            );
            Check(
                HwInfoSource.Classify(
                    Reading("ASUS ROG MAXIMUS Z690 HERO (Nuvoton)", "Water In T Sensor", "°C", 25)
                ) == SensorMetric.WaterIn,
                "ASUS board water sensor was not recognized"
            );
            Check(
                !MonitoringSampler.UsedSensor(Reading("Unrelated controller", "Water In T Sensor", "°C", 80)),
                "An unrelated temperature was mapped to coolant"
            );
            sample.Sensors.Add(Reading("Unrelated PSU", "PSU Power In", "W", 900));
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.PsuPowerIn == 178 && sample.PsuPowerInEstimated && sample.PsuName == "Corsair RM1000i",
                "Power input/output were paired across different PSUs"
            );
            sample.Sensors.Add(Reading("Corsair RM1000i", "PSU Power In", "W", 180));
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.PsuPowerIn == 180 && !sample.PsuPowerInEstimated,
                "Estimated PSU input displaced a direct reading"
            );
            sample.Sensors.Clear();
            sample.Sensors.Add(Reading(cpu, "Core 0 Clock", "MHz", 4500));
            sample.Sensors.Add(Reading(cpu, "Core 1 Clock", "MHz", -1));
            sample.Sensors.Add(Reading(cpu, "CPU Package Power", "W", -1));
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.CpuClock == 4500
                    && sample.CpuClockLabel == "Fastest core"
                    && sample.CpuCoreClocks.Count == 1
                    && !sample.CpuPower.HasValue
                    && !sample.PsuPowerOut.HasValue
                    && !sample.PsuPowerIn.HasValue
                    && !sample.CoolantTemperature.HasValue
                    && !sample.CpuEffectiveClock.HasValue,
                "Missing/invalid sources retained old values or invented power"
            );
            sample.Sensors.Clear();
            sample.Sensors.Add(Reading(cpu, "P-core 0 Clock", "MHz", 4800));
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                sample.CpuClockLabel == "Fastest core" && !sample.CpuEClock.HasValue,
                "A CPU with no E-core readings must show the generic core label"
            );
            sample.Sensors.Clear();
            MonitoringSampler.FillSensors(sample, null, null);
            Check(
                !sample.CpuEClock.HasValue && !sample.GpuHotspot.HasValue && !sample.GpuMemoryClock.HasValue,
                "Missing new sensor readings retained stale values"
            );
            Check(
                !sample.CpuClock.HasValue && !sample.CpuAverageClock.HasValue,
                "Removed CPU clocks remained visible"
            );
            try
            {
                var live = new MonitorSnapshot { Sensors = HwInfoFeed.Read() };
                MonitoringSampler.FillSensors(live, null, null);
                Console.WriteLine(
                    "Live read-only: "
                        + live.CpuClockLabel
                        + "="
                        + live.CpuClock
                        + " MHz; fastest E-core="
                        + live.CpuEClock
                        + " MHz; GPU memory clock="
                        + live.GpuMemoryClock
                        + " MHz; hotspot="
                        + live.GpuHotspot
                        + " °C; average core="
                        + live.CpuAverageClock
                        + " MHz; effective="
                        + live.CpuEffectiveClock
                        + " MHz; CPU="
                        + live.CpuPower
                        + " W; GPU="
                        + live.GpuPower
                        + " W; PSU output="
                        + live.PsuPowerOut
                        + " W; PSU input estimated="
                        + live.PsuPowerIn
                        + " W; coolant="
                        + live.CoolantTemperature
                        + " °C"
                );
            }
            catch (System.IO.IOException e)
            {
                Console.WriteLine("Live HWiNFO sample unavailable: " + e.Message);
            }
            Console.WriteLine(
                "PASS: core-clock separation, selected decoder fields, power accounting, exact coolant source, missing/invalid sensors and read-only live mapping."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
