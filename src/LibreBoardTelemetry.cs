using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    internal static class LibreBoardTelemetry
    {
        const string Prefix = "LibreHardwareMonitor:/board/";

        internal static double? FanRpm(byte high, byte low)
        {
            int count = (high << 5) | (low & 31);
            if (count < 0x15)
                return null;
            return count == 0x1fff ? 0 : 1350000.0 / count;
        }

        static string BoardPrefix(string board)
        {
            return Prefix + Uri.EscapeDataString(board.Trim().ToUpperInvariant()) + "/";
        }

        internal static SensorReading Map(
            string board,
            string channel,
            string label,
            double value,
            bool temperature
        )
        {
            if (String.IsNullOrWhiteSpace(board))
                return null;
            var row = new SensorReading
            {
                Key = BoardPrefix(board) + channel,
                Device = board,
                Sensor = board,
                Label = label,
                Value = value,
                Unit = temperature ? "°C" : "RPM",
                Provider = LibreHardwareSensorMapper.Provider,
                Metric =
                    temperature ? SensorMetric.WaterIn
                    : label == "CPU Fan" ? SensorMetric.CpuHeaderFan
                    : SensorMetric.Fan,
            };
            return Validate(row, board) ? row : null;
        }

        internal static bool Validate(SensorReading row, string board)
        {
            if (
                String.IsNullOrWhiteSpace(board)
                || !String.Equals(row.Sensor, board, StringComparison.OrdinalIgnoreCase)
                || !row.Key.StartsWith(BoardPrefix(board), StringComparison.Ordinal)
                || !row.HasValidValue
                || String.IsNullOrWhiteSpace(row.Label)
            )
                return false;
            if (row.Metric == SensorMetric.WaterIn)
                return row.Key == BoardPrefix(board) + "ec/water-in"
                    && row.Label == "Water In"
                    && row.Unit == "°C"
                    && row.Value >= -30
                    && row.Value <= 100;
            return row.Key.StartsWith(BoardPrefix(board) + "nct6798d/fan/", StringComparison.Ordinal)
                && row.Unit == "RPM"
                && row.Value <= 20000
                && row.Metric == (row.Label == "CPU Fan" ? SensorMetric.CpuHeaderFan : SensorMetric.Fan);
        }

        internal static List<SensorReading> PreferDirect(
            IEnumerable<SensorReading> direct,
            IEnumerable<SensorReading> fallback
        )
        {
            var rows = direct
                .GroupBy(row => row.Key, StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .Select(group => group.First())
                .ToList();
            rows.AddRange(
                fallback.Where(row => !rows.Any(independent => SameChannel(independent, row))).ToArray()
            );
            return rows;
        }

        internal static string EquivalentFanLabel(string label)
        {
            return label == "Waterpump" ? "W_PUMP+" : label;
        }

        internal static bool MatchesSavedKey(SensorReading row, string key)
        {
            if (row.Key == key)
                return true;
            return row.Provider == LibreHardwareSensorMapper.Provider
                && Validate(row, row.Device)
                && AsusBoardTelemetry.MatchesReplacement(
                    row.Device,
                    key,
                    EquivalentFanLabel(row.Label),
                    row.Metric
                );
        }

        static bool SameChannel(SensorReading left, SensorReading right)
        {
            if (left.Metric == SensorMetric.WaterIn)
                return right.Metric == SensorMetric.WaterIn;
            return left.Unit == "RPM"
                && right.Unit == "RPM"
                && EquivalentFanLabel(left.Label) == EquivalentFanLabel(right.Label);
        }
    }
}
