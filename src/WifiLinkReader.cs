using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    internal sealed class WifiLinkInfo
    {
        internal string Band;
        internal int? SignalQuality;
    }

    // Sample only the active WLAN interfaces already used by the dashboard.
    internal sealed class WifiLinkReader
    {
        const int RealtimeConnectionQuality = 19; // wlan_intf_opcode_realtime_connection_quality
        const int HeaderSize = 24;
        const int LinkSize = 272; // 16-byte prefix plus WLAN_RATE_SET (4 + 126 x 2 bytes).
        const int MaxLinks = 32;

        sealed class Sample
        {
            internal WifiLinkInfo Info;
            internal double RetryAt;
        }

        readonly Dictionary<string, Sample> samples = new Dictionary<string, Sample>(StringComparer.OrdinalIgnoreCase);
        readonly Func<Guid, WifiLinkInfo> read;

        internal WifiLinkReader() : this(ReadConnection) { }

        internal WifiLinkReader(Func<Guid, WifiLinkInfo> read)
        {
            this.read = read;
        }

        internal WifiLinkInfo Read(string adapterId, double now)
        {
            Guid id;
            if (!Guid.TryParse(adapterId, out id) || id == Guid.Empty)
                return null;
            Sample cached;
            if (samples.TryGetValue(adapterId, out cached) && now < cached.RetryAt)
                return cached.Info;
            var info = read(id);
            samples[adapterId] = new Sample { Info = info, RetryAt = now + (info == null ? 30 : 8) };
            return info;
        }

        internal void RetainActive(ISet<string> adapterIds)
        {
            if (samples.Count == 0)
                return;
            foreach (var id in samples.Keys.Where(id => !adapterIds.Contains(id)).ToArray())
                samples.Remove(id);
        }

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion,
            out IntPtr client);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern uint WlanQueryInterface(IntPtr client, ref Guid interfaceId, int opcode, IntPtr reserved,
            out uint size, out IntPtr data, IntPtr valueType);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void WlanFreeMemory(IntPtr memory);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern uint WlanCloseHandle(IntPtr client, IntPtr reserved);

        static WifiLinkInfo ReadConnection(Guid adapter)
        {
            IntPtr client = IntPtr.Zero, data = IntPtr.Zero;
            try
            {
                uint version, size;
                if (WlanOpenHandle(2, IntPtr.Zero, out version, out client) != 0 || client == IntPtr.Zero)
                    return null;
                // This query omits SSID and BSSID and requires no location consent.
                if (WlanQueryInterface(client, ref adapter, RealtimeConnectionQuality, IntPtr.Zero,
                    out size, out data, IntPtr.Zero) != 0 || data == IntPtr.Zero
                    || size < HeaderSize || size > HeaderSize + MaxLinks * LinkSize)
                    return null;

                var buffer = new byte[size];
                Marshal.Copy(data, buffer, 0, buffer.Length);
                return Decode(buffer);
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            finally
            {
                if (data != IntPtr.Zero)
                    WlanFreeMemory(data);
                if (client != IntPtr.Zero)
                    WlanCloseHandle(client, IntPtr.Zero);
            }
        }

        internal static WifiLinkInfo Decode(byte[] data)
        {
            if (data == null || data.Length < HeaderSize)
                return null;

            uint links = BitConverter.ToUInt32(data, 20);
            if (links == 0 || links > MaxLinks || HeaderSize + links * LinkSize > data.Length)
                return null;
            uint quality = BitConverter.ToUInt32(data, 4);
            var bands = new SortedSet<double>();
            for (int i = 0; i < links; i++)
            {
                double band = FrequencyBand(BitConverter.ToUInt32(data, HeaderSize + LinkSize * i + 4));
                if (band != 0)
                    bands.Add(band);
            }
            return new WifiLinkInfo
            {
                Band = bands.Count == 0 ? null : String.Join(" + ", bands.Select(b => b == 2.4
                    ? "2.4" : b.ToString("0", System.Globalization.CultureInfo.InvariantCulture))) + " GHz",
                SignalQuality = quality <= 100 ? (int?)quality : null,
            };
        }

        static double FrequencyBand(uint frequency)
        {
            // The SDK field name ends in Mhz; its documented wire unit is kHz.
            double mhz = frequency >= 100000 ? frequency / 1000.0 : frequency;
            if (mhz >= 2400 && mhz <= 2500) return 2.4;
            if (mhz >= 4900 && mhz < 5925) return 5;
            if (mhz >= 5925 && mhz <= 7125) return 6;
            return 0;
        }
    }
}
