using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;

namespace EmberRGB
{
    public sealed class SystemSpecItem
    {
        public string Category,
            Name;
        public readonly List<KeyValuePair<string, string>> Fields = new List<KeyValuePair<string, string>>();

        public void Add(string name, string value)
        {
            if (!String.IsNullOrWhiteSpace(value))
                Fields.Add(new KeyValuePair<string, string>(name, value.Trim()));
        }
    }

    public sealed class SystemSpecInventory
    {
        internal readonly List<GraphicsAdapterInfo> Adapters = new List<GraphicsAdapterInfo>();
        internal readonly List<MemoryModuleInfo> Modules = new List<MemoryModuleInfo>();
        internal readonly VolumeInventory Storage = new VolumeInventory();
        internal GraphicsAdapterInfo DashboardAdapter;
        internal string WmiGraphicsCaption;
        internal int ProcessorCount;
        internal string CpuModel,
            BoardModel,
            MemoryModel,
            ConfiguredRateCaption;
        internal double? ConfiguredRate;
        internal bool CanDoubleMemoryClock;
        public readonly List<SystemSpecItem> Items = new List<SystemSpecItem>();
        public readonly List<string> Unavailable = new List<string>();
        public DateTime ReadAt;

        static string Value(ManagementBaseObject row, string key)
        {
            try
            {
                var value = row[key];
                return value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
            }
            catch
            {
                return null;
            }
        }

        static string Relative(ManagementBaseObject row, string key)
        {
            string reference = Value(row, key);
            return String.IsNullOrEmpty(reference) ? null : new ManagementPath(reference).RelativePath;
        }

        static string Units(string value, string unit)
        {
            double number;
            return
                Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && number > 0
                ? number.ToString("0.##", CultureInfo.CurrentCulture) + " " + unit
                : null;
        }

        public static string Size(string value, bool allowZero = false)
        {
            double number;
            return
                Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && (number > 0 || (allowZero && number == 0))
                ? (number / (1024 * 1024 * 1024)).ToString("0.#", CultureInfo.CurrentCulture) + " GiB"
                : null;
        }

        void Query(string category, string query, Action<ManagementBaseObject> publish)
        {
            try
            {
                var options = new EnumerationOptions
                {
                    ReturnImmediately = true,
                    EnsureLocatable = true,
                    Timeout = TimeSpan.FromSeconds(8),
                };
                using (
                    var search = new ManagementObjectSearcher(
                        new ManagementScope(@"\\.\root\cimv2"),
                        new ObjectQuery(query),
                        options
                    )
                )
                using (var rows = search.Get())
                    foreach (ManagementBaseObject row in rows)
                        using (row)
                            publish(row);
            }
            catch
            {
                Unavailable.Add(category);
            }
        }

