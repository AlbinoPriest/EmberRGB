using System;
using System.Collections.Generic;
using System.IO;
using EmberRGB;

internal static class SensorSourcesTests {
 sealed class Source : ISensorSource {
  public string Name {get;set;}
  public List<SensorReading> Rows=new List<SensorReading>();
  public bool Unavailable;
  public int Requests,Closed;
  public List<SensorReading> Read(){Requests++;if(Unavailable)throw new IOException("Fixture source disconnected");return Rows;}
  public void Dispose(){Closed++;}
 }

 static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
 static MonitorSnapshot Read(SensorSources sources,double now,bool dashboard){
  var sample=new MonitorSnapshot();sources.Read(sample,now,dashboard);MonitoringSampler.FillSensors(sample,null,null);return sample;
 }

 static void Main(){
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
   shared.Rows.Add(new SensorReading{Sensor="GPU [#0]: Previously configured GPU",Label="GPU Clock",Unit="MHz",Value=700});
   sample=Read(sources,31,true);
   Check(sample.GpuClock==700 && sample.GpuName=="Previously configured GPU" && driver.Requests==2,"Recovered shared provider polled both sensor engines");
   shared.Unavailable=true;driver.Unavailable=true;
   sample=Read(sources,32,true);
   Check(!sample.GpuClock.HasValue && sample.SensorStatus.Contains("unavailable"),"Failed sources retained previous metrics");
   driver.Unavailable=false;
   Check(!Read(sources,33,true).GpuClock.HasValue && Read(sources,63,true).GpuClock==0,"Source reopen cooldown or recovery failed");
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
