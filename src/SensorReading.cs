using System;

namespace EmberRGB
{
    public enum SensorMetric
    {
        Unknown,
        MemoryClock,
        Fan,
        CpuHeaderFan,
        CpuTemperature,
        CpuPower,
        CpuUtility,
        CoreClock,
        PerformanceCoreClock,
        EfficiencyCoreClock,
        EffectiveClock,
        GpuTemperature,
        GpuLoad,
        GpuClock,
        GpuHotspot,
        GpuMemoryClock,
        GpuPower,
        GpuMemoryAllocated,
        GpuMemoryAvailable,
        PsuOutput,
        PsuInput,
        EstimatedPsuInput,
        WaterIn,
        GpuFanRpm,
        ChassisGpuFan,
        ChassisCpuFan,
    }

    public sealed class SensorReading
    {
        public string Key,
            Sensor,
            Label,
            Unit,
            Device,
            Provider;
        internal int? GpuIndex;
        internal string GpuModel;
        internal const string WddmProvider = "Windows display driver (WDDM)";
        bool verifiedLuid;
        internal bool IsLuidBound
        {
            get { return verifiedLuid || Provider == WddmProvider; }
            set { verifiedLuid = value; }
        }
        internal bool IsGpuMetric
        {
            get
            {
                return (Metric >= SensorMetric.GpuTemperature && Metric <= SensorMetric.GpuMemoryAvailable)
                    || Metric == SensorMetric.GpuFanRpm;
            }
        }
        public SensorMetric Metric;
        public double Value;

        internal bool HasValidValue
        {
            get
            {
                if (Double.IsNaN(Value) || Double.IsInfinity(Value))
                    return false;
                if (Unit == "°C" || Unit == "C" || Unit == "℃")
                    return Value >= -273.15;
                return Value >= 0 && (Metric != SensorMetric.GpuLoad || Value <= 100);
            }
        }
    }
}
