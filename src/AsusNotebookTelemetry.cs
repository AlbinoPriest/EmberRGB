using System;
using System.Linq;

namespace EmberRGB
{
    internal static class AsusNotebookTelemetry
    {
        internal const string Source = "ASUS notebook firmware";

        internal enum Endpoint : uint
        {
            CpuFan = 0x00110013,
            GpuFan = 0x00110014,
            CpuTemperature = 0x00120094,
        }

        internal static bool Supports(string model)
        {
            return !String.IsNullOrEmpty(model)
                && model
                    .Split(' ', '_', '-', '.', ',', '/')
                    .Contains("GA402RK", StringComparer.OrdinalIgnoreCase);
        }

        internal static double? Decode(Endpoint field, uint value)
        {
            if ((value & 0x10000) == 0)
                return null;
            uint raw = value & 0xffff;
            if (field == Endpoint.CpuTemperature)
                return raw > 0 && raw < 125 ? (double?)raw : null;
            if (field == Endpoint.CpuFan || field == Endpoint.GpuFan)
                return raw <= 120 ? (double?)(raw * 100) : null;
            return null;
        }

        static SensorReading Describe(string board, Endpoint endpoint)
        {
            var row = new SensorReading
            {
                Key = Source + ":" + endpoint,
                Device = board,
                Sensor = board,
                Provider = Source,
            };
            switch (endpoint)
            {
                case Endpoint.CpuFan:
                    row.Label = "Notebook CPU fan";
                    row.Unit = "RPM";
                    row.Metric = SensorMetric.ChassisCpuFan;
                    break;
                case Endpoint.GpuFan:
                    row.Label = "Notebook GPU fan";
                    row.Unit = "RPM";
                    row.Metric = SensorMetric.ChassisGpuFan;
                    break;
                case Endpoint.CpuTemperature:
                    row.Label = "Notebook CPU temperature";
                    row.Unit = "°C";
                    row.Metric = SensorMetric.CpuTemperature;
                    break;
                default:
                    return null;
            }
            return row;
        }

        internal static SensorReading Map(string board, Endpoint endpoint, uint status)
        {
            if (!Supports(board))
                return null;
            double? value = Decode(endpoint, status);
            if (!value.HasValue)
                return null;
            var row = Describe(board, endpoint);
            row.Value = value.Value;
            return row;
        }

        internal static bool Validate(SensorReading row, string board)
        {
            if (
                !Supports(board)
                || !String.Equals(board, row.Sensor, StringComparison.OrdinalIgnoreCase)
                || !row.HasValidValue
            )
                return false;
            foreach (Endpoint endpoint in new[] { Endpoint.CpuFan, Endpoint.GpuFan, Endpoint.CpuTemperature })
            {
                var expected = Describe(board, endpoint);
                if (row.Key != expected.Key)
                    continue;
                return row.Label == expected.Label
                    && row.Unit == expected.Unit
                    && row.Metric == expected.Metric
                    && (
                        endpoint == Endpoint.CpuTemperature
                            ? row.Value > 0 && row.Value < 125 && row.Value % 1 == 0
                            : row.Value <= 12000 && row.Value % 100 == 0
                    );
            }
            return false;
        }
    }
}
