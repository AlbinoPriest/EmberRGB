using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmberRGB {
 public enum SensorMetric {
  Unknown, MemoryClock, Fan, CpuHeaderFan, CpuTemperature, CpuPower, CpuUtility,
  CoreClock, PerformanceCoreClock, EfficiencyCoreClock, EffectiveClock,
  GpuTemperature, GpuLoad, GpuClock, GpuHotspot, GpuMemoryClock, GpuPower,
  GpuMemoryAllocated, GpuMemoryAvailable, PsuOutput, PsuInput, EstimatedPsuInput, WaterIn
 }

 public sealed class SensorReading {
  public string Key, Sensor, Label, Unit, Device, Provider;
  public SensorMetric Metric;
  public double Value;

  internal bool HasValidValue {
   get {
    if (Double.IsNaN(Value) || Double.IsInfinity(Value)) return false;
    if (Unit == "°C" || Unit == "C" || Unit == "℃") return Value >= -273.15;
    return Value >= 0 && (Metric != SensorMetric.GpuLoad || Value <= 100);
   }
  }
 }

 internal interface ISensorSource : IDisposable {
  string Name { get; }
  List<SensorReading> Read();
 }

 internal sealed class HwInfoSource : ISensorSource {
  readonly HwInfoDecoder decoder = new HwInfoDecoder(MonitoringSampler.UsedSensor);
  public string Name { get { return "HWiNFO"; } }
  public List<SensorReading> Read() { return HwInfoFeed.Read(decoder); }
  public void Dispose() {}

  internal static SensorMetric Classify(SensorReading reading) {
   string sensor = reading.Sensor ?? "", label = reading.Label ?? "", unit = reading.Unit;
   bool temperature = unit == "°C" || unit == "C" || unit == "℃";
   if (unit == "RPM")
    return label == "CPU" && sensor.IndexOf("Nuvoton", StringComparison.OrdinalIgnoreCase) >= 0
     ? SensorMetric.CpuHeaderFan : SensorMetric.Fan;
   if (sensor.Equals("Memory Timings", StringComparison.OrdinalIgnoreCase) && label == "Memory Clock" && unit == "MHz")
    return SensorMetric.MemoryClock;
   if (sensor.StartsWith("CPU [#0]", StringComparison.OrdinalIgnoreCase)) {
    if (label == "CPU Package" && temperature) return SensorMetric.CpuTemperature;
    if (label == "CPU Package Power" && unit == "W") return SensorMetric.CpuPower;
    if (label == "Total CPU Utility" && unit == "%") return SensorMetric.CpuUtility;
    if (unit == "MHz") {
     if (label == "Average Effective Clock") return SensorMetric.EffectiveClock;
     if (label.EndsWith(" Clock", StringComparison.Ordinal) && label.IndexOf("Effective", StringComparison.OrdinalIgnoreCase) < 0) {
      if (label.StartsWith("P-core ", StringComparison.Ordinal)) return SensorMetric.PerformanceCoreClock;
      if (label.StartsWith("E-core ", StringComparison.Ordinal)) return SensorMetric.EfficiencyCoreClock;
      if (label.StartsWith("Core ", StringComparison.Ordinal)) return SensorMetric.CoreClock;
     }
    }
   }
   if (sensor.StartsWith("GPU [#0]", StringComparison.OrdinalIgnoreCase)) {
    if (label == "GPU Temperature" && temperature) return SensorMetric.GpuTemperature;
    if (label == "GPU Hot Spot Temperature" && temperature) return SensorMetric.GpuHotspot;
    if (label == "GPU Core Load" && unit == "%") return SensorMetric.GpuLoad;
    if (label == "GPU Clock" && unit == "MHz") return SensorMetric.GpuClock;
    if (label == "GPU Memory Clock" && unit == "MHz") return SensorMetric.GpuMemoryClock;
    if (label == "GPU Power" && unit == "W") return SensorMetric.GpuPower;
    if (label == "GPU Memory Allocated" && unit == "MB") return SensorMetric.GpuMemoryAllocated;
    if (label == "GPU Memory Available" && unit == "MB") return SensorMetric.GpuMemoryAvailable;
   }
   if (unit == "W") {
    if (label == "PSU Power Out") return SensorMetric.PsuOutput;
    if (label == "PSU Power In") return SensorMetric.PsuInput;
    if (label == "PSU Power In (est)") return SensorMetric.EstimatedPsuInput;
   }
   if (sensor.StartsWith("ASUS EC:", StringComparison.OrdinalIgnoreCase) &&
       label.Equals("Water In T Sensor", StringComparison.OrdinalIgnoreCase) && temperature)
    return SensorMetric.WaterIn;
   return SensorMetric.Unknown;
  }
 }

 // The two providers are alternatives. The shared feed preserves existing fan
 // assignments, and NVML can supply readings on a clean system with an NVIDIA driver.
 internal sealed class SensorSources : IDisposable {
  readonly ISensorSource shared, driver;
  double nextShared, nextDriver;
  bool driverActive;
  internal SensorSources(ISensorSource shared, ISensorSource driver) {
   this.shared = shared;
   this.driver = driver;
  }

  static List<SensorReading> TryRead(ISensorSource source, double now, ref double retry) {
   if (now < retry) return null;
   try {
    var readings = source.Read();
    if (readings.Count > 0) return readings;
   } catch (IOException) {
   } catch (UnauthorizedAccessException) {
   } catch (DllNotFoundException) {
   } catch (EntryPointNotFoundException) {
   } catch (BadImageFormatException) {
   } catch (System.Security.SecurityException) {}
   source.Dispose();
   retry = now + 30;
   return null;
  }

  internal void Read(MonitorSnapshot snapshot, double now, bool dashboard) {
   var rows = TryRead(shared, now, ref nextShared);
   string provider = shared.Name;
   if (rows != null || !dashboard) {
    if (driverActive) { driver.Dispose(); driverActive = false; }
   } else {
    rows = TryRead(driver, now, ref nextDriver);
    driverActive = rows != null;
    provider = driver.Name;
   }
   if (rows != null) {
    snapshot.Sensors = rows;
    snapshot.SensorStatus = "Live sensors · " + provider;
   } else {
    snapshot.SensorStatus = "Optional sensors unavailable";
   }
  }
  public void Dispose() { shared.Dispose(); driver.Dispose(); driverActive = false; }
 }
}
