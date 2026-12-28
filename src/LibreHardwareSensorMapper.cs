using System;
using System.Text.RegularExpressions;

namespace EmberRGB
{
    internal struct LibreHardwareSensorRecord
    {
        public string HardwareType,
            HardwareIdentifier,
            HardwareName,
            SensorType,
            Identifier,
            Name,
            AdapterLuid;
        public double? Value;
    }

    internal static class LibreHardwareSensorMapper
    {
        internal const string Provider = "LibreHardwareMonitor";
        static readonly Regex CoreName = new Regex(
            @"\A(?:(P|E)-|CPU )?Core #[0-9]+\z",
            RegexOptions.CultureInvariant
        );

        // Use the physical labels from the pinned library. Engine load and memory accounting
        // stay in the Windows/driver pipeline. GPU PPT and core-only watts are separate sensors.
        static SensorMetric GraphicsMetric(string type, string label)
        {
            if (type == "Temperature")
            {
                if (label == "GPU Core") return SensorMetric.GpuTemperature;
                if (label == "GPU Hot Spot") return SensorMetric.GpuHotspot;
            }
            if (type == "Clock")
            {
                if (label == "GPU Core") return SensorMetric.GpuClock;
                if (label == "GPU Memory") return SensorMetric.GpuMemoryClock;
            }
            if (type == "Power" && label == "GPU Package")
                return SensorMetric.GpuPower;
            if (type == "Fan")
                return SensorMetric.Fan;
            if (type == "SmallData")
            {
                if (label == "GPU Memory Used") return SensorMetric.GpuMemoryAllocated;
                if (label == "GPU Memory Free") return SensorMetric.GpuMemoryAvailable;
            }
            return SensorMetric.Unknown;
        }

        internal static bool AcceptsGraphicsValue(string type, string label, double value)
        {
            SensorMetric metric = GraphicsMetric(type, label);
            return metric == SensorMetric.Unknown || GraphicsValue(metric, value);
        }

        static bool GraphicsValue(SensorMetric metric, double value)
        {
            if (metric == SensorMetric.GpuTemperature || metric == SensorMetric.GpuHotspot)
                return value > 0 && value <= 150;
            if (metric == SensorMetric.GpuClock || metric == SensorMetric.GpuMemoryClock)
                return value > 0 && value <= 20000;
            if (metric == SensorMetric.GpuPower)
                return value >= 0 && value <= 2000;
            if (metric == SensorMetric.GpuMemoryAllocated || metric == SensorMetric.GpuMemoryAvailable)
                return value >= 0 && value <= 1048576;
            return value >= 0 && value <= 30000;
        }

        internal static SensorReading Map(LibreHardwareSensorRecord record)
        {
            if (
                !record.Value.HasValue
                || String.IsNullOrWhiteSpace(record.Identifier)
                || String.IsNullOrWhiteSpace(record.HardwareIdentifier)
                || String.IsNullOrWhiteSpace(record.Name)
            )
                return null;

            string unit,
                label = record.Name;
            string deviceName = String.IsNullOrWhiteSpace(record.HardwareName)
                ? record.HardwareIdentifier
                : record.HardwareName;
            SensorMetric metric;
            switch (record.HardwareType)
            {
                case "Cpu":
                    // The existing monitoring view represents the first package only.
                    if (
                        record.HardwareIdentifier != "/intelcpu/0"
                        && record.HardwareIdentifier != "/amdcpu/0"
                    )
                        return null;
                    deviceName = "CPU [#0]: " + deviceName;
                    switch (record.SensorType)
                    {
                        case "Temperature":
                            bool intel = record.HardwareIdentifier == "/intelcpu/0";
                            if (
                                intel
                                    ? label != "CPU Package"
                                    : (label != "Core (Tctl/Tdie)" && label != "Core (Tdie)")
                            )
                                return null;
                            if (record.Value.Value < 0 || record.Value.Value > 150)
                                return null;
                            metric = SensorMetric.CpuTemperature;
                            unit = "°C";
                            break;
                        case "Power":
                            if (
                                label
                                    != (
                                        record.HardwareIdentifier == "/intelcpu/0" ? "CPU Package" : "Package"
                                    )
                                || record.Value.Value <= 0
                            )
                                return null;
                            metric = SensorMetric.CpuPower;
                            label = "CPU Package Power";
                            unit = "W";
                            break;
                        case "Clock":
                            var core = CoreName.Match(label);
                            if (
                                (!core.Success && label != "CPU Core")
                                || record.Value.Value <= 0
                                || record.Value.Value > 10000
                            )
                                return null;
                            string kind = core.Groups[1].Value;
                            metric =
                                kind == "P" ? SensorMetric.PerformanceCoreClock
                                : kind == "E" ? SensorMetric.EfficiencyCoreClock
                                : SensorMetric.CoreClock;
                            label += " Clock";
                            unit = "MHz";
                            break;
                        default:
                            return null;
                    }
                    break;
                case "GpuNvidia":
                case "GpuAmd":
                case "GpuIntel":
                    if (String.IsNullOrEmpty(record.AdapterLuid))
                        return null;
                    metric = GraphicsMetric(record.SensorType, label);
                    if (metric == SensorMetric.Unknown || !GraphicsValue(metric, record.Value.Value))
                        return null;
                    unit = record.SensorType == "Temperature" ? "°C"
                        : record.SensorType == "Clock" ? "MHz"
                        : record.SensorType == "Power" ? "W"
                        : record.SensorType == "SmallData" ? "MiB" : "RPM";
                    break;
                case "Motherboard":
                case "SuperIO":
                case "EmbeddedController":
                    if (record.SensorType == "Fan")
                    {
                        unit = "RPM";
                        metric = SensorMetric.Fan;
                    }
                    else if (
                        record.HardwareType == "EmbeddedController"
                        && record.HardwareIdentifier == "/lpc/ec"
                        && record.SensorType == "Temperature"
                        && label == "Water In"
                        && record.Value.Value != -40
                    )
                    {
                        // LHM's board-specific EC definitions distinguish Water In from Water Out and use -40 for an empty probe.
                        unit = "°C";
                        metric = SensorMetric.WaterIn;
                    }
                    else
                    {
                        return null;
                    }
                    break;
                default:
                    return null;
            }

            var row = new SensorReading
            {
                Provider = Provider,
                Key = Provider + ":" + record.Identifier,
                Device = record.HardwareIdentifier,
                Sensor = deviceName,
                Label = label,
                Unit = unit,
                Metric = metric,
                Value = record.Value.Value,
            };
            return row.HasValidValue ? row : null;
        }
    }
}
