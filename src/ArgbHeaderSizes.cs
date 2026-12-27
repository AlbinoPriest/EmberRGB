using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace EmberRGB
{
    // Preserve OpenRGB's *configured* counts by controller, firmware, zone index and name.
    // A zero in the desktop/service profile cannot establish that a strip is connected.
    internal sealed class ArgbHeaderSizes
    {
        readonly string path;
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        bool changed;

        internal ArgbHeaderSizes(string path)
        {
            this.path = path;
            if (!File.Exists(path))
                return;
            if (new FileInfo(path).Length > 65536)
                throw new InvalidDataException("Header settings exceed the size limit.");
            foreach (string line in File.ReadAllLines(path))
            {
                string[] fields = line.Split(' ');
                int count;
                if (
                    fields.Length != 2
                    || fields[0].Length != 64
                    || !fields[0].All(Uri.IsHexDigit)
                    || !Int32.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out count)
                    || count < 1
                    || count > 500
                )
                    throw new InvalidDataException("A saved header LED count could not be read.");
                counts[fields[0]] = count;
            }
        }

        static string Identity(RgbDevice device, int index)
        {
            string value = String.Join(
                "\n",
                device.Key,
                device.Version,
                index.ToString(CultureInfo.InvariantCulture),
                device.Zones[index].Name
            );
            using (var hash = SHA256.Create())
                return BitConverter
                    .ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value)))
                    .Replace("-", "");
        }

        internal int Saved(RgbDevice device, int index)
        {
            int count;
            return
                device.IsAddressableHeader(index)
                && counts.TryGetValue(Identity(device, index), out count)
                && count <= device.Zones[index].Maximum
                ? count
                : 0;
        }

        internal void Remember(RgbDevice device, int index)
        {
            if (!device.IsAddressableHeader(index))
                return;
            var zone = device.Zones[index];
            if (zone.Count <= 0 || zone.Count > zone.Maximum || Saved(device, index) == zone.Count)
                return;
            counts[Identity(device, index)] = zone.Count;
            changed = true;
        }

        internal void Save()
        {
            if (!changed)
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(
                    temp,
                    counts.Select(pair => pair.Key + " " + pair.Value.ToString(CultureInfo.InvariantCulture))
                );
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
                changed = false;
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