        public static SystemSpecInventory Read()
        {
            var result = new SystemSpecInventory { ReadAt = DateTime.Now };
            result.Query(
                "Processor",
                "SELECT Name,Manufacturer,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,SocketDesignation FROM Win32_Processor",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Processor",
                        Name = Value(row, "Name") ?? "Processor",
                    };
                    item.Add("Manufacturer", Value(row, "Manufacturer"));
                    item.Add(
                        "Cores / logical processors",
                        Value(row, "NumberOfCores") + " / " + Value(row, "NumberOfLogicalProcessors")
                    );
                    item.Add("Firmware-reported maximum clock", Units(Value(row, "MaxClockSpeed"), "MHz"));
                    item.Add("Socket designation", Value(row, "SocketDesignation"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Graphics",
                "SELECT Name,AdapterCompatibility,DriverVersion,VideoModeDescription FROM Win32_VideoController",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Graphics",
                        Name = Value(row, "Name") ?? "Graphics adapter",
                    };
                    item.Add("Manufacturer", Value(row, "AdapterCompatibility"));
                    item.Add("Driver version", Value(row, "DriverVersion"));
                    item.Add("Current display mode", Value(row, "VideoModeDescription"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Motherboard",
                "SELECT Manufacturer,Product,Version FROM Win32_BaseBoard",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Motherboard",
                        Name = Value(row, "Product") ?? "Motherboard",
                    };
                    item.Add("Manufacturer", Value(row, "Manufacturer"));
                    item.Add("Board version", Value(row, "Version"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Firmware",
                "SELECT Manufacturer,SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Firmware",
                        Name = Value(row, "SMBIOSBIOSVersion") ?? "BIOS / UEFI",
                    };
                    item.Add("Manufacturer", Value(row, "Manufacturer"));
                    string date = Value(row, "ReleaseDate");
                    if (!String.IsNullOrEmpty(date))
                        try
                        {
                            item.Add(
                                "Release date",
                                ManagementDateTimeConverter.ToDateTime(date).ToString("d")
                            );
                        }
                        catch { }
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Memory",
                "SELECT Manufacturer,PartNumber,Capacity,ConfiguredClockSpeed,Speed,DeviceLocator,SMBIOSMemoryType FROM Win32_PhysicalMemory",
                row =>
                {
                    string model = MemoryModuleInfo.Model(
                        Value(row, "Manufacturer"),
                        Value(row, "PartNumber")
                    );
                    var item = new SystemSpecItem
                    {
                        Category = "Memory",
                        Name = model.Length == 0 ? "Memory module" : model,
                    };
                    item.Add("Capacity", Size(Value(row, "Capacity")));
                    item.Add("Slot", Value(row, "DeviceLocator"));
                    string type = Value(row, "SMBIOSMemoryType");
                    result.Modules.Add(new MemoryModuleInfo(model, type, Value(row, "ConfiguredClockSpeed")));
                    item.Add(
                        "Type",
                        type == "34" ? "DDR5"
                            : type == "26" ? "DDR4"
                            : type == "24" ? "DDR3"
                            : null
                    );
                    item.Add(
                        "Configured data rate · firmware",
                        Units(Value(row, "ConfiguredClockSpeed"), "MT/s")
                    );
                    item.Add("Reported module data rate", Units(Value(row, "Speed"), "MT/s"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Physical storage",
                "SELECT DeviceID,Model,Size,InterfaceType,MediaType FROM Win32_DiskDrive",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Physical storage",
                        Name = Value(row, "Model") ?? "Disk",
                    };
                    result.Storage.AddDisk(((ManagementObject)row).Path.RelativePath, Value(row, "Model"));
                    item.Add("Capacity", Size(Value(row, "Size")));
                    item.Add("Reported interface", Value(row, "InterfaceType"));
                    item.Add("Media", Value(row, "MediaType"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Partition mapping",
                "SELECT Antecedent,Dependent FROM Win32_DiskDriveToDiskPartition",
                row => result.Storage.AddPartition(Relative(row, "Dependent"), Relative(row, "Antecedent"))
            );
            result.Query(
                "Volume mapping",
                "SELECT Antecedent,Dependent FROM Win32_LogicalDiskToPartition",
                row =>
                    result.Storage.AddVolumePartition(Relative(row, "Dependent"), Relative(row, "Antecedent"))
            );
            result.Query(
                "Volumes",
                "SELECT DeviceID,FileSystem,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Volumes",
                        Name = Value(row, "DeviceID") ?? "Volume",
                    };
                    if (
                        !result.Unavailable.Contains("Partition mapping")
                        && !result.Unavailable.Contains("Volume mapping")
                    )
                        result.Storage.Resolve(item.Name, ((ManagementObject)row).Path.RelativePath);
                    item.Add("Physical drive", result.Storage.Model(item.Name));
                    item.Add("Filesystem", Value(row, "FileSystem"));
                    item.Add("Capacity", Size(Value(row, "Size")));
                    item.Add("Free space at inventory refresh", Size(Value(row, "FreeSpace"), true));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Audio",
                "SELECT Name,Manufacturer FROM Win32_SoundDevice",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Audio",
                        Name = Value(row, "Name") ?? "Audio device",
                    };
                    item.Add("Manufacturer", Value(row, "Manufacturer"));
                    result.Items.Add(item);
                }
            );
            result.Query(
                "Windows",
                "SELECT Caption,Version,BuildNumber,OSArchitecture FROM Win32_OperatingSystem",
                row =>
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Windows",
                        Name = Value(row, "Caption") ?? "Windows",
                    };
                    item.Add("Version", Value(row, "Version"));
                    item.Add("Build", Value(row, "BuildNumber"));
                    item.Add("Architecture", Value(row, "OSArchitecture"));
                    result.Items.Add(item);
                }
            );
            try
            {
                foreach (
                    var adapter in NetworkInterface
                        .GetAllNetworkInterfaces()
                        .Where(a =>
                            a.NetworkInterfaceType != NetworkInterfaceType.Loopback
                            && a.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                        )
                )
                {
                    var item = new SystemSpecItem { Category = "Network", Name = adapter.Name };
                    item.Add("Adapter", adapter.Description);
                    item.Add("Type", adapter.NetworkInterfaceType.ToString());
                    item.Add("State", adapter.OperationalStatus.ToString());
                    if (adapter.Speed > 0)
                        item.Add(
                            "Reported link speed",
                            (adapter.Speed / 1000000.0).ToString("0.#") + " Mb/s"
                        );
                    result.Items.Add(item);
                }
            }
            catch
            {
                result.Unavailable.Add("Network");
            }
            try
            {
                result.Adapters.AddRange(AdapterInventory.Read());
                foreach (var adapter in result.Adapters)
                {
                    var item = new SystemSpecItem
                    {
                        Category = "Graphics memory · DXGI",
                        Name = adapter.Name,
                    };
                    item.Add(
                        "Dedicated video memory",
                        Size(adapter.DedicatedVideoBytes.ToString(CultureInfo.InvariantCulture), true)
                    );
                    item.Add(
                        "Shared system memory limit",
                        Size(adapter.SharedSystemBytes.ToString(CultureInfo.InvariantCulture), true)
                    );
                    result.Items.Add(item);
                }
            }
            catch
            {
                result.Unavailable.Add("Graphics adapter identity / memory");
            }
            result.DashboardAdapter = GraphicsAdapterInfo.Dashboard(result.Adapters);
            var wmiGraphics = result.Items.Where(i => i.Category == "Graphics").Select(i => i.Name).ToList();
            result.WmiGraphicsCaption =
                wmiGraphics.Count == 1 ? wmiGraphics[0]
                : wmiGraphics.Count > 1 ? wmiGraphics.Count + " graphics adapters"
                : null;
            result.ProcessorCount = result.Items.Count(i => i.Category == "Processor");
            result.CpuModel = String.Join(
                " + ",
                result.Items.Where(i => i.Category == "Processor").Select(i => i.Name).Distinct()
            );
            result.BoardModel = String.Join(
                ", ",
                result.Items.Where(i => i.Category == "Motherboard").Select(i => i.Name).Distinct()
            );
            result.MemoryModel = String.Join(
                " + ",
                result
                    .Modules.Select(m => m.Name)
                    .Where(name => !String.IsNullOrEmpty(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            );
            result.CanDoubleMemoryClock = result.Modules.Count > 0 && result.Modules.All(m => m.DoubleClock);
            result.ConfiguredRate = MemoryModuleInfo.CommonRate(result.Modules);
            result.ConfiguredRateCaption = result.ConfiguredRate.HasValue
                ? result.ConfiguredRate.Value.ToString("0") + " MT/s configured"
                : null;
            return result;
        }
    }
}
