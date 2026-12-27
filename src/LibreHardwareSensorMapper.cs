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
            Name;
        public double? Value;
    }

    internal static class LibreHardwareSensorMapper
    {
        internal const string Provider = "LibreHardwareMonitor";
        static readonly Regex CoreName = new Regex(
            @"\A(?:(P|E)-|CPU )?Core #[0-9]+\z",
            RegexOptions.CultureInvariant
        );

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
