using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    internal sealed class GraphicsAdapterInfo
    {
        public string Name,
            Luid;
        public uint VendorId;
        public ulong DedicatedVideoBytes,
            SharedSystemBytes;

        // Prefer the adapter with the most dedicated video memory. DXGI enumeration
        // order breaks ties. This choice stays stable as application load changes.
        internal static GraphicsAdapterInfo Dashboard(IList<GraphicsAdapterInfo> adapters)
        {
            return adapters.OrderByDescending(a => a.DedicatedVideoBytes).FirstOrDefault();
        }

        internal static bool MatchesSensor(
            IList<GraphicsAdapterInfo> adapters,
            GraphicsAdapterInfo selected,
            string name
        )
        {
            return selected != null
                && String.Equals(selected.Name, name, StringComparison.OrdinalIgnoreCase)
                && adapters.Count(a => String.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) == 1;
        }
    }

    internal static class AdapterInventory
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Description
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Name;
            public uint VendorId,
                DeviceId,
                SubsystemId,
                Revision;
            public UIntPtr DedicatedVideo,
                DedicatedSystem,
                SharedSystem;
            public uint LuidLow,
                LuidHigh,
                Flags;
        }

        [DllImport("dxgi.dll", ExactSpelling = true)]
        static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnumAdapters1(IntPtr factory, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetDesc1(IntPtr adapter, out Description description);

        static Delegate Method(IntPtr instance, int index, Type type)
        {
            return Marshal.GetDelegateForFunctionPointer(
                Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), index * IntPtr.Size),
                type
            );
        }

        public static List<GraphicsAdapterInfo> Read()
        {
            var results = new List<GraphicsAdapterInfo>();
            Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
            IntPtr factory;
            Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref iid, out factory));
            try
            {
                // IDXGIFactory1::EnumAdapters1 follows the twelve inherited slots.
                var enumerate = (EnumAdapters1)Method(factory, 12, typeof(EnumAdapters1));
                for (uint index = 0; ; index++)
                {
                    IntPtr adapter;
                    int status = enumerate(factory, index, out adapter);
                    if (status == unchecked((int)0x887A0002))
                        break; // DXGI_ERROR_NOT_FOUND
                    Marshal.ThrowExceptionForHR(status);
                    try
                    {
                        var describe = (GetDesc1)Method(adapter, 10, typeof(GetDesc1)); // IDXGIAdapter1
                        Description info;
                        Marshal.ThrowExceptionForHR(describe(adapter, out info));
                        if ((info.Flags & 2) != 0)
                            continue; // DXGI_ADAPTER_FLAG_SOFTWARE
                        results.Add(
                            new GraphicsAdapterInfo
                            {
                                VendorId = info.VendorId,
                                Name = info.Name.Trim(),
                                Luid =
                                    "0x" + info.LuidHigh.ToString("x8") + "_0x" + info.LuidLow.ToString("x8"),
                                DedicatedVideoBytes = info.DedicatedVideo.ToUInt64(),
                                SharedSystemBytes = info.SharedSystem.ToUInt64(),
                            }
                        );
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }
            }
            finally
            {
                Marshal.Release(factory);
            }
            return results;
        }
    }

    internal sealed class AdapterLoad
    {
        readonly Dictionary<string, double> totals = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase
        );

        public void Add(string engine, double value)
        {
            if (value < 0 || Double.IsNaN(value) || Double.IsInfinity(value))
                return;
            double previous;
            totals.TryGetValue(engine, out previous);
            totals[engine] = previous + value;
        }

        // WDDM reports a percentage for each process on each physical engine.
        // Sum processes on the same engine, then use the busiest engine per LUID.
        public IDictionary<string, double> ByAdapter()
        {
            var engines = new Dictionary<string, Dictionary<string, double>>(
                StringComparer.OrdinalIgnoreCase
            );
            foreach (var value in totals)
            {
                string instance = value.Key;
                if (!instance.StartsWith("luid_", StringComparison.OrdinalIgnoreCase))
                    continue;
                string[] parts = instance.Substring(5).Split('_');
                uint high,
                    low,
                    physical,
                    engine;
                if (
                    parts.Length < 8
                    || !Hex(parts[0], out high)
                    || !Hex(parts[1], out low)
                    || !parts[2].Equals("phys", StringComparison.OrdinalIgnoreCase)
                    || !UInt32.TryParse(parts[3], out physical)
                    || !parts[4].Equals("eng", StringComparison.OrdinalIgnoreCase)
                    || !UInt32.TryParse(parts[5], out engine)
                    || !parts[6].Equals("engtype", StringComparison.OrdinalIgnoreCase)
                )
                    continue;

                string luid = "0x" + high.ToString("x8") + "_0x" + low.ToString("x8");
                Dictionary<string, double> adapter;
                if (!engines.TryGetValue(luid, out adapter))
                    engines.Add(luid, adapter = new Dictionary<string, double>());
                string key = physical + "/" + engine;
                double previous;
                adapter.TryGetValue(key, out previous);
                adapter[key] = previous + value.Value;
            }
            return engines.ToDictionary(
                pair => pair.Key,
                pair => Math.Min(100, pair.Value.Values.Max()),
                StringComparer.OrdinalIgnoreCase
            );
        }

        static bool Hex(string text, out uint value)
        {
            value = 0;
            return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && UInt32.TryParse(
                    text.Substring(2),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out value
                );
        }
    }
}
