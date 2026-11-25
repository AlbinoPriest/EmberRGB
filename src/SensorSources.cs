using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmberRGB {
 public enum SensorMetric {
  Unknown, MemoryClock, Fan, CpuHeaderFan, CpuTemperature, CpuPower, CpuUtility,
  CoreClock, PerformanceCoreClock, EfficiencyCoreClock, EffectiveClock,
  GpuTemperature, GpuLoad, GpuClock, GpuHotspot, GpuMemoryClock, GpuPower,
  GpuMemoryAllocated, GpuMemoryAvailable, PsuOutput, PsuInput, EstimatedPsuInput, WaterIn, GpuFanRpm, ChassisGpuFan
 }

 public sealed class SensorReading {
  public string Key, Sensor, Label, Unit, Device, Provider;
  internal int? GpuIndex;
  internal string GpuModel;
  bool verifiedLuid;
  internal bool IsLuidBound { get { return verifiedLuid || Provider==WddmSensorSource.Provider; } set { verifiedLuid=value; } }
  internal bool IsGpuMetric {get{return (Metric>=SensorMetric.GpuTemperature && Metric<=SensorMetric.GpuMemoryAvailable) || Metric==SensorMetric.GpuFanRpm;}}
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
 internal enum GpuFields { None=0, Temperature=1, GraphicsClock=2, MemoryClock=4, Power=8, Hotspot=16, FanRpm=32, MemoryAllocated=64, MemoryAvailable=128, All=255 }

 internal struct GpuSensorRequest {
  public GpuFields Missing;
  public string Model, Luid;
  public bool CpuThermal,ModelAmbiguous;public int IntervalMs;
  public bool AcceptsModel(string model) {
   return !String.IsNullOrWhiteSpace(model) && (Model==null || String.Equals(Model,model,StringComparison.OrdinalIgnoreCase));
  }
  public bool AcceptsReading(SensorReading row) {
   if(!row.HasValidValue)return false;
   if(row.IsLuidBound)return Luid!=null && String.Equals(Luid,row.Device,StringComparison.OrdinalIgnoreCase);
   return !ModelAmbiguous && AcceptsModel(row.Sensor) &&
     (row.Device==null || String.Equals(Luid,row.Device,StringComparison.OrdinalIgnoreCase));
  }
  public static GpuFields Field(SensorMetric metric) {
   switch(metric) {
    case SensorMetric.GpuTemperature:return GpuFields.Temperature;
    case SensorMetric.GpuClock:return GpuFields.GraphicsClock;
    case SensorMetric.GpuMemoryClock:return GpuFields.MemoryClock;
    case SensorMetric.GpuPower:return GpuFields.Power;
    case SensorMetric.GpuFanRpm:return GpuFields.FanRpm;
    case SensorMetric.GpuHotspot:return GpuFields.Hotspot;
    case SensorMetric.GpuMemoryAllocated:return GpuFields.MemoryAllocated;
    case SensorMetric.GpuMemoryAvailable:return GpuFields.MemoryAvailable;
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
     if(!row.IsGpuMetric || !row.GpuIndex.HasValue || (selected!=null && !String.Equals(selected,row.GpuModel,StringComparison.OrdinalIgnoreCase)))continue;
     if(index.HasValue && (index!=row.GpuIndex || !String.Equals(model,row.GpuModel,StringComparison.OrdinalIgnoreCase)))ambiguous=true;
     index=row.GpuIndex;
     model=row.GpuModel;
    }
    bool reject=ambiguous;
    Func<SensorReading,bool> keep=r=>!r.IsGpuMetric || (!reject && index.HasValue && r.GpuIndex==index &&
      String.Equals(r.GpuModel,model,StringComparison.OrdinalIgnoreCase));
    if(rows.Any(r=>!keep(r)))rows=rows.Where(keep).ToList();
   }
   var request=new GpuSensorRequest{Model=selected??model,ModelAmbiguous=ambiguous,Missing=ambiguous?GpuFields.None:GpuFields.All};
   if(rows!=null)foreach(var row in rows)if(row.HasValidValue)request.Missing &= ~Field(row.Metric);
   return request;
  }
 }

 internal interface ISensorSource : IDisposable {
  string Name { get; }
  List<SensorReading> Read(GpuSensorRequest request);
 }

 internal sealed class HwInfoSource : ISensorSource {
  readonly HwInfoDecoder decoder = new HwInfoDecoder();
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
   if (unit == "RPM") {
    if (reading.GpuIndex.HasValue && label=="GPU Fan") return SensorMetric.GpuFanRpm;
    if(sensor.StartsWith("ASUS EC",StringComparison.OrdinalIgnoreCase) && (label=="GPU Fan" || label=="GPU Fan Speed"))return SensorMetric.ChassisGpuFan;
    bool cpuHeader=label=="CPU" && sensor.IndexOf("Nuvoton",StringComparison.OrdinalIgnoreCase)>=0;
    bool cpuTach=(label=="CPU Fan" || label=="CPU Fan Speed") && sensor.StartsWith("ASUS",StringComparison.OrdinalIgnoreCase);
    return cpuHeader || cpuTach ? SensorMetric.CpuHeaderFan : SensorMetric.Fan;
   }
   if (sensor.Equals("Memory Timings", StringComparison.OrdinalIgnoreCase) && label == "Memory Clock" && unit == "MHz")
    return SensorMetric.MemoryClock;
   if (sensor.StartsWith("CPU [#0]", StringComparison.OrdinalIgnoreCase)) {
    if ((label == "CPU Package" || (label=="CPU (Tctl/Tdie)" && sensor.IndexOf("AMD",StringComparison.OrdinalIgnoreCase)>=0)) && temperature) return SensorMetric.CpuTemperature;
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
    if ((label == "GPU Power" || label == "GPU Board Power" || label == "GPU Total Board Power") && unit == "W") return SensorMetric.GpuPower;
    if (label == "GPU Memory Allocated" && unit == "MB") return SensorMetric.GpuMemoryAllocated;
    if (label == "GPU Memory Available" && unit == "MB") return SensorMetric.GpuMemoryAvailable;
   }
   if (unit == "W") {
    if (label == "PSU Power Out") return SensorMetric.PsuOutput;
    if (label == "PSU Power In") return SensorMetric.PsuInput;
    if (label == "PSU Power In (est)") return SensorMetric.EstimatedPsuInput;
   }
   if (sensor.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase) &&
       label.Equals("Water In T Sensor", StringComparison.OrdinalIgnoreCase) && temperature)
    return SensorMetric.WaterIn;
   return SensorMetric.Unknown;
  }
 }

 // The shared feed preserves configured fan mappings. The driver only reads
 // missing fields for one unambiguously identified NVIDIA adapter.
 internal sealed class SensorSources : IDisposable {
  const GpuFields MemoryFields = GpuFields.MemoryAllocated | GpuFields.MemoryAvailable;
  readonly ISensorSource shared, defaultDriver, amd;
  readonly WddmSensorSource wddm;
  ISensorSource driver;
  string lastIdentity;
  double nextShared, nextDriver;
  bool driverActive;
  internal SensorSources(ISensorSource shared,ISensorSource driver,ISensorSource amd=null,WddmSensorSource wddm=null) {
   this.shared = shared;
   defaultDriver=driver;this.amd=amd;this.wddm=wddm;
  }

  static List<SensorReading> TryRead(ISensorSource source, GpuSensorRequest request, double now, ref double retry) {
   if (now < retry) return null;
   try {
    var readings = source.Read(request);
    if (readings.Count > 0 || source is AmdSensorSource) return readings;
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

  internal void Read(MonitorSnapshot snapshot,double now,bool dashboard,string selected=null,bool ambiguous=false,
   string luid=null,uint vendor=0,bool amdCpu=false,int intervalMs=1000) {
   var rows=TryRead(shared,new GpuSensorRequest{Missing=GpuFields.All},now,ref nextShared);
   var request=dashboard?GpuSensorRequest.Select(ref rows,selected,ambiguous):new GpuSensorRequest();
   request.Luid=luid;
   request.CpuThermal=dashboard && !ambiguous && amdCpu && (rows==null || !rows.Any(r=>r.Metric==SensorMetric.CpuTemperature && r.HasValidValue));
   request.IntervalMs=Math.Max(1000,Math.Min(5000,intervalMs));
   bool hasShared=rows!=null && rows.Any(r=>r.HasValidValue);
   if(hasShared)snapshot.Sensors=rows;
   bool tryNvidia=vendor==0x10de || (vendor==0 && (amd==null || luid!=null ||
     (request.Model!=null && request.Model.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase))));
   if(dashboard && !tryNvidia && vendor==0 && luid==null && request.Model==null)
    snapshot.GpuDiagnostic="Windows has not identified the dashboard GPU.";
   ISensorSource target=vendor==0x1002?amd:(tryNvidia?defaultDriver:null);
   var nvidia=target as NvidiaSensorSource;
   if(dashboard && nvidia!=null && request.ModelAmbiguous && luid!=null)request.Missing=GpuFields.All;
   if(driver!=target || !String.Equals(lastIdentity,luid??selected,StringComparison.OrdinalIgnoreCase)) {
    if(driver!=null)driver.Dispose();
    driver=target;driverActive=false;nextDriver=0;lastIdentity=luid??selected;
   }
   List<SensorReading> supplemental=null;
   if(driver!=null && (request.Missing!=GpuFields.None || (request.CpuThermal && driver==amd))) {
    supplemental=TryRead(driver,request,now,ref nextDriver);
    driverActive=supplemental!=null;
   } else if(driverActive){driver.Dispose();driverActive=false;}
   if(dashboard && nvidia!=null) {
    if(request.Missing==GpuFields.None && request.ModelAmbiguous) snapshot.GpuDiagnostic="NVIDIA telemetry needs a Windows adapter identifier for this GPU.";
    else if(request.Missing!=GpuFields.None) snapshot.GpuDiagnostic=nvidia.Diagnostic;
   }
   bool hasDriver=false;
   var driverProviders=new List<string>();
   if(supplemental!=null && supplemental.Count>0) {
    var matched=supplemental.Where(request.AcceptsReading).ToList();
    GpuFields missing=request.Missing;
    bool replaceMemory=false;
    if(driver is NvidiaSensorSource && (missing & MemoryFields)!=0 && (missing & MemoryFields)!=MemoryFields) {
     // Used and free values must come from one query so their sum is the dedicated capacity.
     replaceMemory=matched.Any(r=>r.Metric==SensorMetric.GpuMemoryAllocated) &&
       matched.Any(r=>r.Metric==SensorMetric.GpuMemoryAvailable);
     if(replaceMemory)missing|=MemoryFields;
    }
    var accepted=matched.Where(r=>(request.CpuThermal && r.Metric==SensorMetric.CpuTemperature) ||
      (missing & GpuSensorRequest.Field(r.Metric))!=0).ToList();
    if(accepted.Count>0){
     snapshot.Sensors=replaceMemory
      ? snapshot.Sensors.Where(r=>(GpuSensorRequest.Field(r.Metric) & MemoryFields)==0).ToList()
      : new List<SensorReading>(snapshot.Sensors);
     if(replaceMemory)hasShared=snapshot.Sensors.Any(r=>r.HasValidValue);
     snapshot.Sensors.AddRange(accepted);hasDriver=true;
     driverProviders.AddRange(accepted.Select(r=>r.Provider??driver.Name).Distinct());
    }
   }
   bool hasWindows=false;
   if(dashboard && wddm!=null && !String.IsNullOrEmpty(luid)){
    // Windows counters are bound directly to LUID, even on identical models.
    GpuFields missing=GpuFields.All;
    foreach(var r in snapshot.Sensors)if(r.HasValidValue)missing &= ~GpuSensorRequest.Field(r.Metric);
    var extra=wddm.Read(luid,selected,missing);
    if(extra.Count>0){
     if(hasShared && !hasDriver)snapshot.Sensors=new List<SensorReading>(snapshot.Sensors);
     snapshot.Sensors.AddRange(extra);hasWindows=true;
    }
   }else if(wddm!=null)wddm.Dispose();
   var providers=new List<string>();
   if(hasShared)providers.Add(shared.Name);
   if(hasDriver)providers.AddRange(driverProviders);
   if(hasWindows)providers.Add(WddmSensorSource.Provider);
   snapshot.SensorStatus=providers.Count==0?"Optional sensors unavailable":"Live sensors · "+String.Join(" + ",providers);
  }
  public void Dispose() { shared.Dispose();if(driver!=null)driver.Dispose();if(wddm!=null)wddm.Dispose();driverActive=false; }

 }
}
