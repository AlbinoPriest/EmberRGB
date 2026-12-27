using System;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    // ProcessorInformation returns a record per logical processor. This OS clock
    // is MaxMhz times the Windows-reported throttle, distinct from core telemetry.
    internal sealed class WindowsProcessorClock
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Record
        {
            internal uint Number,
                Maximum,
                Current,
                Limit,
                MaxIdleState,
                IdleState;
        }

        [DllImport("kernel32.dll")]
        static extern uint GetActiveProcessorCount(ushort group);

        [DllImport("kernel32.dll")]
        static extern ushort GetActiveProcessorGroupCount();

        [DllImport("powrprof.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern uint CallNtPowerInformation(
            int level,
            IntPtr input,
            uint inputSize,
            [Out] Record[] output,
            uint outputSize
        );

        Record[] records;

        internal static double? Highest(Record[] readings)
        {
            uint highest = 0;
            if (readings == null || readings.Length == 0)
                return null;
            for (int i = 0; i < readings.Length; i++)
            {
                var row = readings[i];
                if (
                    row.Number != (uint)i
                    || row.Maximum == 0
                    || row.Current == 0
                    || row.Current > row.Maximum
                )
                    return null;
                highest = Math.Max(highest, row.Current);
            }
            return highest;
        }

        internal double? Read()
        {
            // The ABI has no processor group ID; avoid attributing a partial group.
            if (GetActiveProcessorGroupCount() != 1)
                return null;
            uint count = GetActiveProcessorCount(0);
            if (count == 0 || count > 64)
                return null;
            if (records == null || records.Length != count)
                records = new Record[count];
            if (
                CallNtPowerInformation(
                    11,
                    IntPtr.Zero,
                    0,
                    records,
                    (uint)(Marshal.SizeOf(typeof(Record)) * count)
                ) != 0
            )
                return null;
            return Highest(records);
        }
    }
}
