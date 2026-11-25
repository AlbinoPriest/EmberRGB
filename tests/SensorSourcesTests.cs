using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmberRGB;

internal static class SensorSourcesTests {
 sealed class Source : ISensorSource {
  public string Name {get;set;}
  public List<SensorReading> Rows=new List<SensorReading>();
  public bool Unavailable;
  public int Requests,Closed;
  public GpuSensorRequest LastRequest;
  public List<SensorReading> Read(GpuSensorRequest request){Requests++;LastRequest=request;if(Unavailable)throw new IOException("Fixture source disconnected");foreach(var row in Rows)HwInfoSource.IdentifyGpu(row);return Rows;}
  public void Dispose(){Closed++;}
 }

 static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
 static MonitorSnapshot Read(SensorSources sources,double now,bool dashboard,string selected=null,bool ambiguous=false){
  var sample=new MonitorSnapshot();sources.Read(sample,now,dashboard,selected,ambiguous);MonitoringSampler.FillSensors(sample,null,null);return sample;
 }

 static void CheckWddmTelemetry() {
  const string luid="0xfedcba98_0x76543210";
  uint high,low;
  Check(WddmSensorSource.TryLuid(luid,out high,out low) && high==0xfedcba98 && low==0x76543210,"WDDM physical LUID halves reversed");
  Check(!WddmSensorSource.TryLuid("GPU 0",out high,out low),"Unverified adapter index accepted as a LUID");
  var rows=new List<SensorReading>();
  WddmSensorSource.AddAdapterRows(rows,"AMD Radeon",luid,GpuFields.All,461,1800000000,0,5100);
  Check(rows.Count==3 && rows.All(r=>r.Device==luid && r.Provider==WddmSensorSource.Provider),"WDDM device attribution");
  Check(rows.Single(r=>r.Metric==SensorMetric.GpuTemperature).Value==46.1 &&
        rows.Single(r=>r.Metric==SensorMetric.GpuMemoryClock).Value==1800 &&
        rows.Single(r=>r.Metric==SensorMetric.GpuFanRpm).Value==0,"WDDM units and stopped fan");
  rows.Clear();
  WddmSensorSource.AddAdapterRows(rows,"AMD Radeon",luid,GpuFields.All,0,0,0,0);
  Check(rows.Count==0,"Unsupported zero-filled driver data produced sensor readings");
  WddmSensorSource.AddAdapterRows(rows,"AMD Radeon",luid,GpuFields.Temperature,451,1800000000,2000,5100);
  Check(rows.Count==1 && rows[0].Metric==SensorMetric.GpuTemperature,"WDDM replaced another provider's readings");
 }

