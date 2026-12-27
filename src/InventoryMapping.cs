using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EmberRGB
{
    internal sealed class MemoryModuleInfo
    {
        public readonly string Name;
        public readonly bool Ddr,
            DoubleClock;
        public readonly double? ConfiguredRate;
        static readonly HashSet<string> EmptyLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "None",
            "Unknown",
            "Unspecified",
            "Not Specified",
            "Not Provided",
            "Not Available",
            "N/A",
            "Default string",
            "To Be Filled By O.E.M.",
            "To Be Filled By OEM",
        };

        static string Label(string text)
        {
            if (text == null)
                return null;
            text = text.Trim().TrimEnd('\0').TrimEnd();
            return text.Length == 0 || EmptyLabels.Contains(text) ? null : text;
        }

        public static string Model(string manufacturer, string part)
        {
            return String.Join(
                " ",
                new[] { Label(manufacturer), Label(part) }
                    .Where(value => value != null)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            );
        }

        public MemoryModuleInfo(string name, string smbiosType, string configured)
        {
            Name = name;
            DoubleClock = new[] { "20", "21", "22", "24", "26", "34" }.Contains(smbiosType);
            Ddr = DoubleClock || new[] { "27", "28", "29", "30", "35" }.Contains(smbiosType);
            double rate;
            if (
                Double.TryParse(configured, NumberStyles.Integer, CultureInfo.InvariantCulture, out rate)
                && rate > 0
            )
                ConfiguredRate = rate;
        }

        public static double? CommonRate(IList<MemoryModuleInfo> modules)
        {
            if (modules.Count == 0 || !modules.All(m => m.Ddr && m.ConfiguredRate.HasValue))
                return null;
            return modules.All(m => m.ConfiguredRate == modules[0].ConfiguredRate)
                ? modules[0].ConfiguredRate
                : null;
        }
    }

    // Only publish a model when both WMI association hops resolve completely
    // and every extent refers to the same physical disk (even for identical models).
    internal sealed class VolumeInventory
    {
        static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        readonly Dictionary<string, string> disks = new Dictionary<string, string>(IgnoreCase);
        readonly Dictionary<string, HashSet<string>> partitions = new Dictionary<string, HashSet<string>>(
            IgnoreCase
        );
        readonly Dictionary<string, HashSet<string>> volumes = new Dictionary<string, HashSet<string>>(
            IgnoreCase
        );
        readonly Dictionary<string, string> models = new Dictionary<string, string>(IgnoreCase);

        public void AddDisk(string id, string model)
        {
            if (!String.IsNullOrEmpty(id) && !String.IsNullOrWhiteSpace(model))
                disks[id] = model.Trim();
        }

        static void Link(Dictionary<string, HashSet<string>> table, string key, string value)
        {
            if (String.IsNullOrEmpty(key))
                return;
            HashSet<string> links;
            if (!table.TryGetValue(key, out links))
                table.Add(key, links = new HashSet<string>(IgnoreCase));
            links.Add(value ?? "");
        }

        public void AddPartition(string partition, string disk)
        {
            Link(partitions, partition, disk);
        }

        public void AddVolumePartition(string volume, string partition)
        {
            Link(volumes, volume, partition);
        }

        public void Resolve(string letter, string volume)
        {
            HashSet<string> extents;
            if (
                String.IsNullOrEmpty(letter)
                || String.IsNullOrEmpty(volume)
                || !volumes.TryGetValue(volume, out extents)
            )
                return;
            string selected = null;
            foreach (string extent in extents)
            {
                HashSet<string> physical;
                if (!partitions.TryGetValue(extent, out physical) || physical.Count != 1)
                    return;
                string disk = physical.First();
                if (selected != null && !IgnoreCase.Equals(selected, disk))
                    return;
                selected = disk;
            }
            string model;
            if (selected != null && disks.TryGetValue(selected, out model))
                models[letter.TrimEnd('\\')] = model;
        }

        public string Model(string volume)
        {
            string model;
            return !String.IsNullOrEmpty(volume) && models.TryGetValue(volume.TrimEnd('\\'), out model)
                ? model
                : null;
        }
    }
}
