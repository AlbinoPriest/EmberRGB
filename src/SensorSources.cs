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
  internal int? GpuIndex;
  internal string GpuModel;
  internal bool IsGpuMetric {get{return Metric>=SensorMetric.GpuTemperature && Metric<=SensorMetric.GpuMemoryAvailable;}}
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

 [Flags]
 internal enum GpuFields { None=0, Temperature=1, GraphicsClock=2, MemoryClock=4, Power=8, All=15 }

 internal struct GpuSensorRequest {
  public GpuFields Missing;
  public string Model;
  public bool AcceptsModel(string model) {
   return !String.IsNullOrWhiteSpace(model) && (Model==null || String.Equals(Model,model,StringComparison.OrdinalIgnoreCase));
  }
  public static GpuFields Field(SensorMetric metric) {
   switch(metric) {
    case SensorMetric.GpuTemperature:return GpuFields.Temperature;
    case SensorMetric.GpuClock:return GpuFields.GraphicsClock;
    case SensorMetric.GpuMemoryClock:return GpuFields.MemoryClock;
    case SensorMetric.GpuPower:return GpuFields.Power;
    default:return GpuFields.None;
   }
  }
  // A model may have multiple sensor blocks for one HWiNFO GPU index. Only
  // a single matching physical index can feed the Windows-selected adapter.
  public static GpuSensorRequest Select(ref List<SensorReading> rows,string selected,bool ambiguous) {
   int? index=null;
   string model=selected;
   if(rows!=null){
    foreach(var row in rows){
     if(!row.GpuIndex.HasValue || (selected!=null && !String.Equals(selected,row.GpuModel,StringComparison.OrdinalIgnoreCase)))continue;
     if(index.HasValue && (index!=row.GpuIndex || !String.Equals(model,row.GpuModel,StringComparison.OrdinalIgnoreCase)))ambiguous=true;
     index=row.GpuIndex;
     model=row.GpuModel;
    }
    bool reject=ambiguous;
    Func<SensorReading,bool> keep=r=>!r.IsGpuMetric || (!reject && index.HasValue && r.GpuIndex==index &&
      String.Equals(r.GpuModel,model,StringComparison.OrdinalIgnoreCase));
    if(rows.Any(r=>!keep(r)))rows=rows.Where(keep).ToList();
   }
   var request=new GpuSensorRequest{Model=model,Missing=ambiguous?GpuFields.None:GpuFields.All};
   if(rows!=null)foreach(var row in rows)if(row.HasValidValue)request.Missing &= ~Field(row.Metric);
   return request;
  }
 }

 internal interface ISensorSource : IDisposable {
  string Name { get; }
  List<SensorReading> Read(GpuSensorRequest request);
 }

 internal sealed class HwInfoSource : ISensorSource {
  readonly HwInfoDecoder decoder = new HwInfoDecoder(MonitoringSampler.UsedSensor);
  public string Name { get { return "HWiNFO"; } }
  public List<SensorReading> Read(GpuSensorRequest request) { return HwInfoFeed.Read(decoder); }
  public void Dispose() {}

  internal static void IdentifyGpu(SensorReading row) {
   const string prefix="GPU [#";
   string sensor=row.Sensor;
   if(sensor==null || !sensor.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return;
   int end=sensor.IndexOf("]: ",prefix.Length,StringComparison.Ordinal),index;
   if(end<=prefix.Length || !Int32.TryParse(sensor.Substring(prefix.Length,end-prefix.Length),
    System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out index))return;
   string model=sensor.Substring(end+3).Split(':')[0].Trim();
   if(model.Length==0)return;
   row.GpuIndex=index;row.GpuModel=model;
  }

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
   if (reading.GpuIndex.HasValue) {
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

 // The shared feed preserves configured fan mappings. The driver only reads
 // missing fields for one unambiguously identified NVIDIA adapter.
 internal sealed class SensorSources : IDisposable {
  readonly ISensorSource shared, driver;
  double nextShared, nextDriver;
  bool driverActive;
  internal SensorSources(ISensorSource shared, ISensorSource driver) {
   this.shared = shared;
   this.driver = driver;
  }

  static List<SensorReading> TryRead(ISensorSource source, GpuSensorRequest request, double now, ref double retry) {
   if (now < retry) return null;
   try {
    var readings = source.Read(request);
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

  internal void Read(MonitorSnapshot snapshot, double now, bool dashboard,string selected=null,bool ambiguous=false) {
   var rows=TryRead(shared,new GpuSensorRequest{Missing=GpuFields.All},now,ref nextShared);
   var request=dashboard?GpuSensorRequest.Select(ref rows,selected,ambiguous):new GpuSensorRequest();
   bool hasShared=rows!=null && rows.Any(r=>r.Metric!=SensorMetric.Unknown && r.HasValidValue);
   List<SensorReading> supplemental=null;
   if(request.Missing!=GpuFields.None) {
    supplemental=TryRead(driver,request,now,ref nextDriver);
    driverActive=supplemental!=null;
   } else if(driverActive) {
    driver.Dispose();driverActive=false;
   }
   if(supplemental!=null) {
    snapshot.Sensors=hasShared?new List<SensorReading>(rows):new List<SensorReading>();
    snapshot.Sensors.AddRange(supplemental.Where(r=>r.HasValidValue && request.AcceptsModel(r.Sensor) &&
      (request.Missing & GpuSensorRequest.Field(r.Metric))!=0));
   } else if(hasShared) snapshot.Sensors=rows;
   bool hasDriver=supplemental!=null && snapshot.Sensors.Count>(hasShared?rows.Count:0);
   string provider=hasShared?(hasDriver?shared.Name+" + "+driver.Name:shared.Name):hasDriver?driver.Name:null;
   snapshot.SensorStatus=provider==null?"Optional sensors unavailable":"Live sensors · "+provider;
  }
  public void Dispose() { shared.Dispose(); driver.Dispose(); driverActive = false; }
 }
}