 static void Main(){
  CheckWddmTelemetry();
  var shared=new Source{Name="HWiNFO",Unavailable=true};
  var driver=new Source{Name="Fixture driver"};
  driver.Rows.Add(new SensorReading{Provider=driver.Name,Sensor="NVIDIA test GPU",Metric=SensorMetric.GpuClock,Label="driver-local caption",Unit="MHz",Value=0});
  using(var sources=new SensorSources(shared,driver)){
   var sample=Read(sources,0,true);
   Check(sample.GpuClock==0 && sample.GpuName=="NVIDIA test GPU" && sample.SensorStatus.Contains(driver.Name),"Normalized driver data, model, source or measured zero lost");
   Check(!sample.GpuHotspot.HasValue && !sample.CpuClock.HasValue,"Missing sensors became readings");
   Check(Read(sources,1,true).GpuClock==0 && shared.Requests==1,"Missing shared-memory feed repeatedly probed");
   var settings=Read(sources,2,false);
   Check(!settings.GpuClock.HasValue && driver.Requests==2 && driver.Closed==1,"Sensor selection kept polling the GPU driver");
   shared.Unavailable=false;
   shared.Rows.Add(new SensorReading{Provider=shared.Name,Sensor="GPU [#0]: Previously configured GPU",Metric=SensorMetric.GpuClock,Label="GPU Clock",Unit="MHz",Value=700});
   sample=Read(sources,31,true);
   Check(sample.GpuClock==700 && sample.GpuName=="Previously configured GPU" && (driver.LastRequest.Missing & GpuFields.GraphicsClock)==0 && !driver.LastRequest.AcceptsModel("NVIDIA test GPU"),"Existing shared clock was reread or different GPU accepted");
   shared.Unavailable=true;driver.Unavailable=true;
   sample=Read(sources,32,true);
   Check(!sample.GpuClock.HasValue && sample.SensorStatus.Contains("unavailable"),"Failed sources retained previous metrics");
   driver.Unavailable=false;
   Check(!Read(sources,33,true).GpuClock.HasValue && Read(sources,63,true).GpuClock==0,"Source reopen cooldown or recovery failed");
  }
  var partial=new Source{Name="HWiNFO"};
  partial.Rows.Add(new SensorReading{Provider=partial.Name,Sensor="Board",Metric=SensorMetric.WaterIn,Label="Water in",Unit="°C",Value=30});
  using(var sources=new SensorSources(partial,driver)){
   var sample=Read(sources,0,true);
   Check(sample.GpuClock==0 && sample.CoolantTemperature==30 && sample.SensorStatus.Contains("+"),"CPU/board-only feed suppressed the driver");
   partial.Rows.Add(new SensorReading{Provider=partial.Name,Sensor="GPU [#0]: NVIDIA test GPU",Metric=SensorMetric.GpuClock,Unit="MHz",Value=-1});
   partial.Rows.Add(new SensorReading{Provider=partial.Name,Sensor="GPU [#0]: NVIDIA test GPU",Metric=SensorMetric.GpuPower,Unit="W",Value=0});
   sample=Read(sources,1,true);
   Check(sample.GpuPower==0 && sample.GpuClock==0 && (driver.LastRequest.Missing & GpuFields.Power)==0 &&
    (driver.LastRequest.Missing & GpuFields.GraphicsClock)!=0 && driver.LastRequest.AcceptsModel("NVIDIA test GPU"),"Invalid reading blocked fallback or valid zero was polled again");
   partial.Rows.Add(new SensorReading{Provider=partial.Name,Sensor="GPU [#0]: Other GPU",Metric=SensorMetric.GpuTemperature,Unit="°C",Value=33});
   int count=driver.Requests;
   sample=Read(sources,2,true);
   Check(!sample.GpuClock.HasValue && driver.Requests==count,"Mixed GPU identities received supplemental readings");
  }
  var hybrid=new Source{Name="HWiNFO"};
  hybrid.Rows.Add(new SensorReading{Provider=hybrid.Name,Sensor="GPU [#0]: Integrated",Label="GPU Power",Unit="W",Value=9});
  hybrid.Rows.Add(new SensorReading{Provider=hybrid.Name,Sensor="GPU [#1]: NVIDIA test GPU",Label="GPU Power",Unit="W",Value=45});
  foreach(var row in hybrid.Rows){HwInfoSource.IdentifyGpu(row);row.Metric=HwInfoSource.Classify(row);}
  using(var sources=new SensorSources(hybrid,driver)){
   var sample=Read(sources,0,true,"NVIDIA test GPU");
   Check(sample.GpuPower==45 && sample.GpuClock==0 && sample.GpuName=="NVIDIA test GPU","Secondary adapter telemetry was lost or paired with integrated power");
   sample=Read(sources,1,true,"NVIDIA test GPU",true);
   Check(!sample.GpuClock.HasValue && !sample.GpuPower.HasValue,"Duplicate Windows adapter models allowed ambiguous deep telemetry");
   hybrid.Rows[0].Sensor="GPU [#0]: NVIDIA test GPU";
   sample=Read(sources,2,true,"NVIDIA test GPU");
   Check(!sample.GpuPower.HasValue && !sample.GpuClock.HasValue,"Different shared GPU indices with identical model were merged");
  }
  var mixed=new MonitorSnapshot();
  mixed.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Temperature",Unit="°F",Value=78});
  mixed.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Core Load",Unit="%",Value=101});
  mixed.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Clock",Unit="MHz",Value=Double.NaN});
  mixed.Sensors.Add(new SensorReading{Sensor="Corsair",Device="A",Label="PSU Power Out",Unit="W",Value=0});
  mixed.Sensors.Add(new SensorReading{Sensor="Corsair",Device="B",Label="PSU Power In",Unit="W",Value=555});
  MonitoringSampler.FillSensors(mixed,null,null);
  Check(!mixed.GpuTemperature.HasValue && !mixed.GpuClock.HasValue && !mixed.Gpu.HasValue,"Wrong units or invalid telemetry leaked into dashboard");
  Check(mixed.PsuPowerOut==0 && !mixed.PsuPowerIn.HasValue,"Same-model PSUs were cross-paired");
  Console.WriteLine("PASS: normalized native metric, zero and missing values, provider recovery/backoff, preferences demand, single owner, unit and device checks.");
 }
}
