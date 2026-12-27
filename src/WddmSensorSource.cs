using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    // Read-only WDDM 2.4 telemetry from the DXGI-selected adapter. Query types,
    // structure layouts and units come from d3dkmthk.h and d3dkmdt.h (x64).
    internal sealed class WddmSensorSource : IDisposable
    {
        internal const string Provider = SensorReading.WddmProvider;
        const GpuFields AdapterFields = GpuFields.Temperature | GpuFields.MemoryClock | GpuFields.FanRpm;
        const int PhysicalAdapterCount = 30,
            NodeMetadata = 25,
            NodePerfData = 61,
            AdapterPerfData = 62,
            AdapterPerfCaps = 63;
        const int Engine3D = 1;
        const int UmdDriverName = 1,
            UmdDx11 = 2,
            UmdFileNameChars = 260;
        const int NodeMetadataSize = 78; // d3dkmdt.h packs this WDDM metadata block to one byte.
        const double RetrySeconds = 30;
        readonly object gate = new object();
        readonly byte[] clear = new byte[NodeMetadataSize]; // Largest query is D3DKMT_NODEMETADATA.
        IntPtr buffer;
        uint handle;
        string activeLuid;
        double nextOpen,
            nextAdapter,
            nextNode;
        int node = -1;
        uint maxFan;

        [StructLayout(LayoutKind.Sequential)]
        struct OpenAdapter
        {
            public uint Low,
                High,
                Handle;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct QueryInfo
        {
            public uint Handle;
            public int Type;
            public IntPtr Data;
            public uint Size;
        }

        [
            DllImport("gdi32.dll", ExactSpelling = true),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter open);

        [
            DllImport("gdi32.dll", ExactSpelling = true),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int D3DKMTQueryAdapterInfo(ref QueryInfo info);

        [
            DllImport("gdi32.dll", ExactSpelling = true),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int D3DKMTCloseAdapter(ref uint handle);

        internal static bool TryLuid(string luid, out uint high, out uint low)
        {
            low = high = 0;
            return luid != null
                && luid.Length == 21
                && luid.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && String.Compare(luid, 10, "_0x", 0, 3, StringComparison.OrdinalIgnoreCase) == 0
                && UInt32.TryParse(
                    luid.Substring(2, 8),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out high
                )
                && UInt32.TryParse(
                    luid.Substring(13, 8),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out low
                );
        }

        internal static string DriverPackageNvml(string systemDirectory, string umdPath)
        {
            if (String.IsNullOrEmpty(systemDirectory) || String.IsNullOrEmpty(umdPath))
                return null;
            const string systemRoot = @"\SystemRoot\";
            if (umdPath.StartsWith(systemRoot, StringComparison.OrdinalIgnoreCase))
                umdPath = Path.Combine(
                    Path.GetDirectoryName(systemDirectory),
                    umdPath.Substring(systemRoot.Length)
                );
            if (
                umdPath.StartsWith(@"\??\", StringComparison.Ordinal)
                || umdPath.StartsWith(@"\\?\", StringComparison.Ordinal)
            )
                umdPath = umdPath.Substring(4);
            if (!Path.IsPathRooted(umdPath))
                return null;
            try
            {
                string repository =
                    Path.Combine(systemDirectory, "DriverStore", "FileRepository")
                    + Path.DirectorySeparatorChar;
                string package = Path.GetDirectoryName(Path.GetFullPath(umdPath));
                if (package == null || !package.StartsWith(repository, StringComparison.OrdinalIgnoreCase))
                    return null;
                return Path.Combine(package, "nvml.dll");
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (NotSupportedException)
            {
                return null;
            }
            catch (PathTooLongException)
            {
                return null;
            }
        }

        internal static string FindDriverPackageNvml(string luid)
        {
            var adapter = new OpenAdapter();
            if (
                !TryLuid(luid, out adapter.High, out adapter.Low)
                || D3DKMTOpenAdapterFromLuid(ref adapter) != 0
            )
                return null;
            try
            {
                // D3DKMT_UMDFILENAMEINFO: native enum followed by MAX_PATH WCHARs.
                var bytes = new byte[sizeof(int) + UmdFileNameChars * sizeof(char)];
                IntPtr data = Marshal.AllocHGlobal(bytes.Length);
                try
                {
                    Marshal.Copy(bytes, 0, data, bytes.Length);
                    Marshal.WriteInt32(data, UmdDx11);
                    var query = new QueryInfo
                    {
                        Handle = adapter.Handle,
                        Type = UmdDriverName,
                        Data = data,
                        Size = (uint)bytes.Length,
                    };
                    if (D3DKMTQueryAdapterInfo(ref query) != 0)
                        return null;
                    string path = Marshal.PtrToStringUni(IntPtr.Add(data, sizeof(int)), UmdFileNameChars);
                    int end = path.IndexOf('\0');
                    if (end <= 0)
                        return null;
                    return DriverPackageNvml(Environment.SystemDirectory, path.Substring(0, end));
                }
                finally
                {
                    Marshal.FreeHGlobal(data);
                }
            }
            finally
            {
                D3DKMTCloseAdapter(ref adapter.Handle);
            }
        }

        bool Query(int type, int size, int ordinal = 0)
        {
            Marshal.Copy(clear, 0, buffer, size);
            Marshal.WriteInt32(buffer, ordinal); // Physical index 0 or the node ordinal for physical index 0.
            var info = new QueryInfo
            {
                Handle = handle,
                Type = type,
                Data = buffer,
                Size = (uint)size,
            };
            return D3DKMTQueryAdapterInfo(ref info) == 0;
        }

        bool Open(string luid, double now)
        {
            if (!String.Equals(luid, activeLuid, StringComparison.OrdinalIgnoreCase))
            {
                Close();
                activeLuid = luid;
                nextOpen = nextAdapter = nextNode = 0;
            }
            if (handle != 0)
                return true;
            if (now < nextOpen)
                return false;
            nextOpen = now + RetrySeconds;
            var adapter = new OpenAdapter();
            if (
                !TryLuid(luid, out adapter.High, out adapter.Low)
                || D3DKMTOpenAdapterFromLuid(ref adapter) != 0
            )
                return false;
            handle = adapter.Handle;
            if (buffer == IntPtr.Zero)
                buffer = Marshal.AllocHGlobal(clear.Length);
            // A LUID can span linked GPUs. Without a physical board choice there is no
            // unambiguous scalar to attach to this card.
            if (!Query(PhysicalAdapterCount, 4) || Marshal.ReadInt32(buffer) != 1)
            {
                Close();
                return false;
            }
            if (Query(AdapterPerfCaps, 40))
                maxFan = unchecked((uint)Marshal.ReadInt32(buffer, 24));
            return true;
        }

        void FindGraphicsNode()
        {
            // Node ordinals are contiguous. Some hybrid drivers put a copy engine first.
            for (int i = 0; i < 64; i++)
            {
                if (!Query(NodeMetadata, NodeMetadataSize, i))
                    break;
                if (Marshal.ReadInt32(buffer, 4) == Engine3D)
                {
                    node = i;
                    break;
                }
            }
        }

        internal static void AddAdapterRows(
            List<SensorReading> rows,
            string model,
            string luid,
            GpuFields missing,
            uint deciC,
            ulong memoryHz,
            uint rpm,
            uint maxRpm
        )
        {
            // Successful queries can return a zero-filled block for unsupported fields.
            if ((missing & GpuFields.Temperature) != 0 && deciC > 0 && deciC <= 1500)
                Add(
                    rows,
                    model,
                    luid,
                    SensorMetric.GpuTemperature,
                    "Adapter temperature",
                    "°C",
                    deciC / 10.0
                );
            if ((missing & GpuFields.MemoryClock) != 0 && memoryHz > 0 && memoryHz <= 100000000000UL)
                Add(
                    rows,
                    model,
                    luid,
                    SensorMetric.GpuMemoryClock,
                    "Adapter memory clock",
                    "MHz",
                    memoryHz / 1000000.0
                );
            if (
                (missing & GpuFields.FanRpm) != 0
                && rpm <= 100000
                && (rpm > 0 || (maxRpm > 0 && maxRpm <= 100000))
            )
                Add(rows, model, luid, SensorMetric.GpuFanRpm, "Adapter fan", "RPM", rpm);
            // AdapterPerfData.Power is tenths of a percentage and cannot yield watts.
        }

        static void Add(
            List<SensorReading> rows,
            string model,
            string luid,
            SensorMetric metric,
            string label,
            string unit,
            double value
        )
        {
            rows.Add(
                new SensorReading
                {
                    Provider = Provider,
                    Sensor = model,
                    Device = luid,
                    Metric = metric,
                    Label = label,
                    Unit = unit,
                    Value = value,
                }
            );
        }

        internal List<SensorReading> Read(string luid, string model, GpuFields missing)
        {
            var rows = new List<SensorReading>();
            lock (gate)
            {
                if (
                    String.IsNullOrEmpty(luid)
                    || String.IsNullOrEmpty(model)
                    || (missing & (AdapterFields | GpuFields.GraphicsClock)) == 0
                )
                {
                    Close();
                    return rows;
                }
                double now = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
                try
                {
                    if (!Open(luid, now))
                        return rows;
                    if ((missing & AdapterFields) != 0 && now >= nextAdapter)
                    {
                        if (Query(AdapterPerfData, 64))
                            AddAdapterRows(
                                rows,
                                model,
                                luid,
                                missing,
                                unchecked((uint)Marshal.ReadInt32(buffer, 56)),
                                unchecked((ulong)Marshal.ReadInt64(buffer, 8)),
                                unchecked((uint)Marshal.ReadInt32(buffer, 48)),
                                maxFan
                            );
                        if (rows.Count == 0)
                            nextAdapter = now + RetrySeconds;
                    }
                    if ((missing & GpuFields.GraphicsClock) != 0 && now >= nextNode)
                    {
                        if (node < 0)
                            FindGraphicsNode();
                        if (node >= 0 && Query(NodePerfData, 56, node))
                        {
                            ulong hz = unchecked((ulong)Marshal.ReadInt64(buffer, 8));
                            if (hz > 0 && hz <= 100000000000UL)
                                Add(
                                    rows,
                                    model,
                                    luid,
                                    SensorMetric.GpuClock,
                                    "3D engine " + node + " clock",
                                    "MHz",
                                    hz / 1000000.0
                                );
                            else
                                nextNode = now + RetrySeconds;
                        }
                        else
                        {
                            node = -1;
                            nextNode = now + RetrySeconds;
                        }
                    }
                    // Reopen after device removal or a driver reset. Keep each independent
                    // query alive while the other can still supply a measured field.
                    if (
                        rows.Count == 0
                        && ((missing & AdapterFields) == 0 || now < nextAdapter)
                        && ((missing & GpuFields.GraphicsClock) == 0 || now < nextNode)
                    )
                    {
                        Close();
                        nextOpen = now + RetrySeconds;
                    }
                }
                catch (EntryPointNotFoundException)
                {
                    Close();
                    nextOpen = now + RetrySeconds;
                }
                catch (DllNotFoundException)
                {
                    Close();
                    nextOpen = now + RetrySeconds;
                }
            }
            return rows;
        }

        void Close()
        {
            if (handle != 0)
            {
                D3DKMTCloseAdapter(ref handle);
                handle = 0;
            }
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
            }
            node = -1;
            maxFan = 0;
        }

        public void Dispose()
        {
            lock (gate)
            {
                Close();
                activeLuid = null;
                nextOpen = nextAdapter = nextNode = 0;
            }
        }
    }
}
