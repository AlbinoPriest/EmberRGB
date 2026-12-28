using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB
{
    public static class HwInfoFeed
    {
        public static List<SensorReading> Read(HwInfoDecoder decoder = null)
        {
            if (decoder == null)
                decoder = new HwInfoDecoder();
            using (
                var map = MemoryMappedFile.OpenExisting(
                    @"Global\HWiNFO_SENS_SM2",
                    MemoryMappedFileRights.Read
                )
            )
            using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                if (view.Capacity < 44 || view.ReadUInt32(0) != 0x53695748 || view.ReadUInt32(4) != 2)
                    throw new IOException("Unsupported HWiNFO shared-memory format.");
                uint so = view.ReadUInt32(20),
                    ss = view.ReadUInt32(24),
                    sn = view.ReadUInt32(28),
                    ro = view.ReadUInt32(32),
                    rs = view.ReadUInt32(36),
                    rn = view.ReadUInt32(40);
                Validate(view.Capacity, so, ss, sn, ro, rs, rn);
                int length = checked((int)Math.Max((long)so + (long)ss * sn, (long)ro + (long)rs * rn));
                long stamp = view.ReadInt64(12);
                byte[] data = decoder.Buffer(length);
                view.ReadArray(0, data, 0, length);
                if (view.ReadInt64(12) != stamp || BitConverter.ToInt64(data, 12) != stamp)
                    throw new IOException("HWiNFO is updating its feed; waiting for a consistent sample.");
                return decoder.Decode(
                    data,
                    length,
                    (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds
                );
            }
        }

        public static void Validate(long capacity, uint so, uint ss, uint sn, uint ro, uint rs, uint rn)
        {
            if (
                ss < 264
                || ss > 4096
                || rs < 316
                || rs > 4096
                || sn > 1024
                || rn > 16384
                || so < 44
                || ro < 44
                || (long)so + (long)ss * sn > capacity
                || (long)ro + (long)rs * rn > capacity
                || (long)so + (long)ss * sn > ro
            )
                throw new IOException("Invalid HWiNFO sensor table bounds.");
        }
    }

    // Cache only immutable table metadata. Values remain immutable per published
    // snapshot; every read still checks producer freshness, layout and identity.
    public sealed class HwInfoDecoder
    {
        readonly Func<SensorReading, bool> include;

        public HwInfoDecoder(Func<SensorReading, bool> include = null)
        {
            this.include = include;
        }

        byte[] buffer,
            metadata;
        SensorReading[] descriptors;
        double[] values;
        List<SensorReading> published;
        uint sensorOffset,
            sensorStride,
            sensorCount,
            readingOffset,
            readingStride,
            readingCount;

        public byte[] Buffer(int length)
        {
            if (buffer == null || buffer.Length != length)
                buffer = new byte[length];
            return buffer;
        }

        static string Text(byte[] data, int position, int count)
        {
            int end = Array.IndexOf(data, (byte)0, position, count);
            return Encoding.Default.GetString(data, position, end < 0 ? count : end - position);
        }

        static string UnitText(byte[] data, int position, int count)
        {
            int end = Array.IndexOf(data, (byte)0, position, count);
            int length = end < 0 ? count : end - position;
            try
            {
                return new UTF8Encoding(false, true).GetString(data, position, length);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(data, position, length);
            }
        }

        public List<SensorReading> Decode(byte[] data, int length, long now)
        {
            if (
                data == null
                || length < 44
                || length > data.Length
                || BitConverter.ToUInt32(data, 0) != 0x53695748
                || BitConverter.ToUInt32(data, 4) != 2
            )
                throw new IOException("Unsupported HWiNFO shared-memory format.");
            long stamp = BitConverter.ToInt64(data, 12);
            if (stamp > now + 10 || now - stamp > 15)
                throw new IOException("HWiNFO sensor feed is stale.");
            uint so = BitConverter.ToUInt32(data, 20),
                ss = BitConverter.ToUInt32(data, 24),
                sn = BitConverter.ToUInt32(data, 28),
                ro = BitConverter.ToUInt32(data, 32),
                rs = BitConverter.ToUInt32(data, 36),
                rn = BitConverter.ToUInt32(data, 40);
            HwInfoFeed.Validate(length, so, ss, sn, ro, rs, rn);
            bool same =
                metadata != null
                && so == sensorOffset
                && ss == sensorStride
                && sn == sensorCount
                && ro == readingOffset
                && rs == readingStride
                && rn == readingCount;
            int cursor = 0;
            if (same)
            {
                for (int i = 0; i < sn && same; i++)
                for (int j = 0; j < 264; j++)
                    if (data[(int)(so + i * ss) + j] != metadata[cursor++])
                    {
                        same = false;
                        break;
                    }
                for (int i = 0; i < rn && same; i++)
                for (int j = 0; j < 284; j++)
                    if (data[(int)(ro + i * rs) + j] != metadata[cursor++])
                    {
                        same = false;
                        break;
                    }
            }
            if (!same)
            {
                var names = new string[sn];
                var keys = new string[sn];
                for (int i = 0; i < sn; i++)
                {
                    int p = (int)(so + i * ss);
                    names[i] = Text(data, p + 8, 128);
                    keys[i] =
                        BitConverter.ToUInt32(data, p).ToString("X8")
                        + ":"
                        + BitConverter.ToUInt32(data, p + 4).ToString("X8");
                }
                var next = new SensorReading[rn];
                for (int i = 0; i < rn; i++)
                {
                    int p = (int)(ro + i * rs);
                    uint sensor = BitConverter.ToUInt32(data, p + 4);
                    if (sensor >= sn)
                        throw new IOException("Invalid sensor index.");
                    next[i] = new SensorReading
                    {
                        Key = keys[sensor] + ":" + BitConverter.ToUInt32(data, p + 8).ToString("X8"),
                        Provider = "HWiNFO",
                        Device = keys[sensor],
                        Sensor = names[sensor],
                        Label = Text(data, p + 12, 128),
                        Unit = UnitText(data, p + 268, 16),
                    };
                    HwInfoSource.IdentifyGpu(next[i]);
                    next[i].Metric = HwInfoSource.Classify(next[i]);
                    if (include != null && !include(next[i]))
                        next[i] = null;
                }
                var copy = new byte[sn * 264 + rn * 284];
                cursor = 0;
                for (int i = 0; i < sn; i++)
                {
                    System.Buffer.BlockCopy(data, (int)(so + i * ss), copy, cursor, 264);
                    cursor += 264;
                }
                for (int i = 0; i < rn; i++)
                {
                    System.Buffer.BlockCopy(data, (int)(ro + i * rs), copy, cursor, 284);
                    cursor += 284;
                }
                descriptors = next;
                metadata = copy;
                sensorOffset = so;
                sensorStride = ss;
                sensorCount = sn;
                readingOffset = ro;
                readingStride = rs;
                readingCount = rn;
                values = new double[rn];
                published = null;
            }
            bool changed = published == null;
            for (int i = 0; i < rn; i++)
                if (
                    descriptors[i] != null
                    && BitConverter.DoubleToInt64Bits(values[i])
                        != BitConverter.DoubleToInt64Bits(
                            BitConverter.ToDouble(data, (int)(ro + i * rs) + 284)
                        )
                )
                {
                    changed = true;
                    break;
                }
            if (!changed)
                return published;
            var result = new List<SensorReading>((int)rn);
            for (int i = 0; i < rn; i++)
            {
                if (descriptors[i] == null)
                    continue;
                double value = BitConverter.ToDouble(data, (int)(ro + i * rs) + 284);
                values[i] = value;
                if (Double.IsNaN(value) || Double.IsInfinity(value))
                    continue;
                var description = descriptors[i];
                result.Add(
                    new SensorReading
                    {
                        Key = description.Key,
                        Device = description.Device,
                        Provider = description.Provider,
                        Metric = description.Metric,
                        GpuModel = description.GpuModel,
                        GpuIndex = description.GpuIndex,
                        Sensor = description.Sensor,
                        Label = description.Label,
                        Unit = description.Unit,
                        Value = value,
                    }
                );
            }
            published = result;
            return result;
        }
    }

    public sealed class ProcessUsage
    {
        public string Name;
        public int Id;
        public double Cpu;
        public bool CpuKnown;
        public long Memory;
        public double? Gpu,
            Download,
            Upload;
        public Dictionary<string, double> GpuEngines;
    }

    public sealed class DiskUsage
    {
        public string Name;
        public long Total,
            Free;
    }

    public sealed class MonitorSnapshot
    {
        public double? Cpu,
            Gpu,
            CpuTemperature,
            GpuTemperature,
            CpuClock,
            GpuClock,
            CpuFan,
            GpuFan;
        public double? CpuEClock,
            GpuHotspot,
            GpuMemoryClock,
            CpuAverageClock,
            CpuEffectiveClock,
            CpuUtility,
            CpuPower,
            GpuPower,
            PsuPowerOut,
            PsuPowerIn,
            CoolantTemperature;
        public double? MemoryDataRate,
            GpuMemoryAllocated,
            GpuMemoryTotal;
        public string MemoryDataRateSource;
        public List<MonitorLink> Links = new List<MonitorLink>();
        public DateTime? ProcessSampleAt;
        internal double? SystemBattery, SystemUptime, MemoryCommitted, SystemProcessCount;
        internal DateTime? LibreGpuSampleAt;
        internal bool HardwareInventoryPending;
        public double? WindowsCpuClock;
        public string CpuTemperatureSource,
            CpuFanSource,
            GpuFanSource,
            GpuClockSource,
            GpuTemperatureSource,
            GpuHotspotSource;
        internal bool GpuFanIsChassis;
        public string CpuClockLabel = "Fastest core",
            PsuName,
            PsuOutputSource,
            PsuDiagnostic,
            CoolantSource;
        public bool PsuPowerInEstimated;
        public List<SensorReading> CpuCoreClocks = new List<SensorReading>();
        public ulong MemoryTotal,
            MemoryAvailable;
        public double? Download,
            Upload;
        public string CpuName = "Processor",
            GpuName = "Graphics",
            SensorStatus,
            ProcessStatus,
            GpuDiagnostic;
        public IDictionary<string, double> GpuAdapterLoads;
        public string GpuLoadSource;
        public List<AppUsage> Apps = new List<AppUsage>();
        internal List<AppUsage> GroupedApps
        {
            get { return Apps.Count > 0 || Processes.Count == 0 ? Apps : AppUsageGroups.Group(Processes); }
        }
        public List<SensorReading> Sensors = new List<SensorReading>();
        public List<ProcessUsage> Processes = new List<ProcessUsage>();
        public List<DiskUsage> Disks = new List<DiskUsage>();
    }

    public sealed class MonitoringSampler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            public uint Length,
                Load;
            public ulong TotalPhysical,
                AvailablePhysical,
                TotalPage,
                AvailablePage,
                TotalVirtual,
                AvailableVirtual,
                AvailableExtended;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Memory memory);

        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [StructLayout(LayoutKind.Sequential)]
        struct SystemPowerStatus
        {
            public byte Ac, BatteryFlag, BatteryPercent, Saver;
            public uint RemainingSeconds, FullSeconds;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PerformanceInformation
        {
            public uint Size;
            public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable,
                SystemCache, KernelTotal, KernelPaged, KernelNonPaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus(out SystemPowerStatus power);

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        [DllImport("psapi.dll")]
        static extern bool GetPerformanceInfo(ref PerformanceInformation info, uint size);

        internal static double? BatteryPercentage(byte flags, byte percent)
        {
            return (flags & 128) == 0 && percent <= 100 ? (double?)percent : null;
        }

        static void ReadSystemMetrics(MonitorSnapshot result)
        {
            SystemPowerStatus power;
            if (GetSystemPowerStatus(out power))
                result.SystemBattery = BatteryPercentage(power.BatteryFlag, power.BatteryPercent);
            result.SystemUptime = GetTickCount64() / 1000.0;
            var performance = new PerformanceInformation { Size = (uint)Marshal.SizeOf(typeof(PerformanceInformation)) };
            if (GetPerformanceInfo(ref performance, performance.Size))
            {
                result.MemoryCommitted = (double)performance.CommitTotal.ToUInt64() * performance.PageSize.ToUInt64();
                result.SystemProcessCount = performance.ProcessCount;
            }
        }

        long lastIdle,
            lastTotal;
        double lastTime,
            lastProcessTime = -3;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly SensorSources sensorSources;
        readonly CorsairPsuHid psuHid = new CorsairPsuHid();
        internal bool PsuDetails { set { sensorSources.PsuDetails = value; } }
        internal bool AllowSharedCorsairPsu
        {
            set
            {
                if (psuHid.AllowShared == value)
                    return;
                psuHid.AllowShared = value;
                sensorSources.ResetPsuBackoff();
            }
        }

        public MonitoringSampler()
        {
            sensorSources = new SensorSources(
                null,
                new NvidiaSensorSource(),
                new AmdSensorSource(),
                new WddmSensorSource(),
                new LibreCpuSource(),
                new CorsairPsuSource(psuHid)
            );
        }

        readonly WindowsProcessorClock osClock = new WindowsProcessorClock();
        readonly AsusNotebookFans notebookFans = new AsusNotebookFans();
        readonly WindowsCoolingSensors firmwareCooling = new WindowsCoolingSensors();
        double nextBoardRead;
        internal bool DirectBoardOnly;
        internal volatile bool AllowLegacyAsusSensors;
        DateTime? processSampleAt;
        readonly Dictionary<string, Tuple<long, long>> network = new Dictionary<string, Tuple<long, long>>();
        readonly WifiLinkReader wifiLinks = new WifiLinkReader();
        ProcessCounters counters;
        public ProcessNetworkClient Network;
        public string ProcessStatus;
        internal bool LibreSensorCatalog = true;
        List<ProcessUsage> processes = new List<ProcessUsage>();
        List<AppUsage> apps = new List<AppUsage>();
        List<DiskUsage> disks = new List<DiskUsage>();
        double lastDisk = -60;

        public MonitorSnapshot Read(
            string cpuFanKey = null,
            string gpuFanKey = null,
            string gpuModel = null,
            bool ambiguousGpu = false,
            SystemSpecInventory inventory = null,
            int intervalMs = 1000,
            bool requestWindowsClock = false
        )
        {
            double now = clock.Elapsed.TotalSeconds;
            var result = ReadSensors(cpuFanKey, gpuFanKey, inventory, gpuModel, ambiguousGpu, intervalMs);
            long idle,
                kernel,
                user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (lastTotal > 0 && total > lastTotal)
                    result.Cpu = Clamp(100.0 * (total - lastTotal - (idle - lastIdle)) / (total - lastTotal));
                lastIdle = idle;
                lastTotal = total;
            }
            var memory = new Memory { Length = (uint)Marshal.SizeOf(typeof(Memory)) };
            if (GlobalMemoryStatusEx(ref memory))
            {
                result.MemoryTotal = memory.TotalPhysical;
                result.MemoryAvailable = memory.AvailablePhysical;
            }
            ReadSystemMetrics(result);
            if (requestWindowsClock || !result.CpuClock.HasValue)
                result.WindowsCpuClock = osClock.Read();
            double received = 0,
                sent = 0;
            bool hasNetwork = false;
            var active = new HashSet<string>();
            try
            {
                foreach (
                    var adapter in NetworkInterface
                        .GetAllNetworkInterfaces()
                        .Where(a =>
                            a.OperationalStatus == OperationalStatus.Up
                            && (
                                a.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                                || a.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                            )
                            && a.Description.IndexOf("virtual", StringComparison.OrdinalIgnoreCase) < 0
                        )
                )
                {
                    try
                    {
                        var stats = adapter.GetIPStatistics();
                        bool wireless = adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                        var wifi = wireless ? wifiLinks.Read(adapter.Id, now) : null;
                        result.Links.Add(new MonitorLink
                        {
                            Name = adapter.Name,
                            Type = wireless ? "Wi-Fi" : "Ethernet",
                            BitsPerSecond = adapter.Speed,
                            WifiBand = wifi == null ? null : wifi.Band,
                            WifiSignalQuality = wifi == null ? null : wifi.SignalQuality,
                        });
                        Tuple<long, long> old;
                        active.Add(adapter.Id);
                        if (
                            lastTime > 0
                            && now > lastTime
                            && network.TryGetValue(adapter.Id, out old)
                            && stats.BytesReceived >= old.Item1
                            && stats.BytesSent >= old.Item2
                        )
                        {
                            received += (stats.BytesReceived - old.Item1) / (now - lastTime);
                            sent += (stats.BytesSent - old.Item2) / (now - lastTime);
                            hasNetwork = true;
                        }
                        network[adapter.Id] = Tuple.Create(stats.BytesReceived, stats.BytesSent);
                    }
                    catch { }
                }
            }
            catch { }
            foreach (var key in network.Keys.Where(k => !active.Contains(k)).ToArray())
                network.Remove(key);
            wifiLinks.RetainActive(active);
            lastTime = now;
            if (hasNetwork)
            {
                result.Download = received;
                result.Upload = sent;
            }
            if (now - lastProcessTime >= 3)
            {
                processes = ReadProcesses(now);
                apps = AppUsageGroups.Group(processes);
                lastProcessTime = now;
                processSampleAt = DateTime.UtcNow;
            }
            result.ProcessSampleAt = processSampleAt;
            result.Processes = processes;
            result.Apps = apps;
            result.ProcessStatus = ProcessStatus;
            result.GpuAdapterLoads = counters == null ? null : counters.AdapterLoads;
            if (now - lastDisk >= 30)
            {
                var found = new List<DiskUsage>();
                try
                {
                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                                found.Add(
                                    new DiskUsage
                                    {
                                        Name = drive.Name,
                                        Total = drive.TotalSize,
                                        Free = drive.TotalFreeSpace,
                                    }
                                );
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                disks = found;
                lastDisk = now;
            }
            result.Disks = disks;
            return result;
        }

        public MonitorSnapshot ReadSensors(
            string cpuFanKey = null,
            string gpuFanKey = null,
            SystemSpecInventory inventory = null,
            string gpuModel = null,
            bool ambiguousGpu = false,
            int intervalMs = 1000
        )
        {
            var result = new MonitorSnapshot();
            var adapter = inventory == null ? null : inventory.DashboardAdapter;
            bool amdCpu =
                inventory != null
                && inventory.ProcessorCount == 1
                && !String.IsNullOrEmpty(inventory.CpuModel)
                && inventory.CpuModel.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
            sensorSources.Read(
                result,
                clock.Elapsed.TotalSeconds,
                true,
                gpuModel,
                ambiguousGpu,
                adapter == null ? null : adapter.Luid,
                adapter == null ? 0 : adapter.VendorId,
                amdCpu,
                intervalMs,
                inventory == null ? null : inventory.CpuModel,
                inventory == null ? 0 : inventory.ProcessorCount,
                LibreSensorCatalog
            );
            string board = inventory == null ? null : inventory.BoardModel;
            double now = clock.Elapsed.TotalSeconds;
            if (!String.IsNullOrWhiteSpace(board) && now >= nextBoardRead)
            {
                var boardReadings = CpuSensorBroker.TryReadBoard(
                    board,
                    AllowLegacyAsusSensors && !DirectBoardOnly
                );
                if (boardReadings.Count > 0)
                {
                    result.Sensors.AddRange(boardReadings);
                    result.SensorStatus +=
                        " · " + String.Join(" · ", boardReadings.Select(row => row.Provider).Distinct());
                }
                else
                    nextBoardRead = now + 5;
            }
            var standardCooling = firmwareCooling.Read(now);
            if (standardCooling.Count > 0)
            {
                result.Sensors.AddRange(standardCooling);
                result.SensorStatus += " · " + WindowsCoolingSensors.Source;
            }
            if (result.Sensors.Count != 0)
                FillSensors(result, cpuFanKey, gpuFanKey);
            notebookFans.Apply(
                result,
                inventory == null ? null : inventory.BoardModel,
                !result.CpuFan.HasValue && String.IsNullOrEmpty(cpuFanKey),
                !result.GpuFan.HasValue && String.IsNullOrEmpty(gpuFanKey),
                !result.CpuTemperature.HasValue
            );
            return result;
        }

        List<ProcessUsage> ReadProcesses(double now)
        {
            try
            {
                if (counters == null)
                    counters = new ProcessCounters();
                var result = counters.Read();
                var rates = Network == null ? null : Network.Read(result.Select(process => process.Id));
                if (rates != null)
                    foreach (var process in result)
                    {
                        NetworkRate rate;
                        if (rates.TryGetValue(process.Id, out rate))
                        {
                            process.Download = rate.Download;
                            process.Upload = rate.Upload;
                        }
                        else if (!Network.AccountScoped)
                        {
                            process.Download = 0;
                            process.Upload = 0;
                        }
                    }
                ProcessStatus =
                    Network == null || !Network.Connected
                        ? "Enable app network details for traffic by app"
                        : Network.Status;
                return result;
            }
            catch (Exception e)
            {
                if (counters != null)
                {
                    counters.Dispose();
                    counters = null;
                }
                ProcessStatus = e.Message;
                return new List<ProcessUsage>();
            }
        }

        public void Dispose()
        {
            notebookFans.Dispose();
            sensorSources.Dispose();
            if (counters != null)
            {
                counters.Dispose();
                counters = null;
            }
        }

        internal static bool UsedSensor(SensorReading reading)
        {
            if (reading.Metric != SensorMetric.Unknown)
                return true;
            if (reading.Provider != null)
                return false;
            HwInfoSource.IdentifyGpu(reading);
            return HwInfoSource.Classify(reading) != SensorMetric.Unknown;
        }

        public static double Clamp(double value)
        {
            return Math.Max(0, Math.Min(100, value));
        }

        static string Model(SensorReading row, string prefix)
        {
            if (row == null || row.Sensor == null)
                return null;
            return row.Sensor.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? row.Sensor.Substring(prefix.Length).Split(':')[0].Trim()
                : row.Sensor;
        }

        static string Source(SensorReading row)
        {
            return row == null ? null : (row.Provider ?? "HWiNFO") + " · " + row.Label;
        }

        static double? Value(SensorReading row)
        {
            return row == null ? (double?)null : row.Value;
        }

        static bool Fan(SensorReading row)
        {
            return row.Metric == SensorMetric.Fan
                || row.Metric == SensorMetric.CpuHeaderFan
                || row.Metric == SensorMetric.GpuFanRpm
                || row.Metric == SensorMetric.ChassisCpuFan
                || row.Metric == SensorMetric.ChassisGpuFan;
        }

        public static void FillSensors(MonitorSnapshot s, string cpuFanKey, string gpuFanKey)
        {
            // Legacy callers also construct raw HWiNFO rows. Real shared-memory
            // descriptors are classified once when the producer's table changes.
            foreach (var row in s.Sensors)
            {
                if (row.Metric == SensorMetric.Unknown && row.Provider == null)
                {
                    HwInfoSource.IdentifyGpu(row);
                    row.Metric = HwInfoSource.Classify(row);
                }
            }
            var readings = s.Sensors.Where(r => r.HasValidValue).ToLookup(r => r.Metric);
            Func<SensorMetric, SensorReading> first = metric => readings[metric].FirstOrDefault();
            Func<SensorMetric, double?> value = metric => Value(first(metric));
            var cpu = s.Sensors.FirstOrDefault(r =>
                r.Sensor != null && r.Sensor.StartsWith("CPU [#0]: ", StringComparison.OrdinalIgnoreCase)
            );
            var gpu = s.Sensors.FirstOrDefault(r => r.IsGpuMetric && r.HasValidValue);
            s.CpuName = Model(cpu, "CPU [#0]: ") ?? "Processor";
            s.GpuName = gpu == null ? "Graphics" : gpu.GpuModel ?? gpu.Sensor ?? "Graphics";
            s.CpuTemperature = value(SensorMetric.CpuTemperature);
            s.CpuTemperatureSource = Source(first(SensorMetric.CpuTemperature));
            s.GpuTemperature = value(SensorMetric.GpuTemperature);
            s.GpuTemperatureSource = Source(first(SensorMetric.GpuTemperature));
            s.Gpu = value(SensorMetric.GpuLoad);
            var load = first(SensorMetric.GpuLoad);
            s.GpuLoadSource = load == null ? null : (load.Provider ?? "HWiNFO") + " · GPU core load";

            var performance = readings[SensorMetric.PerformanceCoreClock];
            var efficiency = readings[SensorMetric.EfficiencyCoreClock];
            s.CpuCoreClocks = performance
                .Concat(efficiency)
                .Concat(readings[SensorMetric.CoreClock])
                .ToList();
            s.CpuEClock = efficiency.Select(r => (double?)r.Value).Max();
            s.CpuClockLabel = performance.Any() && efficiency.Any() ? "Fastest P-core" : "Fastest core";
            s.CpuClock =
                performance.Select(r => (double?)r.Value).Max()
                ?? s.CpuCoreClocks.Select(r => (double?)r.Value).Max();
            s.CpuAverageClock = s.CpuCoreClocks.Select(r => (double?)r.Value).Average();
            s.CpuEffectiveClock = value(SensorMetric.EffectiveClock);
            s.CpuUtility = value(SensorMetric.CpuUtility);
            s.CpuPower = value(SensorMetric.CpuPower);
            s.GpuPower = value(SensorMetric.GpuPower);
            s.GpuClock = value(SensorMetric.GpuClock);
            s.GpuClockSource = Source(first(SensorMetric.GpuClock));
            s.GpuHotspot = value(SensorMetric.GpuHotspot);
            s.GpuHotspotSource = Source(first(SensorMetric.GpuHotspot));
            s.GpuMemoryClock = value(SensorMetric.GpuMemoryClock);
            var psuOut = first(SensorMetric.PsuOutput);
            Func<SensorReading, bool> samePsu = r =>
                psuOut == null
                || String.Equals(
                    r.Device ?? r.Sensor,
                    psuOut.Device ?? psuOut.Sensor,
                    StringComparison.Ordinal
                );
            var psuIn =
                readings[SensorMetric.PsuInput].FirstOrDefault(samePsu)
                ?? readings[SensorMetric.EstimatedPsuInput].FirstOrDefault(samePsu);
            s.PsuPowerOut = Value(psuOut);
            s.PsuPowerIn = Value(psuIn);
            s.PsuOutputSource = Source(psuOut);
            s.PsuPowerInEstimated = psuIn != null && psuIn.Metric == SensorMetric.EstimatedPsuInput;
            s.PsuName =
                psuOut != null ? psuOut.Sensor
                : psuIn == null ? null
                : psuIn.Sensor;

            var coolant = first(SensorMetric.WaterIn);
            s.CoolantTemperature = Value(coolant);
            s.CoolantSource = coolant == null ? null : Source(coolant) + " · " + coolant.Sensor;
            var allocated = value(SensorMetric.GpuMemoryAllocated);
            var available = value(SensorMetric.GpuMemoryAvailable);
            s.GpuMemoryAllocated = allocated * 1048576;
            s.GpuMemoryTotal = (allocated + available) * 1048576;
            var fans = s.Sensors.Where(r => Fan(r) && r.HasValidValue);
            var cpuFan = String.IsNullOrEmpty(cpuFanKey)
                ? (first(SensorMetric.CpuHeaderFan) ?? first(SensorMetric.ChassisCpuFan))
                : fans.FirstOrDefault(r => LibreBoardTelemetry.MatchesSavedKey(r, cpuFanKey));
            var gpuFan = String.IsNullOrEmpty(gpuFanKey)
                ? (first(SensorMetric.GpuFanRpm) ?? first(SensorMetric.ChassisGpuFan))
                : fans.FirstOrDefault(r => r.Key == gpuFanKey);
            s.CpuFan = Value(cpuFan);
            s.CpuFanSource = Source(cpuFan);
            s.GpuFan = Value(gpuFan);
            s.GpuFanSource = Source(gpuFan);
            s.GpuFanIsChassis = gpuFan != null && gpuFan.Metric == SensorMetric.ChassisGpuFan;
        }
    }
}
