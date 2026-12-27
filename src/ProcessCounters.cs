using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    // PDH reads system-owned counters, including processes that cannot be opened
    // directly. No hooks, input capture, driver or tracing session is involved.
    public sealed class ProcessCounters : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(
            IntPtr counter,
            uint format,
            ref uint size,
            out uint count,
            IntPtr values
        );

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        IntPtr query,
            ids,
            cpu,
            memory,
            gpu,
            buffer;
        int capacity;
        bool warm;
        readonly Dictionary<string, int> previous = new Dictionary<string, int>();
        public IDictionary<string, double> AdapterLoads { get; private set; }

        public ProcessCounters()
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0)
                throw new InvalidOperationException("Windows process counters are unavailable.");
            try
            {
                ids = Add(@"\Process(*)\ID Process");
                cpu = Add(@"\Process(*)\% Processor Time");
                memory = Add(@"\Process(*)\Working Set - Private");
                try
                {
                    gpu = Add(@"\GPU Engine(*)\Utilization Percentage");
                }
                catch
                {
                    gpu = IntPtr.Zero;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        IntPtr Add(string path)
        {
            IntPtr counter;
            if (PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) != 0)
                throw new InvalidOperationException("Windows counter is unavailable: " + path);
            return counter;
        }

        Dictionary<string, double> Values(IntPtr counter)
        {
            var result = new Dictionary<string, double>();
            if (counter == IntPtr.Zero)
                return result;
            uint size = 0,
                count;
            uint status = PdhGetFormattedCounterArray(
                counter,
                0x200 | 0x8000,
                ref size,
                out count,
                IntPtr.Zero
            );
            if (status != 0x800007D2 && status != 0)
                return result;
            if (size == 0 || size > 16 * 1024 * 1024)
                return result;
            if (size > capacity)
            {
                if (buffer != IntPtr.Zero)
                    Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal((int)size);
                capacity = (int)size;
            }
            size = (uint)capacity;
            if (
                PdhGetFormattedCounterArray(counter, 0x200 | 0x8000, ref size, out count, buffer) != 0
                || count > size / 24
            )
                return result;
            var occurrences = new Dictionary<string, int>();
            for (int i = 0; i < count; i++)
            {
                IntPtr row = IntPtr.Add(buffer, i * 24);
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(row));
                if (name == null)
                    continue;
                int occurrence;
                occurrences.TryGetValue(name, out occurrence);
                occurrences[name] = occurrence + 1;
                if (occurrence > 0)
                    name += "#" + occurrence;
                uint valid = unchecked((uint)Marshal.ReadInt32(row, 8));
                if (valid > 1)
                    continue;
                double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(row, 16));
                if (Double.IsNaN(value) || Double.IsInfinity(value))
                    continue;
                result[name] = value;
            }
            return result;
        }

        public List<ProcessUsage> Read()
        {
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0)
                throw new InvalidOperationException("Windows could not sample process counters.");
            var idValues = Values(ids);
            var cpuValues = Values(cpu);
            var memoryValues = Values(memory);
            var gpuValues = Values(gpu);
            var gpuByPid = new Dictionary<int, double>();
            var enginesByPid = new Dictionary<int, Dictionary<string, double>>();
            bool gpuKnown = warm && gpu != IntPtr.Zero && gpuValues.Count > 0;
            var totals = gpuKnown ? new AdapterLoad() : null;
            foreach (var item in gpuValues)
            {
                if (!item.Key.StartsWith("pid_"))
                    continue;
                int split = item.Key.IndexOf('_', 4),
                    id;
                if (split < 0 || !Int32.TryParse(item.Key.Substring(4, split - 4), out id))
                    continue;
                double old;
                gpuByPid.TryGetValue(id, out old);
                gpuByPid[id] = Math.Max(old, MonitoringSampler.Clamp(item.Value));
                Dictionary<string, double> engines;
                if (!enginesByPid.TryGetValue(id, out engines))
                {
                    engines = new Dictionary<string, double>();
                    enginesByPid[id] = engines;
                }
                string engine = item.Key.Substring(split + 1);
                engines[engine] = MonitoringSampler.Clamp(item.Value);
                if (totals != null)
                    totals.Add(engine, item.Value);
            }
            AdapterLoads = totals == null ? null : totals.ByAdapter();
            var result = new List<ProcessUsage>();
            var current = new Dictionary<string, int>();
            foreach (var item in idValues)
            {
                int id = (int)item.Value;
                if (id <= 0 || item.Key == "_Total")
                    continue;
                double bytes;
                if (!memoryValues.TryGetValue(item.Key, out bytes))
                    continue;
                int previousId;
                double utilization;
                bool known =
                    warm
                    && previous.TryGetValue(item.Key, out previousId)
                    && previousId == id
                    && cpuValues.TryGetValue(item.Key, out utilization);
                string name = item.Key;
                int suffix = name.LastIndexOf('#'),
                    number;
                if (suffix >= 0 && Int32.TryParse(name.Substring(suffix + 1), out number))
                    name = name.Substring(0, suffix);
                double gpuUsage;
                bool hasGpu = gpuByPid.TryGetValue(id, out gpuUsage);
                Dictionary<string, double> processEngines;
                enginesByPid.TryGetValue(id, out processEngines);
                result.Add(
                    new ProcessUsage
                    {
                        Name = name,
                        Id = id,
                        Cpu = known
                            ? MonitoringSampler.Clamp(cpuValues[item.Key] / Environment.ProcessorCount)
                            : 0,
                        CpuKnown = known,
                        Memory = (long)Math.Max(0, bytes),
                        Gpu = gpuKnown && hasGpu ? (double?)gpuUsage : null,
                        GpuEngines = processEngines,
                    }
                );
                current[item.Key] = id;
            }
            previous.Clear();
            foreach (var item in current)
                previous[item.Key] = item.Value;
            warm = true;
            return result;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero)
            {
                PdhCloseQuery(query);
                query = IntPtr.Zero;
            }
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                capacity = 0;
            }
        }
    }

    public sealed class AppUsage
    {
        public string Name;
        public double? Cpu,
            Gpu,
            Download,
            Upload;
        public long Memory;
        public int[] ProcessIds;
    }

    public static class AppUsageGroups
    {
        public static bool IsApp(string name)
        {
            return name != "System"
                && name != "Memory Compression"
                && name != "Registry"
                && name != "Secure System"
                && name != "Idle";
        }

        public static string Name(string process)
        {
            switch (process.ToLowerInvariant())
            {
                case "emberrgb.network":
                    return "EmberRGB";
                case "cam_helper":
                case "nzxt cam":
                    return "NZXT CAM";
                case "chrome":
                    return "Chrome";
                case "msedge":
                    return "Edge";
                case "firefox":
                    return "Firefox";
                case "steamwebhelper":
                case "steam":
                    return "Steam";
                case "hwinfo64":
                    return "HWiNFO";
                case "hwinfo":
                case "hwinfo-plugin":
                    return "HWiNFO widget";
                case "msmpeng":
                    return "Antimalware Service";
                case "dwm":
                    return "Desktop Window Manager";
                case "wmiprvse":
                    return "WMI Provider Host";
                case "taskmgr":
                    return "Task Manager";
                case "svchost":
                    return "Service Host";
                case "asusfancontrolservice":
                    return "ASUS Fan Control";
                default:
                    return process;
            }
        }

        static double? GroupGpu(IEnumerable<ProcessUsage> processes)
        {
            if (!processes.Any(p => p.Gpu.HasValue))
                return null;
            var engines = new Dictionary<string, double>();
            foreach (var process in processes)
                if (process.GpuEngines != null)
                    foreach (var engine in process.GpuEngines)
                    {
                        double value;
                        engines.TryGetValue(engine.Key, out value);
                        engines[engine.Key] = value + engine.Value;
                    }
            return engines.Count > 0
                ? (double?)Math.Min(100, engines.Values.Max())
                : Math.Min(100, processes.Sum(p => p.Gpu ?? 0));
        }

        public static AppUsage LeadingOnAdapter(IEnumerable<ProcessUsage> source, string luid)
        {
            string prefix = "luid_" + luid + "_";
            AppUsage leading = null;
            foreach (
                var group in source
                    .Where(p => p.Gpu.HasValue && p.GpuEngines != null && IsApp(p.Name))
                    .GroupBy(p => Name(p.Name), StringComparer.OrdinalIgnoreCase)
            )
            {
                AdapterLoad totals = null;
                foreach (var process in group)
                foreach (var engine in process.GpuEngines)
                {
                    if (!engine.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (totals == null)
                        totals = new AdapterLoad();
                    totals.Add(engine.Key, engine.Value);
                }
                if (totals == null)
                    continue;
                double value;
                if (
                    totals.ByAdapter().TryGetValue(luid, out value)
                    && (leading == null || value > leading.Gpu.Value)
                )
                    leading = new AppUsage
                    {
                        Name = group.Key,
                        ProcessIds = group.Select(p => p.Id).ToArray(),
                        Gpu = value,
                    };
            }
            return leading;
        }

        public static List<AppUsage> Group(IEnumerable<ProcessUsage> source)
        {
            return source
                .GroupBy(p => Name(p.Name), StringComparer.OrdinalIgnoreCase)
                .Select(g => new AppUsage
                {
                    Name = g.Key,
                    ProcessIds = g.Select(p => p.Id).Distinct().ToArray(),
                    Cpu = g.Any(p => p.CpuKnown) ? g.Where(p => p.CpuKnown).Sum(p => p.Cpu) : (double?)null,
                    Gpu = GroupGpu(g),
                    Memory = g.Sum(p => p.Memory),
                    Download = g.Any(p => p.Download.HasValue) ? g.Sum(p => p.Download ?? 0) : (double?)null,
                    Upload = g.Any(p => p.Upload.HasValue) ? g.Sum(p => p.Upload ?? 0) : (double?)null,
                })
                .ToList();
        }
    }
}
