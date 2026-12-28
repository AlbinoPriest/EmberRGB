using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    internal static class LibreBoardTelemetry
    {
        const string Prefix = "LibreHardwareMonitor:/board/";

        // Under the ISA mutex. Only change bit 4 of a verified NCT6798D.
        // Never overwrite another owner's changes to unrelated bits.
        internal static bool WithMonitorAccess(bool approved, Func<byte> read, Action<byte> write,
            Action sample, Action restoreFailed)
        {
            byte original = read();
            if (original == 0xff || read() != original)
                return false;
            if ((original & 0x10) == 0)
            {
                sample();
                return true;
            }
            if (!approved)
                return false;
            byte opened = (byte)(original & ~0x10);
            bool restored = false;
            try
            {
                write(opened);
                if (read() != opened)
                    return false;
                sample();
            }
            finally
            {
                try
                {
                    for (int attempt = 0; attempt < 3 && !restored; attempt++)
                    {
                        byte current = read();
                        if (current == 0xff)
                            continue;
                        if ((current & 0x10) == 0)
                            write((byte)(current | 0x10));
                        byte check = read();
                        restored = check != 0xff && (check & 0x10) != 0;
                    }
                }
                finally
                {
                    if (!restored)
                        restoreFailed();
                }
            }
            return restored;
        }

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
                    temperature ? (channel == "ec/water-in" ? SensorMetric.WaterIn : SensorMetric.Unknown)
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
            if (row.Key.StartsWith(BoardPrefix(board) + "ec/", StringComparison.Ordinal))
            {
                bool thermal = row.Unit == "°C";
                var channel = EcChannel(row.Label, thermal);
                if (channel == null || row.Key != BoardPrefix(board) + channel)
                    return false;
                if (!thermal)
                    return row.Unit == "RPM" && row.Metric == SensorMetric.Fan && row.Value <= 20000;
                bool water = channel == "ec/water-in";
                return row.Metric == (water ? SensorMetric.WaterIn : SensorMetric.Unknown)
                    && row.Value >= -30
                    && row.Value <= (water || channel == "ec/water-out" ? 100 : 125);
            }
            return BoardFanChip.ValidChannel(row.Key.Substring(BoardPrefix(board).Length))
                && row.Unit == "RPM"
                && row.Value <= 20000
                && row.Metric == (row.Label == "CPU Fan" ? SensorMetric.CpuHeaderFan : SensorMetric.Fan);
        }

        // Descriptors from LibreHardwareMonitor 0.9.6 EmbeddedController.cs.
        // Firmware "CPU" is not equivalent to die temperature. Only an explicit
        // coolant inlet may supply the dashboard's Water In slot.
        internal static string EcChannel(string label, bool thermal)
        {
            if (thermal)
            {
                switch (label)
                {
                    case "Water In":
                        return "ec/water-in";
                    case "Water Out":
                        return "ec/water-out";
                    case "Water Block In":
                        return "ec/water-block-in";
                    case "T Sensor":
                        return "ec/t-sensor";
                    case "T Sensor 2":
                        return "ec/t-sensor-2";
                    case "VRM":
                        return "ec/vrm";
                    case "Chipset":
                        return "ec/chipset";
                    case "Motherboard":
                        return "ec/motherboard";
                }
            }
            else
            {
                switch (label)
                {
                    case "CPU Optional Fan":
                        return "ec/cpu-optional-fan";
                    case "Chipset Fan":
                        return "ec/chipset-fan";
                    case "VRM Heat Sink Fan":
                        return "ec/vrm-fan";
                    case "Water Pump":
                        return "ec/water-pump";
                }
            }
            return null;
        }

        internal static SensorReading MapEc(
            string board,
            string label,
            bool thermal,
            byte first,
            byte second,
            bool littleEndian,
            int blank,
            float factor,
            float offset
        )
        {
            string key = EcChannel(label, thermal);
            if (key == null)
                return null;
            int value = thermal
                ? unchecked((sbyte)first)
                : unchecked((short)(littleEndian ? second << 8 | first : first << 8 | second));
            if (value == blank || (!thermal && value < 0))
                return null;
            return Map(board, key, label, value * factor + offset, thermal);
        }

        internal static IList<SensorReading> WithOptionalAsus(
            string board,
            IList<SensorReading> direct,
            Func<string, IList<SensorReading>> fallback
        )
        {
            if (
                !AsusBoardTelemetry.Supports(board)
                || (
                    direct.Any(row => row.Metric == SensorMetric.CpuHeaderFan)
                    && direct.Any(row => row.Metric == SensorMetric.WaterIn)
                )
            )
                return direct;
            return PreferDirect(direct, fallback(board));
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
            switch (label)
            {
                case "Waterpump":
                    return "W_PUMP+";
                case "Water Out":
                    return "Water Out T Sensor";
                case "Motherboard":
                    return "MotherBoard";
                case "CPU Optional Fan":
                    return "CPU OPT Fan";
                default:
                    return label;
            }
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
            return left.Unit == right.Unit
                && EquivalentFanLabel(left.Label) == EquivalentFanLabel(right.Label);
        }
    }
}
