using System;
using System.Linq;
using EmberRGB;

static class SensorMappingTests {
 static SensorReading Reading(string sensor,string label,string unit,double value){return new SensorReading{Sensor=sensor,Label=label,Unit=unit,Value=value};}
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 static int Main(){try{
  string cpu="CPU [#0]: Fixture",gpu="GPU [#0]: Fixture";var sample=new MonitorSnapshot();
  sample.Sensors.AddRange(new[]{Reading(cpu,"P-core 0 Clock","MHz",5300),Reading(cpu,"P-core 1 Clock","MHz",5400),Reading(cpu,"E-core 8 Clock","MHz",4200),Reading(cpu,"Bus Clock","MHz",100),Reading(cpu,"Ring/LLC Clock","MHz",4500),Reading(cpu,"P-core 0 T0 Effective Clock","MHz",300),Reading(cpu,"Average Effective Clock","MHz",350),Reading(cpu,"Total CPU Utility","%",12),Reading(cpu+": Enhanced","CPU Package Power","W",34),Reading(gpu,"GPU Power","W",29),Reading(gpu,"GPU Hot Spot Temperature","°C",43),Reading(gpu,"GPU Memory Clock","MHz",1400),Reading("Corsair RM1000i","PSU Power Out","W",160),Reading("Corsair RM1000i","PSU Power In (est)","W",178),Reading("ASUS EC: Fixture","Water In T Sensor","°C",25)});
  MonitoringSampler.FillSensors(sample,null,null);
  Check(sample.CpuClock==5400&&sample.CpuClockLabel=="Fastest P-core"&&sample.CpuAverageClock==(5300+5400+4200)/3.0&&sample.CpuEffectiveClock==350&&sample.CpuCoreClocks.Count==3,"Bus/ring/effective clocks contaminated physical core MHz");
  Check(sample.CpuEClock==4200&&sample.GpuHotspot==43&&sample.GpuMemoryClock==1400,"E-core/hotspot/memory-clock readings lost their verified units");Check(sample.CpuPower==34&&sample.GpuPower==29&&sample.PsuPowerOut==160&&sample.PsuPowerIn==178&&sample.PsuPowerInEstimated&&sample.CoolantTemperature==25,"Power or coolant mapping lost a verified sensor");
  Check(sample.Sensors.Where(r=>r.Label!="Bus Clock"&&r.Label!="Ring/LLC Clock"&&r.Label!="P-core 0 T0 Effective Clock").All(MonitoringSampler.UsedSensor),"The filtered decoder excludes required detail readings");
  Check(HwInfoSource.Classify(Reading("ASUS ROG MAXIMUS Z690 HERO (Nuvoton)","Water In T Sensor","°C",25))==SensorMetric.WaterIn,"ASUS board water sensor was not recognized");
  Check(!MonitoringSampler.UsedSensor(Reading("Unrelated controller","Water In T Sensor","°C",80)),"An unrelated temperature was mapped to coolant");
  sample.Sensors.Add(Reading("Unrelated PSU","PSU Power In","W",900));MonitoringSampler.FillSensors(sample,null,null);Check(sample.PsuPowerIn==178&&sample.PsuPowerInEstimated&&sample.PsuName=="Corsair RM1000i","Power input/output were paired across different PSUs");
  sample.Sensors.Add(Reading("Corsair RM1000i","PSU Power In","W",180));MonitoringSampler.FillSensors(sample,null,null);Check(sample.PsuPowerIn==180&&!sample.PsuPowerInEstimated,"Estimated PSU input displaced a direct reading");
  sample.Sensors.Clear();sample.Sensors.Add(Reading(cpu,"Core 0 Clock","MHz",4500));sample.Sensors.Add(Reading(cpu,"Core 1 Clock","MHz",-1));sample.Sensors.Add(Reading(cpu,"CPU Package Power","W",-1));MonitoringSampler.FillSensors(sample,null,null);
  Check(sample.CpuClock==4500&&sample.CpuClockLabel=="Fastest core"&&sample.CpuCoreClocks.Count==1&&!sample.CpuPower.HasValue&&!sample.PsuPowerOut.HasValue&&!sample.PsuPowerIn.HasValue&&!sample.CoolantTemperature.HasValue&&!sample.CpuEffectiveClock.HasValue,"Missing/invalid sources retained old values or invented power");
  sample.Sensors.Clear();sample.Sensors.Add(Reading(cpu,"P-core 0 Clock","MHz",4800));MonitoringSampler.FillSensors(sample,null,null);Check(sample.CpuClockLabel=="Fastest core"&&!sample.CpuEClock.HasValue,"A CPU with no E-core readings must show the generic core label");
  sample.Sensors.Clear();MonitoringSampler.FillSensors(sample,null,null);Check(!sample.CpuEClock.HasValue&&!sample.GpuHotspot.HasValue&&!sample.GpuMemoryClock.HasValue,"Missing new sensor readings retained stale values");Check(!sample.CpuClock.HasValue&&!sample.CpuAverageClock.HasValue,"Removed CPU clocks remained visible");
  try{var live=new MonitorSnapshot{Sensors=HwInfoFeed.Read()};MonitoringSampler.FillSensors(live,null,null);Console.WriteLine("Live read-only: "+live.CpuClockLabel+"="+live.CpuClock+" MHz; fastest E-core="+live.CpuEClock+" MHz; GPU memory clock="+live.GpuMemoryClock+" MHz; hotspot="+live.GpuHotspot+" °C; average core="+live.CpuAverageClock+" MHz; effective="+live.CpuEffectiveClock+" MHz; CPU="+live.CpuPower+" W; GPU="+live.GpuPower+" W; PSU output="+live.PsuPowerOut+" W; PSU input estimated="+live.PsuPowerIn+" W; coolant="+live.CoolantTemperature+" °C");}catch(System.IO.IOException e){Console.WriteLine("Live HWiNFO sample unavailable: "+e.Message);}
  Console.WriteLine("PASS: core-clock separation, selected decoder fields, power accounting, exact coolant source, missing/invalid sensors and read-only live mapping.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
