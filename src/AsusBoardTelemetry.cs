using System;
using System.Collections.Generic;
using System.Globalization;

namespace EmberRGB
{
    internal static class AsusBoardTelemetry
    {
        internal const string PipeName = "EmberRGB.AsusBoardSensors.v1";
        internal const string Provider = "ASUS Hardware Monitor";
        internal const string Board = "ROG MAXIMUS Z690 HERO";
        const string KeyPrefix = "ASUS Hardware Monitor:Z690-HERO:";

        sealed class Channel
        {
            internal readonly string Name,
                Unit;
            internal readonly SensorMetric Metric;

            internal Channel(string name, string unit, SensorMetric metric)
            {
                Name = name;
                Unit = unit;
                Metric = metric;
            }
        }

        // From the ASUS Hardware Monitor sensor collection on the Z690 Hero.
        // Readings are RPM or tenths of a degree Celsius. Unavailable temperature is -3000.
        static readonly Dictionary<uint, Channel> Channels = new Dictionary<uint, Channel>
        {
            { 100925459, new Channel("CPU Fan", "RPM", SensorMetric.CpuHeaderFan) },
            { 100925475, new Channel("CPU OPT Fan", "RPM", SensorMetric.Fan) },
            { 100925555, new Channel("Chassis Fan 1", "RPM", SensorMetric.Fan) },
            { 100925571, new Channel("Chassis Fan 2", "RPM", SensorMetric.Fan) },
            { 100925587, new Channel("Chassis Fan 3", "RPM", SensorMetric.Fan) },
            { 100925635, new Channel("Chassis Fan 4", "RPM", SensorMetric.Fan) },
            { 100925603, new Channel("W_PUMP+", "RPM", SensorMetric.Fan) },
            { 100925619, new Channel("AIO Pump", "RPM", SensorMetric.Fan) },
            { 100859924, new Channel("MotherBoard", "°C", SensorMetric.Unknown) },
            { 100859944, new Channel("Chipset", "°C", SensorMetric.Unknown) },
            { 100859952, new Channel("T Sensor", "°C", SensorMetric.Unknown) },
            { 100859960, new Channel("VRM", "°C", SensorMetric.Unknown) },
            { 100859962, new Channel("Water In T Sensor", "°C", SensorMetric.WaterIn) },
            { 100859963, new Channel("Water Out T Sensor", "°C", SensorMetric.Unknown) },
        };

        internal static bool Supports(string board)
        {
            return String.Equals(board, Board, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool MatchesReplacement(string board, string key, string label, SensorMetric metric)
        {
            uint id;
            Channel channel;
            return Supports(board)
                && key != null
                && key.StartsWith(KeyPrefix, StringComparison.Ordinal)
                && UInt32.TryParse(
                    key.Substring(KeyPrefix.Length),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out id
                )
                && Channels.TryGetValue(id, out channel)
                && channel.Metric == metric
                && (metric == SensorMetric.WaterIn || channel.Name == label);
        }

        internal static bool Matches(uint id, string label)
        {
            Channel channel;
            return Channels.TryGetValue(id, out channel)
                && String.Equals(channel.Name, label, StringComparison.OrdinalIgnoreCase);
        }

        internal static SensorReading Map(string board, uint id, string label, uint raw)
        {
            if (!Supports(board) || !Matches(id, label))
                return null;
            var channel = Channels[id];
            double value = channel.Unit == "RPM" ? raw : unchecked((int)raw) / 10.0;
            if (!ValidValue(channel, value))
                return null;
            return new SensorReading
            {
                Key = KeyPrefix + id.ToString(CultureInfo.InvariantCulture),
                Device = Board,
                Sensor = Board,
                Provider = Provider,
                Label = channel.Name,
                Unit = channel.Unit,
                Metric = channel.Metric,
                Value = value,
            };
        }

        internal static bool Validate(SensorReading row, string board)
        {
            uint id;
            if (
                !Supports(board)
                || !Supports(row.Sensor)
                || !row.Key.StartsWith(KeyPrefix, StringComparison.Ordinal)
                || !UInt32.TryParse(
                    row.Key.Substring(KeyPrefix.Length),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out id
                )
                || !Matches(id, row.Label)
            )
                return false;
            var channel = Channels[id];
            return row.Metric == channel.Metric && row.Unit == channel.Unit && ValidValue(channel, row.Value);
        }

        static bool ValidValue(Channel channel, double value)
        {
            return channel.Unit == "RPM" ? value >= 0 && value <= 20000 : value >= -40 && value <= 150;
        }
    }
}
