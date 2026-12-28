using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmberRGB
{
    [Flags]
    internal enum GpuFields
    {
        None = 0,
        Temperature = 1,
        GraphicsClock = 2,
        MemoryClock = 4,
        Power = 8,
        Hotspot = 16,
        FanRpm = 32,
        MemoryAllocated = 64,
        MemoryAvailable = 128,
        All = 255,
    }

    internal struct GpuSensorRequest
    {
        public GpuFields Missing;
        public string Model,
            Luid;
        public bool CpuThermal,
            ModelAmbiguous;
        public int IntervalMs;

        public bool AcceptsModel(string model)
        {
            return !String.IsNullOrWhiteSpace(model)
                && (Model == null || String.Equals(Model, model, StringComparison.OrdinalIgnoreCase));
        }

        public bool AcceptsReading(SensorReading row)
        {
            if (!row.HasValidValue)
                return false;
            if (row.IsLuidBound)
                return Luid != null && String.Equals(Luid, row.Device, StringComparison.OrdinalIgnoreCase);
            return !ModelAmbiguous
                && AcceptsModel(row.Sensor)
                && (
                    row.Device == null || String.Equals(Luid, row.Device, StringComparison.OrdinalIgnoreCase)
                );
        }

        public static GpuFields Field(SensorMetric metric)
        {
            switch (metric)
            {
                case SensorMetric.GpuTemperature:
                    return GpuFields.Temperature;
                case SensorMetric.GpuClock:
                    return GpuFields.GraphicsClock;
                case SensorMetric.GpuMemoryClock:
                    return GpuFields.MemoryClock;
                case SensorMetric.GpuPower:
                    return GpuFields.Power;
                case SensorMetric.GpuFanRpm:
                    return GpuFields.FanRpm;
                case SensorMetric.GpuHotspot:
                    return GpuFields.Hotspot;
                case SensorMetric.GpuMemoryAllocated:
                    return GpuFields.MemoryAllocated;
                case SensorMetric.GpuMemoryAvailable:
                    return GpuFields.MemoryAvailable;
                default:
                    return GpuFields.None;
            }
        }

        // A model may have multiple sensor blocks for one HWiNFO GPU index. Only
        // a single matching physical index can feed the Windows-selected adapter.
        public static GpuSensorRequest Select(ref List<SensorReading> rows, string selected, bool ambiguous)
        {
            int? index = null;
            string model = selected;
            if (rows != null)
            {
                foreach (var row in rows)
                {
                    if (
                        !row.IsGpuMetric
                        || !row.GpuIndex.HasValue
                        || (
                            selected != null
                            && !String.Equals(selected, row.GpuModel, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        continue;
                    if (
                        index.HasValue
                        && (
                            index != row.GpuIndex
                            || !String.Equals(model, row.GpuModel, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        ambiguous = true;
                    index = row.GpuIndex;
                    model = row.GpuModel;
                }
                bool reject = ambiguous;
                Func<SensorReading, bool> keep = r =>
                    !r.IsGpuMetric
                    || (
                        !reject
                        && index.HasValue
                        && r.GpuIndex == index
                        && String.Equals(r.GpuModel, model, StringComparison.OrdinalIgnoreCase)
                    );
                if (rows.Any(r => !keep(r)))
                    rows = rows.Where(keep).ToList();
            }
            var request = new GpuSensorRequest
            {
                Model = selected ?? model,
                ModelAmbiguous = ambiguous,
                Missing = ambiguous ? GpuFields.None : GpuFields.All,
            };
            if (rows != null)
                foreach (var row in rows)
                    if (row.HasValidValue)
                        request.Missing &= ~Field(row.Metric);
            return request;
        }
    }

    internal interface ISensorSource : IDisposable
    {
        string Name { get; }
        List<SensorReading> Read(GpuSensorRequest request);
    }

    internal sealed class HwInfoSource : ISensorSource
    {
        readonly HwInfoDecoder decoder = new HwInfoDecoder();
        public string Name
        {
            get { return "HWiNFO"; }
        }

        public List<SensorReading> Read(GpuSensorRequest request)
        {
            return HwInfoFeed.Read(decoder);
        }

        public void Dispose() { }

        internal static void IdentifyGpu(SensorReading row)
        {
            const string prefix = "GPU [#";
            string sensor = row.Sensor;
            if (sensor == null || !sensor.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return;
            int end = sensor.IndexOf("]: ", prefix.Length, StringComparison.Ordinal),
                index;
            if (
                end <= prefix.Length
                || !Int32.TryParse(
                    sensor.Substring(prefix.Length, end - prefix.Length),
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out index
                )
            )
                return;
            string model = sensor.Substring(end + 3).Split(':')[0].Trim();
            if (model.Length == 0)
                return;
            row.GpuIndex = index;
            row.GpuModel = model;
        }

        internal static SensorMetric Classify(SensorReading reading)
        {
            string sensor = reading.Sensor ?? "",
                label = reading.Label ?? "",
                unit = reading.Unit;
            bool temperature = unit == "°C" || unit == "C" || unit == "℃";
            if (unit == "RPM")
            {
                if (reading.GpuIndex.HasValue && label == "GPU Fan")
                    return SensorMetric.GpuFanRpm;
                if (
                    sensor.StartsWith("ASUS EC", StringComparison.OrdinalIgnoreCase)
                    && (label == "GPU Fan" || label == "GPU Fan Speed")
                )
                    return SensorMetric.ChassisGpuFan;
                bool cpuHeader =
                    label == "CPU" && sensor.IndexOf("Nuvoton", StringComparison.OrdinalIgnoreCase) >= 0;
                bool cpuTach =
                    (label == "CPU Fan" || label == "CPU Fan Speed")
                    && sensor.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase);
                return cpuHeader || cpuTach ? SensorMetric.CpuHeaderFan : SensorMetric.Fan;
            }
            if (
                sensor.Equals("Memory Timings", StringComparison.OrdinalIgnoreCase)
                && label == "Memory Clock"
                && unit == "MHz"
            )
                return SensorMetric.MemoryClock;
            if (sensor.StartsWith("CPU [#0]", StringComparison.OrdinalIgnoreCase))
            {
                if (
                    (
                        label == "CPU Package"
                        || (
                            label == "CPU (Tctl/Tdie)"
                            && sensor.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0
                        )
                    ) && temperature
                )
                    return SensorMetric.CpuTemperature;
                if (label == "CPU Package Power" && unit == "W")
                    return SensorMetric.CpuPower;
                if (label == "Total CPU Utility" && unit == "%")
                    return SensorMetric.CpuUtility;
                if (unit == "MHz")
                {
                    if (label == "Average Effective Clock")
                        return SensorMetric.EffectiveClock;
                    if (
                        label.EndsWith(" Clock", StringComparison.Ordinal)
                        && label.IndexOf("Effective", StringComparison.OrdinalIgnoreCase) < 0
                    )
                    {
                        if (label.StartsWith("P-core ", StringComparison.Ordinal))
                            return SensorMetric.PerformanceCoreClock;
                        if (label.StartsWith("E-core ", StringComparison.Ordinal))
                            return SensorMetric.EfficiencyCoreClock;
                        if (label.StartsWith("Core ", StringComparison.Ordinal))
                            return SensorMetric.CoreClock;
                    }
                }
            }
            if (reading.GpuIndex.HasValue)
            {
                if (label == "GPU Temperature" && temperature)
                    return SensorMetric.GpuTemperature;
                if (label == "GPU Hot Spot Temperature" && temperature)
                    return SensorMetric.GpuHotspot;
                if (label == "GPU Core Load" && unit == "%")
                    return SensorMetric.GpuLoad;
                if (label == "GPU Clock" && unit == "MHz")
                    return SensorMetric.GpuClock;
                if (label == "GPU Memory Clock" && unit == "MHz")
                    return SensorMetric.GpuMemoryClock;
                if (
                    (label == "GPU Power" || label == "GPU Board Power" || label == "GPU Total Board Power")
                    && unit == "W"
                )
                    return SensorMetric.GpuPower;
                if (label == "GPU Memory Allocated" && unit == "MB")
                    return SensorMetric.GpuMemoryAllocated;
                if (label == "GPU Memory Available" && unit == "MB")
                    return SensorMetric.GpuMemoryAvailable;
            }
            if (unit == "W")
            {
                if (label == "PSU Power Out")
                    return SensorMetric.PsuOutput;
                if (label == "PSU Power In")
                    return SensorMetric.PsuInput;
                if (label == "PSU Power In (est)")
                    return SensorMetric.EstimatedPsuInput;
            }
            if (
                sensor.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase)
                && label.Equals("Water In T Sensor", StringComparison.OrdinalIgnoreCase)
                && temperature
            )
                return SensorMetric.WaterIn;
            return SensorMetric.Unknown;
        }
    }

    // The shared feed preserves configured fan mappings. The driver only reads
    // missing fields for one unambiguously identified NVIDIA adapter.
    internal sealed class SensorSources : IDisposable
    {
        const GpuFields MemoryFields = GpuFields.MemoryAllocated | GpuFields.MemoryAvailable;
        readonly ISensorSource shared,
            defaultDriver,
            amd;
        readonly WddmSensorSource wddm;
        readonly ICpuTemperatureSource libreCpu;
        readonly CorsairPsuSource corsairPsu;
        internal bool PsuDetails;
        ISensorSource driver;
        string lastIdentity;
        double nextShared,
            nextDriver,
            nextLibre,
            nextPsu,
            nextCpuBroker;
        bool driverActive;

        internal SensorSources(
            ISensorSource shared,
            ISensorSource driver,
            ISensorSource amd = null,
            WddmSensorSource wddm = null,
            ICpuTemperatureSource libreCpu = null,
            CorsairPsuSource corsairPsu = null
        )
        {
            this.shared = shared;
            defaultDriver = driver;
            this.amd = amd;
            this.wddm = wddm;
            this.libreCpu = libreCpu;
            this.corsairPsu = corsairPsu;
        }

        internal void ResetPsuBackoff()
        {
            nextPsu = 0;
        }

        static List<SensorReading> TryRead(
            ISensorSource source,
            GpuSensorRequest request,
            double now,
            ref double retry
        )
        {
            if (now < retry)
                return null;
            try
            {
                var readings = source.Read(request);
                if (readings.Count > 0 || source is AmdSensorSource)
                    return readings;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (BadImageFormatException) { }
            catch (System.Security.SecurityException) { }
            source.Dispose();
            retry = now + 30;
            return null;
        }

        internal static List<SensorReading> SelectLibreReadings(List<SensorReading> extra, ref GpuSensorRequest request)
        {
            var accepted = new List<SensorReading>();
            // An inventory match is required even for auxiliary GPU catalogue rows.
            var selected = request;
            var gpuRows = selected.ModelAmbiguous ? new List<SensorReading>()
                : extra.Where(r => r.IsLuidBound && selected.AcceptsReading(r)).ToList();
            var seen = GpuFields.None;
            var ambiguous = GpuFields.None;
            foreach (var row in gpuRows)
            {
                var field = GpuSensorRequest.Field(row.Metric);
                if (field == GpuFields.None)
                    continue;
                if ((seen & field) != 0)
                    ambiguous |= field;
                seen |= field;
            }
            // Keep allocated/available memory from the same API and update.
            if ((seen & MemoryFields) != MemoryFields || (ambiguous & MemoryFields) != 0
                || (request.Missing & MemoryFields) != MemoryFields)
                ambiguous |= MemoryFields;
            else
            {
                var total = gpuRows.Where(r => r.Metric == SensorMetric.Unknown
                    && r.Unit == "MiB" && r.Label == "GPU Memory Total")
                    .Take(2).ToArray();
                double sum = gpuRows.Where(r => (GpuSensorRequest.Field(r.Metric) & MemoryFields) != 0)
                    .Sum(r => r.Value);
                if (total.Length != 1 || sum <= 0 || Math.Abs(total[0].Value - sum) > 2)
                    ambiguous |= MemoryFields;
            }
            foreach (var row in extra)
            {
                if (!row.HasValidValue)
                    continue;
                if ((row.IsLuidBound || row.IsGpuMetric)
                    && (request.ModelAmbiguous || !row.IsLuidBound || !request.AcceptsReading(row)))
                    continue;
                var field = GpuSensorRequest.Field(row.Metric);
                if (field != GpuFields.None)
                {
                    if ((ambiguous & field) != 0 || (request.Missing & field) == 0)
                        continue;
                    request.Missing &= ~field;
                }
                accepted.Add(row);
            }
            return accepted;
        }

        internal void Read(
            MonitorSnapshot snapshot,
            double now,
            bool dashboard,
            string selected = null,
            bool ambiguous = false,
            string luid = null,
            uint vendor = 0,
            bool amdCpu = false,
            int intervalMs = 1000,
            string cpuModel = null,
            int cpuPackages = 0,
            bool libreCatalog = false
        )
        {
            var rows =
                shared == null
                    ? null
                    : TryRead(shared, new GpuSensorRequest { Missing = GpuFields.All }, now, ref nextShared);
            var request = dashboard
                ? GpuSensorRequest.Select(ref rows, selected, ambiguous)
                : new GpuSensorRequest();
            request.Luid = luid;
            request.IntervalMs = Math.Max(1000, Math.Min(5000, intervalMs));
            bool hasShared = rows != null && rows.Any(r => r.HasValidValue);
            if (hasShared)
                snapshot.Sensors = rows;
            bool hasLibre = false;
            bool hasPsu = false;
            if (
                dashboard
                && corsairPsu != null
                && now >= nextPsu
                && !snapshot.Sensors.Any(r =>
                    r.Metric == SensorMetric.PsuOutput && r.Unit == "W" && r.HasValidValue
                )
            )
            {
                var fresh = IndependentSensorSelection.Fresh(
                    corsairPsu.Read(PsuDetails, true),
                    DateTime.UtcNow,
                    TimeSpan.FromSeconds(1)
                );
                if (fresh.Count > 0 && fresh[0].Metric == SensorMetric.PsuOutput)
                {
                    snapshot.Sensors = new List<SensorReading>(snapshot.Sensors);
                    snapshot.Sensors.AddRange(fresh);
                    hasPsu = true;
                }
                else
                    nextPsu = now + 30;
            }
            bool needsLibre =
                dashboard
                && libreCpu != null
                && LibreCpuSource.Matches(cpuModel, cpuModel, cpuPackages)
                && (
                    rows == null || !rows.Any(r => r.Metric == SensorMetric.CpuTemperature && r.HasValidValue)
                );
            bool hasProtectedCpu = false;
            if (needsLibre && libreCpu is LibreCpuSource && now >= nextCpuBroker)
            {
                var protectedReadings = CpuSensorBroker.TryRead(cpuModel, cpuPackages);
                if (!libreCatalog)
                    protectedReadings.RemoveAll(r => r.Metric == SensorMetric.Unknown);
                if (protectedReadings.Count > 0)
                {
                    snapshot.Sensors = new List<SensorReading>(snapshot.Sensors);
                    snapshot.Sensors.AddRange(protectedReadings);
                    hasLibre = hasProtectedCpu = true;
                }
                else
                    nextCpuBroker = now + 5;
            }
            var libre = libreCpu as LibreCpuSource;
            bool wantLibreGpu = dashboard && !request.ModelAmbiguous
                && LibreCpuSource.GpuKind(vendor) != null && !String.IsNullOrEmpty(request.Model)
                && !String.IsNullOrEmpty(luid);
            if (libre != null && dashboard && (libreCatalog || wantLibreGpu || needsLibre && !hasProtectedCpu))
            {
                if (now >= nextLibre)
                    try
                    {
                        var extra = libre.ReadSensors(cpuModel, cpuPackages, libreCatalog,
                            includeCpu: needsLibre && !hasProtectedCpu,
                            gpuModel: wantLibreGpu ? request.Model : null, gpuVendor: vendor, gpuLuid: luid);
                        var accepted = SelectLibreReadings(extra, ref request);
                        if (accepted.Count > 0)
                        {
                            snapshot.Sensors = new List<SensorReading>(snapshot.Sensors);
                            snapshot.Sensors.AddRange(accepted);
                            if (accepted.Any(r => r.IsLuidBound))
                                snapshot.LibreGpuSampleAt = libre.GpuSampleAt;
                            hasLibre = true;
                        }
                        else
                            nextLibre = now + 5;
                    }
                    catch (IOException)
                    {
                        nextLibre = now + 15;
                    }
            }
            else if (needsLibre && !hasProtectedCpu && now >= nextLibre)
            {
                try
                {
                    var extra = libreCpu.Read(cpuModel, cpuPackages);
                    if (extra != null)
                    {
                        snapshot.Sensors = new List<SensorReading>(snapshot.Sensors);
                        snapshot.Sensors.Add(extra);
                        hasLibre = true;
                    }
                    else
                    {
                        libreCpu.Dispose();
                        nextLibre = now + 30;
                    }
                }
                catch (IOException)
                {
                    libreCpu.Dispose();
                    nextLibre = now + 30;
                }
            }
            else if (!needsLibre && libreCpu != null)
            {
                libreCpu.Dispose();
                nextLibre = 0;
            }
            request.CpuThermal =
                dashboard
                && !ambiguous
                && amdCpu
                && !snapshot.Sensors.Any(r => r.Metric == SensorMetric.CpuTemperature && r.HasValidValue);
            bool tryNvidia =
                vendor == 0x10de
                || (
                    vendor == 0
                    && (
                        amd == null
                        || luid != null
                        || (
                            request.Model != null
                            && request.Model.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase)
                        )
                    )
                );
            if (dashboard && !tryNvidia && vendor == 0 && luid == null && request.Model == null)
                snapshot.GpuDiagnostic = "Windows has not identified the dashboard GPU.";
            ISensorSource target = vendor == 0x1002 ? amd : (tryNvidia ? defaultDriver : null);
            var nvidia = target as NvidiaSensorSource;
            if (dashboard && nvidia != null && request.ModelAmbiguous && luid != null)
                request.Missing = GpuFields.All;
            if (
                driver != target
                || !String.Equals(lastIdentity, luid ?? selected, StringComparison.OrdinalIgnoreCase)
            )
            {
                if (driver != null)
                    driver.Dispose();
                driver = target;
                driverActive = false;
                nextDriver = 0;
                lastIdentity = luid ?? selected;
            }
            List<SensorReading> supplemental = null;
            if (
                driver != null
                && (request.Missing != GpuFields.None || (request.CpuThermal && driver == amd))
            )
            {
                supplemental = TryRead(driver, request, now, ref nextDriver);
                driverActive = supplemental != null;
            }
            else if (driverActive)
            {
                driver.Dispose();
                driverActive = false;
            }
            if (dashboard && nvidia != null)
            {
                if (request.Missing == GpuFields.None && request.ModelAmbiguous)
                    snapshot.GpuDiagnostic =
                        "NVIDIA telemetry needs a Windows adapter identifier for this GPU.";
                else if (request.Missing != GpuFields.None)
                    snapshot.GpuDiagnostic = nvidia.Diagnostic;
            }
            bool hasDriver = false;
            var driverProviders = new List<string>();
            if (supplemental != null && supplemental.Count > 0)
            {
                var matched = supplemental.Where(request.AcceptsReading).ToList();
                GpuFields missing = request.Missing;
                bool replaceMemory = false;
                if (
                    driver is NvidiaSensorSource
                    && (missing & MemoryFields) != 0
                    && (missing & MemoryFields) != MemoryFields
                )
                {
                    // Used and free values must come from one query so their sum is the dedicated capacity.
                    replaceMemory =
                        matched.Any(r => r.Metric == SensorMetric.GpuMemoryAllocated)
                        && matched.Any(r => r.Metric == SensorMetric.GpuMemoryAvailable);
                    if (replaceMemory)
                        missing |= MemoryFields;
                }
                var accepted = matched
                    .Where(r =>
                        (request.CpuThermal && r.Metric == SensorMetric.CpuTemperature)
                        || (missing & GpuSensorRequest.Field(r.Metric)) != 0
                    )
                    .ToList();
                if (accepted.Count > 0)
                {
                    snapshot.Sensors = replaceMemory
                        ? snapshot
                            .Sensors.Where(r => (GpuSensorRequest.Field(r.Metric) & MemoryFields) == 0)
                            .ToList()
                        : new List<SensorReading>(snapshot.Sensors);
                    if (replaceMemory && hasShared)
                        hasShared = rows.Any(r =>
                            r.HasValidValue && (GpuSensorRequest.Field(r.Metric) & MemoryFields) == 0
                        );
                    snapshot.Sensors.AddRange(accepted);
                    hasDriver = true;
                    driverProviders.AddRange(accepted.Select(r => r.Provider ?? driver.Name).Distinct());
                }
            }
            bool hasWindows = false;
            if (dashboard && wddm != null && !String.IsNullOrEmpty(luid))
            {
                // Windows counters are bound directly to LUID, even on identical models.
                GpuFields missing = GpuFields.All;
                foreach (var r in snapshot.Sensors)
                    if (r.HasValidValue)
                        missing &= ~GpuSensorRequest.Field(r.Metric);
                var extra = wddm.Read(luid, selected, missing);
                if (extra.Count > 0)
                {
                    if (hasShared && !hasDriver && !hasPsu && !hasLibre)
                        snapshot.Sensors = new List<SensorReading>(snapshot.Sensors);
                    snapshot.Sensors.AddRange(extra);
                    hasWindows = true;
                }
            }
            else if (wddm != null)
                wddm.Dispose();
            var providers = new List<string>();
            if (hasShared)
                providers.Add(shared.Name);
            if (hasLibre)
                providers.Add("LibreHardwareMonitor");
            if (hasPsu)
                providers.Add(CorsairPsuSource.Provider);
            if (hasDriver)
                providers.AddRange(driverProviders);
            if (hasWindows)
                providers.Add(WddmSensorSource.Provider);
            snapshot.SensorStatus =
                providers.Count == 0
                    ? "Optional sensors unavailable"
                    : "Live sensors · " + String.Join(" + ", providers);
            if (
                needsLibre
                && !snapshot.Sensors.Any(r => r.Metric == SensorMetric.CpuTemperature && r.HasValidValue)
            )
                snapshot.SensorStatus += " · Independent CPU temperature unavailable";
            if (dashboard && corsairPsu != null && !hasPsu)
                snapshot.PsuDiagnostic = corsairPsu.Diagnostic;
        }

        public void Dispose()
        {
            if (shared != null)
                shared.Dispose();
            if (driver != null)
                driver.Dispose();
            if (wddm != null)
                wddm.Dispose();
            if (libreCpu != null)
                libreCpu.Dispose();
            driverActive = false;
        }
    }
}
