using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB
{
    // Read-only telemetry exported by the installed display driver.
    internal sealed class NvidiaSensorSource : ISensorSource
    {
        const string Nvml = "NVIDIA driver (NVML)",
            Nvapi = "NVIDIA driver (NVAPI)";
        const CallingConvention Abi = CallingConvention.Cdecl;
        const GpuFields MemoryFields = GpuFields.MemoryAllocated | GpuFields.MemoryAvailable;
        const GpuFields NvmlFields =
            GpuFields.Temperature
            | GpuFields.GraphicsClock
            | GpuFields.MemoryClock
            | GpuFields.Power
            | MemoryFields;
        const uint SearchDllDirectory = 0x00000100,
            SearchSystem32 = 0x00000800;
        const uint PowerAverage = 185,
            PowerInstant = 186;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(Abi)]
        delegate int StatusCall();

        [UnmanagedFunctionPointer(Abi)]
        delegate int DeviceCount(out uint count);

        [UnmanagedFunctionPointer(Abi)]
        delegate int DeviceByIndex(uint index, out IntPtr device);

        [UnmanagedFunctionPointer(Abi, CharSet = CharSet.Ansi)]
        delegate int DeviceName(IntPtr device, StringBuilder name, uint length);

        [UnmanagedFunctionPointer(Abi)]
        delegate int DeviceValue(IntPtr device, uint kind, out uint value);

        [UnmanagedFunctionPointer(Abi)]
        delegate int DevicePower(IntPtr device, out uint milliwatts);

        [UnmanagedFunctionPointer(Abi)]
        delegate int DeviceMemory(IntPtr device, out MemoryInfo memory);

        [UnmanagedFunctionPointer(Abi)]
        delegate int DeviceField(IntPtr device, int count, ref FieldValue value);

        [UnmanagedFunctionPointer(Abi)]
        delegate IntPtr QueryInterface(uint id);

        [UnmanagedFunctionPointer(Abi)]
        delegate int PhysicalGpus(
            [Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 64)] IntPtr[] devices,
            out int count
        );

        [UnmanagedFunctionPointer(Abi, CharSet = CharSet.Ansi)]
        delegate int PhysicalName(IntPtr device, StringBuilder name);

        [UnmanagedFunctionPointer(Abi)]
        delegate int AdapterId(IntPtr device, out OsAdapterId luid);

        [UnmanagedFunctionPointer(Abi)]
        delegate int LogicalHandle(IntPtr physical, out IntPtr logical);

        [UnmanagedFunctionPointer(Abi)]
        delegate int LogicalInfo(IntPtr logical, ref LogicalGpu data);

        [UnmanagedFunctionPointer(Abi)]
        delegate int PhysicalMemory(IntPtr device, ref ExtendedMemory memory);

        [UnmanagedFunctionPointer(Abi)]
        delegate int PhysicalThermal(IntPtr device, ref ThermalSensors thermal);

        [StructLayout(LayoutKind.Sequential)]
        struct OsAdapterId
        {
            public uint Low,
                High;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        internal struct LogicalGpu
        {
            public uint Version;
            public IntPtr AdapterId;
            public uint PhysicalCount;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
            public IntPtr[] Handles;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public uint[] Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryInfo
        {
            public ulong Total,
                Free,
                Used;
        }

        // NVIDIA nvapi_lite_common.h: NV_GPU_MEMORY_INFO_EX_V1; memory sizes are in bytes.
        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        internal struct ExtendedMemory
        {
            public uint Version;
            public ulong Dedicated,
                Available,
                System,
                Shared,
                CurrentAvailable,
                Evicted,
                Evictions,
                Promoted,
                Promotions;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct FieldValue
        {
            public uint Field,
                Scope;
            public long Timestamp,
                Latency;
            public int Type,
                Status;
            public ulong Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct ThermalSensors
        {
            public uint Version,
                Mask;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public int[] Reserved;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public int[] Temperatures;
        }

        readonly Func<string, IntPtr> loadSystemLibrary;
        IntPtr nvmlModule,
            nvapiModule,
            nvmlDevice,
            nvapiDevice;
        bool triedNvml,
            triedNvapi,
            nvmlInitialized,
            nvapiInitialized;
        string nvmlModel,
            nvapiModel,
            nvapiDriverModel;
        StatusCall nvmlShutdown,
            nvapiUnload;
        DeviceValue temperature,
            clock;
        DevicePower power;
        DeviceMemory memory;
        DeviceField field;
        PhysicalMemory extendedMemory;
        PhysicalThermal thermal;
        ThermalSensors thermalData;
        uint thermalMask,
            powerField;
        bool adapterConflict,
            checkedThermal,
            checkedPower,
            nvapiLuidBound,
            nvmlLuidBound;
        int nvapiPhysicalCount;
        string nvapiStatus = "not requested",
            nvmlStatus = "not requested";
        string hotspotStatus,
            powerStatus,
            memoryStatus;
        public string Diagnostic { get; private set; }
        public string Name
        {
            get { return "NVIDIA driver"; }
        }

        internal NvidiaSensorSource()
            : this(name => LoadLibraryEx(name, IntPtr.Zero, SearchSystem32)) { }

        internal NvidiaSensorSource(Func<string, IntPtr> loadSystemLibrary)
        {
            this.loadSystemLibrary = loadSystemLibrary;
        }

        static T Bind<T>(IntPtr address)
            where T : class
        {
            return address == IntPtr.Zero
                ? null
                : (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        static T Export<T>(IntPtr module, string name)
            where T : class
        {
            return Bind<T>(GetProcAddress(module, name));
        }

        static uint Version<T>(uint version)
        {
            return (uint)Marshal.SizeOf(typeof(T)) | (version << 16);
        }

        internal static bool VerifiedSinglePhysical(bool luidBound, int nvapiCount, uint nvmlCount)
        {
            return luidBound && nvapiCount == 1 && nvmlCount == 1;
        }

        bool OpenNvml(GpuSensorRequest request)
        {
            // NVML can expose a subset of the adapters seen by NVAPI. A matching
            // model cannot override a known Windows adapter identity conflict.
            if (adapterConflict)
            {
                nvmlStatus = "conflicting Windows adapter identity";
                return false;
            }
            bool uniqueVerifiedPhysical = nvapiLuidBound && nvapiPhysicalCount == 1;
            if (request.ModelAmbiguous && !uniqueVerifiedPhysical)
            {
                nvmlStatus = "adapter model is ambiguous";
                return false;
            }
            if (triedNvml)
                return nvmlDevice != IntPtr.Zero;
            triedNvml = true;
            nvmlStatus = "library unavailable";
            nvmlModule = loadSystemLibrary("nvml.dll");
            if (nvmlModule == IntPtr.Zero)
            {
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (Path.IsPathRooted(programFiles))
                {
                    string path = Path.Combine(programFiles, "NVIDIA Corporation", "NVSMI", "nvml.dll");
                    nvmlModule = LoadLibraryEx(path, IntPtr.Zero, SearchDllDirectory | SearchSystem32);
                }
            }
            if (nvmlModule == IntPtr.Zero)
            {
                string path = WddmSensorSource.FindDriverPackageNvml(request.Luid);
                if (path != null)
                    nvmlModule = LoadLibraryEx(path, IntPtr.Zero, SearchDllDirectory | SearchSystem32);
            }
            if (nvmlModule == IntPtr.Zero)
            {
                nvmlStatus = "library unavailable in the Windows driver locations";
                return false;
            }
            var initialize = Export<StatusCall>(nvmlModule, "nvmlInit_v2");
            nvmlShutdown = Export<StatusCall>(nvmlModule, "nvmlShutdown");
            var countDevices = Export<DeviceCount>(nvmlModule, "nvmlDeviceGetCount_v2");
            var getDevice = Export<DeviceByIndex>(nvmlModule, "nvmlDeviceGetHandleByIndex_v2");
            var getName = Export<DeviceName>(nvmlModule, "nvmlDeviceGetName");
            nvmlStatus = "required exports unavailable";
            if (
                initialize == null
                || nvmlShutdown == null
                || countDevices == null
                || getDevice == null
                || getName == null
            )
                return false;
            int status = initialize();
            if (status != 0)
            {
                nvmlStatus = "initialization failed (" + status + ")";
                return false;
            }
            nvmlInitialized = true;
            uint count;
            status = countDevices(out count);
            if (status != 0)
            {
                nvmlStatus = "enumeration failed (" + status + ")";
                return false;
            }
            nvmlStatus = "selected GPU model unavailable";
            if (
                count == 0
                || (request.Model == null && count != 1)
                || (
                    request.ModelAmbiguous
                    && !VerifiedSinglePhysical(nvapiLuidBound, nvapiPhysicalCount, count)
                )
            )
                return false;
            var name = new StringBuilder(96);
            IntPtr match = IntPtr.Zero;
            for (uint i = 0; i < count; i++)
            {
                IntPtr device;
                name.Length = 0;
                if (getDevice(i, out device) != 0 || getName(device, name, (uint)name.Capacity) != 0)
                {
                    nvmlStatus = "driver could not identify all GPUs";
                    return false;
                }
                string model = name.ToString().Trim();
                if (!request.AcceptsModel(model))
                    continue;
                if (match != IntPtr.Zero)
                {
                    nvmlStatus = "multiple GPUs report the selected model";
                    return false;
                }
                match = device;
                nvmlModel = request.Model ?? model;
            }
            if (match == IntPtr.Zero)
                return false;
            nvmlDevice = match;
            nvmlLuidBound = VerifiedSinglePhysical(nvapiLuidBound, nvapiPhysicalCount, count);
            nvmlStatus = nvmlLuidBound ? "GPU matched by verified physical adapter" : "GPU matched by model";
            temperature = Export<DeviceValue>(nvmlModule, "nvmlDeviceGetTemperature");
            clock = Export<DeviceValue>(nvmlModule, "nvmlDeviceGetClockInfo");
            power = Export<DevicePower>(nvmlModule, "nvmlDeviceGetPowerUsage");
            field = Export<DeviceField>(nvmlModule, "nvmlDeviceGetFieldValues");
            memory = Export<DeviceMemory>(nvmlModule, "nvmlDeviceGetMemoryInfo");
            return true;
        }

        static bool TryGetAdapterId(
            IntPtr device,
            LogicalHandle logicalHandle,
            LogicalInfo logicalInfo,
            AdapterId legacy,
            out OsAdapterId luid,
            out bool linked
        )
        {
            linked = false;
            if (logicalHandle != null && logicalInfo != null)
            {
                IntPtr logical;
                if (logicalHandle(device, out logical) == 0)
                {
                    IntPtr buffer = Marshal.AllocHGlobal(8);
                    try
                    {
                        Marshal.WriteInt64(buffer, 0);
                        var data = new LogicalGpu
                        {
                            Version = Version<LogicalGpu>(1),
                            AdapterId = buffer,
                            Handles = new IntPtr[64],
                            Reserved = new uint[8],
                        };
                        if (logicalInfo(logical, ref data) == 0 && data.PhysicalCount > 0)
                        {
                            luid = (OsAdapterId)Marshal.PtrToStructure(buffer, typeof(OsAdapterId));
                            linked = data.PhysicalCount != 1;
                            if (luid.Low != 0 || luid.High != 0)
                                return true;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            luid = new OsAdapterId();
            return legacy != null && legacy(device, out luid) == 0 && (luid.Low != 0 || luid.High != 0);
        }

        bool OpenNvapi(GpuSensorRequest request)
        {
            if (triedNvapi)
                return nvapiDevice != IntPtr.Zero && (!request.ModelAmbiguous || nvapiLuidBound);
            triedNvapi = true;
            nvapiStatus = "library unavailable";
            nvapiModule = loadSystemLibrary("nvapi64.dll");
            if (nvapiModule == IntPtr.Zero)
            {
                nvapiStatus = "library unavailable in System32";
                return false;
            }
            nvapiStatus = "required exports unavailable";
            var query = Export<QueryInterface>(nvapiModule, "nvapi_QueryInterface");
            if (query == null)
                return false;
            // Public IDs from NVIDIA's nvapi_interface.h.
            var initialize = Bind<StatusCall>(query(0x0150e828));
            nvapiUnload = Bind<StatusCall>(query(0xd22bdd7e));
            var enumerate = Bind<PhysicalGpus>(query(0xe5ac921f));
            var getName = Bind<PhysicalName>(query(0xceee8e9f));
            if (initialize == null || nvapiUnload == null || enumerate == null || getName == null)
                return false;
            int status = initialize();
            if (status != 0)
            {
                nvapiStatus = "initialization failed (" + status + ")";
                return false;
            }
            nvapiInitialized = true;
            var devices = new IntPtr[64];
            int count;
            status = enumerate(devices, out count);
            if (status != 0 || count < 1 || count > devices.Length)
            {
                nvapiStatus = "no usable physical GPU list (" + status + ")";
                return false;
            }
            nvapiPhysicalCount = count;
            uint high,
                low;
            bool useLuid = WddmSensorSource.TryLuid(request.Luid, out high, out low);
            var logicalHandle = useLuid ? Bind<LogicalHandle>(query(0xadd604d1)) : null;
            var logicalInfo = useLuid ? Bind<LogicalInfo>(query(0x842b066e)) : null;
            var getLuid = useLuid ? Bind<AdapterId>(query(0x0ff07fde)) : null;
            var name = new StringBuilder(64);
            IntPtr match = IntPtr.Zero,
                modelMatch = IntPtr.Zero;
            string matchName = null,
                modelMatchName = null;
            int modelMatches = 0;
            bool incompleteNames = false,
                knownAdapter = false;
            for (int i = 0; i < count; i++)
            {
                IntPtr device = devices[i];
                OsAdapterId luid;
                bool linked;
                bool knownLuid = TryGetAdapterId(
                    device,
                    logicalHandle,
                    logicalInfo,
                    getLuid,
                    out luid,
                    out linked
                );
                knownAdapter |= knownLuid;
                bool exact = useLuid && knownLuid && luid.High == high && luid.Low == low;
                if (exact && (linked || match != IntPtr.Zero))
                {
                    adapterConflict = true;
                    nvapiStatus = "Windows adapter spans multiple physical GPUs";
                    return false;
                }
                name.Length = 0;
                if (getName(device, name) != 0)
                {
                    if (exact)
                    {
                        nvapiStatus = "driver could not name selected GPU";
                        return false;
                    }
                    incompleteNames = true;
                    continue;
                }
                string model = name.ToString().Trim();
                if (model.Length == 0)
                {
                    incompleteNames = true;
                    continue;
                }
                if (!model.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase))
                    model = "NVIDIA " + model;
                if (exact)
                {
                    match = device;
                    matchName = model;
                }
                if (request.AcceptsModel(model))
                {
                    modelMatches++;
                    if (!knownLuid && !linked)
                    {
                        modelMatch = device;
                        modelMatchName = model;
                    }
                }
            }
            nvapiLuidBound = match != IntPtr.Zero;
            if (
                !nvapiLuidBound
                && !request.ModelAmbiguous
                && !incompleteNames
                && modelMatches == 1
                && (!useLuid || request.Model != null)
            )
            {
                match = modelMatch;
                matchName = modelMatchName;
            }
            if (match == IntPtr.Zero)
            {
                adapterConflict = useLuid && knownAdapter;
                nvapiStatus = useLuid
                    ? "no GPU matched the Windows adapter"
                    : "selected GPU model unavailable";
                return false;
            }
            nvapiDevice = match;
            nvapiDriverModel = matchName;
            nvapiModel = request.Model ?? matchName;
            nvapiStatus = nvapiLuidBound ? "GPU matched by Windows adapter" : "GPU matched by model";
            extendedMemory = Bind<PhysicalMemory>(query(0xc0599498));
            // Thermal channel mapping follows LibreHardwareMonitor (MPL-2.0):
            // https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LibreHardwareMonitorLib/Hardware/Gpu/NvidiaGpu.cs
            // RTX 40-series drivers expose hotspot in slot 1, in signed 1/256 °C units.
            if (IsAdaGeForce(nvapiDriverModel))
                thermal = Bind<PhysicalThermal>(query(0x65fe3aad));
            return true;
        }

        static bool IsAdaGeForce(string model)
        {
            return model != null
                && model.StartsWith("NVIDIA GeForce RTX 40", StringComparison.OrdinalIgnoreCase);
        }

        internal static double? DecodeHotspot(string model, int raw)
        {
            return IsAdaGeForce(model) && raw > 0 && raw <= 150 * 256 ? (double?)(raw / 256.0) : null;
        }

        double? ReadHotspot()
        {
            hotspotStatus = thermal == null ? "thermal query unavailable" : "hotspot channel unavailable";
            if (thermal == null)
                return null;
            if (!checkedThermal)
            {
                checkedThermal = true;
                thermalData = new ThermalSensors
                {
                    Version = Version<ThermalSensors>(2),
                    Reserved = new int[8],
                    Temperatures = new int[32],
                };
                // Select the mask size advertised by this driver before reading its table.
                for (int i = 0; i < 32; i++)
                {
                    uint bit = 1u << i;
                    thermalData.Mask = bit;
                    if (thermal(nvapiDevice, ref thermalData) != 0)
                        break;
                    thermalMask |= bit;
                }
            }
            if ((thermalMask & 2) == 0)
                return null;
            thermalData.Mask = thermalMask;
            thermalData.Temperatures[1] = 0;
            int status = thermal(nvapiDevice, ref thermalData);
            if (status != 0)
            {
                hotspotStatus = "thermal query failed (" + status + ")";
                return null;
            }
            var value = DecodeHotspot(nvapiDriverModel, thermalData.Temperatures[1]);
            hotspotStatus = value.HasValue ? "reading" : "driver returned no hotspot";
            return value;
        }

        internal static double? DecodePower(FieldValue value)
        {
            if (value.Status != 0 || (value.Type != 1 && value.Type != 2 && value.Type != 3))
                return null;
            ulong milliwatts = value.Type == 3 ? value.Value : (uint)value.Value;
            return milliwatts <= 5000000 ? (double?)(milliwatts / 1000.0) : null;
        }

        double? ReadPower()
        {
            uint milliwatts;
            powerStatus = "power query unavailable";
            if (power != null)
            {
                int status = power(nvmlDevice, out milliwatts);
                if (status == 0 && milliwatts <= 5000000)
                {
                    powerStatus = "reading";
                    return milliwatts / 1000.0;
                }
                powerStatus =
                    status == 0 ? "driver returned invalid wattage" : "power query failed (" + status + ")";
            }
            if (field == null)
                return null;
            if (!checkedPower)
            {
                checkedPower = true;
                foreach (uint id in new[] { PowerAverage, PowerInstant })
                {
                    var value = new FieldValue { Field = id };
                    if (field(nvmlDevice, 1, ref value) != 0)
                        continue;
                    var watts = DecodePower(value);
                    if (watts.HasValue)
                    {
                        powerField = id;
                        powerStatus = "reading";
                        return watts;
                    }
                }
            }
            if (powerField == 0)
                return null;
            var sample = new FieldValue { Field = powerField };
            var result = field(nvmlDevice, 1, ref sample) == 0 ? DecodePower(sample) : null;
            if (result.HasValue)
                powerStatus = "reading";
            return result;
        }

        static void Add(
            List<SensorReading> rows,
            GpuSensorRequest request,
            string model,
            string provider,
            SensorMetric metric,
            string label,
            string unit,
            double value,
            bool luidBound = false
        )
        {
            rows.Add(
                new SensorReading
                {
                    IsLuidBound = luidBound,
                    Metric = metric,
                    Provider = provider,
                    Sensor = model,
                    Device = request.Luid,
                    Label = label,
                    Unit = unit,
                    Value = value,
                }
            );
        }

        internal static bool AddMemory(
            List<SensorReading> rows,
            GpuSensorRequest request,
            string model,
            string provider,
            ulong total,
            ulong free,
            ulong used,
            bool luidBound = false
        )
        {
            if (total == 0 || free > total || used != total - free)
                return false;
            Add(
                rows,
                request,
                model,
                provider,
                SensorMetric.GpuMemoryAllocated,
                "Dedicated VRAM used",
                "MB",
                used / 1048576.0,
                luidBound
            );
            Add(
                rows,
                request,
                model,
                provider,
                SensorMetric.GpuMemoryAvailable,
                "Dedicated VRAM free",
                "MB",
                free / 1048576.0,
                luidBound
            );
            return true;
        }

        List<SensorReading> Finish(List<SensorReading> rows, GpuSensorRequest request)
        {
            string diagnostic = "NVAPI · " + nvapiStatus + ". NVML · " + nvmlStatus + ".";
            if ((request.Missing & GpuFields.Hotspot) != 0 && hotspotStatus != null)
                diagnostic += " Hotspot · " + hotspotStatus + ".";
            if ((request.Missing & GpuFields.Power) != 0 && powerStatus != null)
                diagnostic += " Wattage · " + powerStatus + ".";
            if ((request.Missing & MemoryFields) != 0 && memoryStatus != null)
                diagnostic += " VRAM · " + memoryStatus + ".";
            Diagnostic = diagnostic;
            return rows;
        }

        public List<SensorReading> Read(GpuSensorRequest request)
        {
            hotspotStatus = powerStatus = memoryStatus = null;
            var rows = new List<SensorReading>();
            bool needMemory = (request.Missing & MemoryFields) != 0;
            if (
                (
                    needMemory
                    || (request.Missing & GpuFields.Hotspot) != 0
                    || (
                        (request.ModelAmbiguous || !String.IsNullOrEmpty(request.Luid))
                        && (request.Missing & NvmlFields) != 0
                    )
                ) && OpenNvapi(request)
            )
            {
                if ((request.Missing & GpuFields.Hotspot) != 0)
                {
                    var hotspot = ReadHotspot();
                    if (hotspot.HasValue)
                        Add(
                            rows,
                            request,
                            nvapiModel,
                            Nvapi,
                            SensorMetric.GpuHotspot,
                            "GPU hotspot",
                            "°C",
                            hotspot.Value,
                            nvapiLuidBound
                        );
                }
                if (needMemory && extendedMemory != null)
                {
                    var info = new ExtendedMemory { Version = Version<ExtendedMemory>(1) };
                    int status = extendedMemory(nvapiDevice, ref info);
                    if (
                        status == 0
                        && (info.Available > 0 || info.CurrentAvailable > 0)
                        && info.CurrentAvailable <= info.Dedicated
                        && AddMemory(
                            rows,
                            request,
                            nvapiModel,
                            Nvapi,
                            info.Dedicated,
                            info.CurrentAvailable,
                            info.Dedicated - info.CurrentAvailable,
                            nvapiLuidBound
                        )
                    )
                        needMemory = false;
                    memoryStatus = needMemory
                        ? (
                            status == 0
                                ? "NVAPI returned no dedicated memory"
                                : "NVAPI query failed (" + status + ")"
                        )
                        : "reading";
                }
            }
            GpuFields remaining = needMemory ? request.Missing : request.Missing & ~MemoryFields;
            if ((remaining & NvmlFields) == 0 || !OpenNvml(request))
                return Finish(rows, request);
            uint value;
            if (
                (remaining & GpuFields.Temperature) != 0
                && temperature != null
                && temperature(nvmlDevice, 0, out value) == 0
                && value <= 150
            )
                Add(
                    rows,
                    request,
                    nvmlModel,
                    Nvml,
                    SensorMetric.GpuTemperature,
                    "GPU die temperature",
                    "°C",
                    value,
                    nvmlLuidBound
                );
            if (
                (remaining & GpuFields.GraphicsClock) != 0
                && clock != null
                && clock(nvmlDevice, 0, out value) == 0
            )
                Add(
                    rows,
                    request,
                    nvmlModel,
                    Nvml,
                    SensorMetric.GpuClock,
                    "Graphics domain clock",
                    "MHz",
                    value,
                    nvmlLuidBound
                );
            if (
                (remaining & GpuFields.MemoryClock) != 0
                && clock != null
                && clock(nvmlDevice, 2, out value) == 0
            )
                Add(
                    rows,
                    request,
                    nvmlModel,
                    Nvml,
                    SensorMetric.GpuMemoryClock,
                    "Memory domain clock",
                    "MHz",
                    value,
                    nvmlLuidBound
                );
            if ((remaining & GpuFields.Power) != 0)
            {
                var watts = ReadPower();
                if (watts.HasValue)
                    Add(
                        rows,
                        request,
                        nvmlModel,
                        Nvml,
                        SensorMetric.GpuPower,
                        "Device power",
                        "W",
                        watts.Value,
                        nvmlLuidBound
                    );
            }
            if (needMemory && memory != null)
            {
                MemoryInfo vram;
                int status = memory(nvmlDevice, out vram);
                if (
                    status == 0
                    && AddMemory(
                        rows,
                        request,
                        nvmlModel,
                        Nvml,
                        vram.Total,
                        vram.Free,
                        vram.Used,
                        nvmlLuidBound
                    )
                )
                    memoryStatus = "reading";
                else
                    memoryStatus =
                        status == 0
                            ? "NVML returned inconsistent dedicated memory"
                            : "NVML query failed (" + status + ")";
            }
            return Finish(rows, request);
        }

        public void Dispose()
        {
            if (nvmlInitialized)
                nvmlShutdown();
            if (nvapiInitialized)
                nvapiUnload();
            if (nvmlModule != IntPtr.Zero)
                FreeLibrary(nvmlModule);
            if (nvapiModule != IntPtr.Zero)
                FreeLibrary(nvapiModule);
            nvmlModule = nvapiModule = nvmlDevice = nvapiDevice = IntPtr.Zero;
            triedNvml =
                triedNvapi =
                nvmlInitialized =
                nvapiInitialized =
                checkedThermal =
                checkedPower =
                    false;
            adapterConflict = false;
            thermalMask = powerField = 0;
            nvapiPhysicalCount = 0;
            nvapiLuidBound = nvmlLuidBound = false;
            nvapiStatus = nvmlStatus = "not requested";
        }
    }
}
