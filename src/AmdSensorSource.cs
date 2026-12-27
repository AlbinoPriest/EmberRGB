using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    // AMD ADL PMLog. Registration requests only telemetry IDs advertised by the
    // installed display driver; this adapter has no performance/control setters.
    internal sealed class AmdSensorSource : ISensorSource
    {
        const string Library = "atiadlxx.dll";
        const int Limit = 256;
        public string Name
        {
            get { return "AMD driver (ADL)"; }
        }
        const CallingConvention Abi = CallingConvention.Cdecl;

        [UnmanagedFunctionPointer(Abi)]
        delegate IntPtr Allocate(int size);
        static readonly Allocate allocator = Marshal.AllocHGlobal;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        internal struct Adapter
        {
            public int Size,
                Index;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Udid;
            public int Bus,
                Device,
                Function,
                Vendor;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Name;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Display;
            public int Present,
                Exists;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Path;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string ExtendedPath;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Pnp;
            public int DisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Support
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = Limit)]
            public ushort[] Ids;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public int[] Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct StartInput
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = Limit)]
            public ushort[] Ids;
            public uint Interval;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 15)]
            public int[] Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct StartOutput
        {
            public IntPtr Data;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 14)]
            public int[] Reserved;
        }

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Main_Control_Create(Allocate callback, int connected, out IntPtr context);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Main_Control_Destroy(IntPtr context);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int count);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr data, int size);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Adapter_PMLog_Support_Get(IntPtr context, int index, out Support support);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Device_PMLog_Device_Create(IntPtr context, int index, out uint device);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Device_PMLog_Device_Destroy(IntPtr context, uint device);

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Adapter_PMLog_Start(
            IntPtr context,
            int index,
            ref StartInput input,
            out StartOutput output,
            uint device
        );

        [
            DllImport(Library, CallingConvention = Abi),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int ADL2_Adapter_PMLog_Stop(IntPtr context, int index, uint device);

        struct Channel
        {
            public ushort Id;
            public SensorMetric Metric;
            public string Label,
                Unit;
            public int Maximum;

            public Channel(ushort id, SensorMetric metric, string label, string unit, int maximum)
            {
                Id = id;
                Metric = metric;
                Label = label;
                Unit = unit;
                Maximum = maximum;
            }
        }

        static readonly Channel[] channels =
        {
            new Channel(1, SensorMetric.GpuClock, "Graphics clock", "MHz", 30000),
            new Channel(2, SensorMetric.GpuMemoryClock, "Memory clock", "MHz", 30000),
            new Channel(8, SensorMetric.GpuTemperature, "GPU edge temperature", "°C", 200),
            new Channel(27, SensorMetric.GpuHotspot, "GPU hotspot", "°C", 200),
            new Channel(73, SensorMetric.GpuPower, "GPU board power", "W", 5000),
            new Channel(23, SensorMetric.GpuPower, "GPU ASIC power", "W", 5000),
            new Channel(14, SensorMetric.GpuFanRpm, "GPU fan tachometer", "RPM", 50000),
            new Channel(32, SensorMetric.CpuTemperature, "CPU temperature (AMD telemetry)", "°C", 200),
        };
        IntPtr context,
            data;
        uint device;
        string model;
        int index,
            interval;
        GpuFields fields;
        bool cpuThermal,
            started,
            sawAdvance;
        long previousStamp,
            lastAdvance;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly int[] pairs = new int[Limit * 2];
        ushort[] enabled;

        internal static int? Select(IEnumerable<Adapter> rows, string requested)
        {
            if (String.IsNullOrWhiteSpace(requested))
                return null;
            int? result = null;
            string physical = null;
            foreach (var row in rows)
            {
                if (
                    (row.Present != 1 && row.Exists != 1)
                    || row.Bus < 0
                    || !String.Equals(requested, (row.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
                )
                    continue;
                if (
                    row.Vendor != 0x1002
                    && (row.Udid ?? "").IndexOf("VEN_1002&", StringComparison.OrdinalIgnoreCase) < 0
                )
                    continue;
                string id = row.Bus + "/" + row.Device + "/" + row.Function;
                if (physical != null && physical != id)
                    return null;
                physical = id;
                if (!result.HasValue)
                    result = row.Index;
            }
            return result;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr module, string symbol);

        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr module);

        static bool HasSessionApi()
        {
            IntPtr dll = LoadLibraryEx(Library, IntPtr.Zero, 0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
            if (dll == IntPtr.Zero)
                return false;
            try
            {
                foreach (
                    string name in new[]
                    {
                        "ADL2_Main_Control_Create",
                        "ADL2_Main_Control_Destroy",
                        "ADL2_Adapter_NumberOfAdapters_Get",
                        "ADL2_Adapter_AdapterInfo_Get",
                        "ADL2_Adapter_PMLog_Support_Get",
                        "ADL2_Device_PMLog_Device_Create",
                        "ADL2_Device_PMLog_Device_Destroy",
                        "ADL2_Adapter_PMLog_Start",
                        "ADL2_Adapter_PMLog_Stop",
                    }
                )
                    if (GetProcAddress(dll, name) == IntPtr.Zero)
                        return false;
                return true;
            }
            finally
            {
                FreeLibrary(dll);
            }
        }

        bool Open(GpuSensorRequest request)
        {
            if (
                !HasSessionApi()
                || ADL2_Main_Control_Create(allocator, 1, out context) != 0
                || context == IntPtr.Zero
            )
                return false;
            int count;
            if (ADL2_Adapter_NumberOfAdapters_Get(context, out count) != 0 || count <= 0 || count > 256)
                return false;
            int size = Marshal.SizeOf(typeof(Adapter)),
                bytes = checked(count * size);
            var buffer = Marshal.AllocHGlobal(bytes);
            int? selected;
            try
            {
                Marshal.Copy(new byte[bytes], 0, buffer, bytes);
                if (ADL2_Adapter_AdapterInfo_Get(context, buffer, bytes) != 0)
                    return false;
                var rows = new Adapter[count];
                for (int i = 0; i < count; i++)
                    rows[i] = (Adapter)Marshal.PtrToStructure(IntPtr.Add(buffer, i * size), typeof(Adapter));
                selected = Select(rows, request.Model);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            if (!selected.HasValue)
                return false;
            index = selected.Value;
            model = request.Model;
            fields = request.Missing;
            cpuThermal = request.CpuThermal;
            interval = request.IntervalMs;
            Support support;
            if (ADL2_Adapter_PMLog_Support_Get(context, index, out support) != 0 || support.Ids == null)
                return false;
            var allowed = new HashSet<ushort>(support.Ids.TakeWhile(id => id != 0));
            enabled = channels
                .Where(c =>
                    allowed.Contains(c.Id)
                    && (
                        c.Metric == SensorMetric.CpuTemperature
                            ? cpuThermal
                            : (fields & GpuSensorRequest.Field(c.Metric)) != 0
                    )
                )
                .Select(c => c.Id)
                .ToArray();
            if (
                enabled.Length == 0
                || ADL2_Device_PMLog_Device_Create(context, index, out device) != 0
                || device == 0
            )
                return false;
            var input = new StartInput
            {
                Ids = new ushort[Limit],
                Reserved = new int[15],
                Interval = (uint)interval,
            };
            Array.Copy(enabled, input.Ids, enabled.Length);
            StartOutput output;
            if (ADL2_Adapter_PMLog_Start(context, index, ref input, out output, device) != 0)
                return false;
            started = true;
            data = output.Data;
            lastAdvance = clock.ElapsedMilliseconds;
            return data != IntPtr.Zero;
        }

        internal static List<SensorReading> Decode(string name, IList<ushort> ids, int[] values)
        {
            var result = new List<SensorReading>();
            for (int k = 0; k + 1 < values.Length && values[k] != 0; k += 2)
            {
                int id = values[k],
                    v = values[k + 1];
                foreach (var c in channels)
                    if (c.Id == id && ids.Contains(c.Id) && v >= 0 && v <= c.Maximum)
                    {
                        result.Add(
                            new SensorReading
                            {
                                Provider = "AMD driver (ADL)",
                                Sensor = name,
                                Metric = c.Metric,
                                Label = c.Label,
                                Unit = c.Unit,
                                Value = v,
                            }
                        );
                        break;
                    }
            }
            return result;
        }

        public List<SensorReading> Read(GpuSensorRequest request)
        {
            if (
                context != IntPtr.Zero
                && (
                    !request.AcceptsModel(model)
                    || request.Missing != fields
                    || request.CpuThermal != cpuThermal
                    || request.IntervalMs != interval
                )
            )
                Dispose();
            if (context == IntPtr.Zero && !Open(request))
                throw new System.IO.IOException("AMD telemetry is unavailable.");
            long stamp = Marshal.ReadInt64(data, 8),
                now = clock.ElapsedMilliseconds;
            if (stamp != 0 && stamp != previousStamp)
            {
                sawAdvance = previousStamp != 0;
                previousStamp = stamp;
                lastAdvance = now;
            }
            if (now - lastAdvance > Math.Max(4500, 3 * interval))
                throw new System.IO.IOException("AMD telemetry is stale.");
            if (!sawAdvance || stamp == 0 || Marshal.ReadInt32(data, 4) <= 0)
                return new List<SensorReading>();
            Marshal.Copy(IntPtr.Add(data, 16), pairs, 0, pairs.Length);
            if (Marshal.ReadInt64(data, 8) != stamp)
                return new List<SensorReading>();
            return Decode(model, enabled, pairs);
        }

        public void Dispose()
        {
            if (context == IntPtr.Zero)
                return;
            try
            {
                if (started)
                    ADL2_Adapter_PMLog_Stop(context, index, device);
            }
            finally
            {
                try
                {
                    if (device != 0)
                        ADL2_Device_PMLog_Device_Destroy(context, device);
                }
                finally
                {
                    ADL2_Main_Control_Destroy(context);
                    context = IntPtr.Zero;
                    started = false;
                    device = 0;
                    data = IntPtr.Zero;
                    previousStamp = 0;
                    sawAdvance = false;
                }
            }
        }
    }
}
