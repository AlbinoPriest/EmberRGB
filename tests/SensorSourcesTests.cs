using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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

 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);

 static void CheckNativeNvidiaFixture(string path) {
  const string model="NVIDIA GeForce RTX 4080", luid="0x00000000_0x00000042";
  Func<string,IntPtr> load=name=>LoadLibraryEx(Path.GetFullPath(path),IntPtr.Zero,0x00000100 | 0x00000800);
  var shared=new Source{Name="HWiNFO",Unavailable=true};
  using(var driver=new NvidiaSensorSource(load))
  using(var sources=new SensorSources(shared,driver)) {
   var sample=new MonitorSnapshot();
   sources.Read(sample,0,true,model,true,luid,0x10de);
   MonitoringSampler.FillSensors(sample,null,null);
   Check(sample.GpuHotspot==92 && sample.GpuMemoryAllocated==8*1073741824L && sample.GpuMemoryTotal==16*1073741824L &&
    sample.Sensors.All(r=>r.IsLuidBound && r.Device==luid) && !sample.GpuPower.HasValue,
    "NVAPI must bind the second same-model GPU by Windows LUID and skip model-only NVML readings");
   Check(sample.GpuDiagnostic.Contains("matched by Windows adapter") && sample.GpuDiagnostic.Contains("ambiguous"),"NVIDIA diagnostics lost adapter selection");
  }
  using(var driver=new NvidiaSensorSource(load)){
   var rows=driver.Read(new GpuSensorRequest{Model=model,Luid=luid,Missing=GpuFields.Power});
   Check(rows.Count==1 && rows[0].Value==94.25 && rows[0].Metric==SensorMetric.GpuPower && !rows[0].IsLuidBound,
    "NVML did not marshal a real native power-field response or overstated identity");
  }
  using(var driver=new NvidiaSensorSource(load)){
   var rows=driver.Read(new GpuSensorRequest{Model=model,Luid="0x00000000_0x00000043",Missing=GpuFields.Hotspot|GpuFields.MemoryAllocated});
   Check(rows.Count==0 && driver.Diagnostic.Contains("no GPU matched"),"NVAPI accepted different LUIDs as the selected GPU");
  }
 }

 static void CheckWddmTelemetry() {
  const string luid="0xfedcba98_0x76543210";
  uint high,low;
  Check(WddmSensorSource.TryLuid(luid,out high,out low) && high==0xfedcba98 && low==0x76543210,"WDDM physical LUID halves reversed");
  Check(!WddmSensorSource.TryLuid("GPU 0",out high,out low),"Unverified adapter index accepted as a LUID");
  if(Environment.OSVersion.Platform==PlatformID.Win32NT){
   const string sys=@"C:\Windows\System32", root=sys+@"\DriverStore\FileRepository";
   const string package=root+@"\nv_dispi.inf_amd64_1234";
   Check(WddmSensorSource.DriverPackageNvml(sys,package+@"\nvldumdx.dll")==package+@"\nvml.dll" &&
    WddmSensorSource.DriverPackageNvml(sys,@"\SystemRoot\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_1234\nvldumdx.dll")==package+@"\nvml.dll" &&
    WddmSensorSource.DriverPackageNvml(sys,root+@"-external\nvldumdx.dll")==null &&
    WddmSensorSource.DriverPackageNvml(sys,package+@"\..\..\..\..\Temp\nvldumdx.dll")==null &&
    WddmSensorSource.DriverPackageNvml(sys,@"nvldumdx.dll")==null,"NVML protected driver package path");
  }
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

 static void CheckNvidiaTelemetry(){
  const string model="NVIDIA GeForce RTX 4080", luid="0x00000000_0x00000041";
  Check(NvidiaSensorSource.DecodeHotspot(model,19776)==77.25 &&
   !NvidiaSensorSource.DecodeHotspot(model,0).HasValue &&
   !NvidiaSensorSource.DecodeHotspot(model,-256).HasValue &&
   !NvidiaSensorSource.DecodeHotspot("NVIDIA GeForce RTX 5080",19776).HasValue,"NVAPI hotspot channel, scale, or unsupported data");
  var strict=new GpuSensorRequest{Model=model,Luid=luid,ModelAmbiguous=true};
  var verified=new SensorReading{Sensor=model,Device=luid,IsLuidBound=true,Value=75,Unit="°C"};
  Check(strict.AcceptsReading(verified),"Verified LUID was blocked by a duplicate GPU model");
  verified.IsLuidBound=false;
  Check(!strict.AcceptsReading(verified),"Duplicate GPU models accepted a model-only sensor");
  verified.IsLuidBound=true;verified.Device="0x00000000_0x00000042";
  Check(!strict.AcceptsReading(verified),"A different physical Windows adapter passed the identity check");
  var power=new NvidiaSensorSource.FieldValue{Field=185,Type=1,Value=123456};
  Check(NvidiaSensorSource.DecodePower(power)==123.456,"NVML field milliwatts conversion");
  power.Status=3;
  Check(!NvidiaSensorSource.DecodePower(power).HasValue,"Unsupported power field became a watt reading");
  Check(System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.ExtendedMemory))==80 &&
   Marshal.SizeOf(typeof(NvidiaSensorSource.LogicalGpu))==568 &&
   System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.FieldValue))==40 &&
   System.Runtime.InteropServices.Marshal.SizeOf(typeof(NvidiaSensorSource.ThermalSensors))==168,"NVIDIA driver ABI sizes");
  const ulong gib=1073741824;
  var request=new GpuSensorRequest{Model=model,Luid=luid,Missing=GpuFields.MemoryAvailable};
  var rows=new List<SensorReading>();
  Check(!NvidiaSensorSource.AddMemory(rows,request,model,"Fixture NVIDIA",16*gib,12*gib,5*gib) && rows.Count==0,
   "Inconsistent video-memory totals became readings");
  Check(NvidiaSensorSource.AddMemory(rows,request,model,"Fixture NVIDIA",16*gib,12*gib,4*gib) &&
   rows.All(row=>row.Sensor==model && row.Device==luid && row.Provider=="Fixture NVIDIA"),"NVIDIA metrics lost physical adapter identity");
  var sample=new MonitorSnapshot{Sensors=rows};
  MonitoringSampler.FillSensors(sample,null,null);
  Check(sample.GpuMemoryAllocated==4*gib && sample.GpuMemoryTotal==16*gib,"VRAM size or units changed between driver and dashboard");

  var shared=new Source{Name="HWiNFO",Unavailable=true};
  var driver=new Source{Name="Fixture NVIDIA",Rows=rows};
  using(var sources=new SensorSources(shared,driver)){
   sample=new MonitorSnapshot();
   sources.Read(sample,0,true,model,false,luid,0x10de);
   Check(driver.LastRequest.Luid==luid && sample.Sensors.Count==2,"Selected LUID was lost before reaching the driver");
   sample=new MonitorSnapshot();
   sources.Read(sample,1,true,model,false,"0x00000000_0x00000042",0x10de);
   Check(sample.Sensors.Count==0 && driver.Closed==1,"Telemetry from a different physical adapter was reused after switching");
  }
 }

 static void CheckLaptopTelemetry(){
  var wattsExcluded=AmdSensorSource.Decode("AMD Radeon Graphics",new ushort[]{1,2,8,14,27,32},
   new[]{1,2240,2,1600,8,52,14,0,27,72,32,65,23,80,0,0});
  var snapshot=new MonitorSnapshot{Sensors=wattsExcluded};
  MonitoringSampler.FillSensors(snapshot,null,null);
  Check(snapshot.GpuClock==2240 && snapshot.GpuMemoryClock==1600 && snapshot.GpuTemperature==52 && snapshot.GpuHotspot==72 &&
   snapshot.CpuTemperature==65 && snapshot.GpuFan==0 && !snapshot.GpuPower.HasValue && snapshot.CpuTemperatureSource.Contains("AMD"),"ADL supported channel, units, stopped fan and source");
  var invalid=AmdSensorSource.Decode("AMD",new ushort[]{1,8},new[]{1,-1,8,255,27,85,0,0});
  Check(invalid.Count==0,"Invalid and unadvertised AMD fields became readings");
  var adapters=new[]{new AmdSensorSource.Adapter{Index=4,Present=1,Vendor=0x1002,Bus=3,Name="AMD Radeon Graphics"},
   new AmdSensorSource.Adapter{Index=5,Exists=1,Vendor=0x1002,Bus=3,Name="AMD Radeon Graphics"}};
  Check(AmdSensorSource.Select(adapters,"AMD Radeon Graphics")==4,"Duplicate display indices on one physical PCI function");
  adapters[1].Bus=8;Check(!AmdSensorSource.Select(adapters,"AMD Radeon Graphics").HasValue,"Duplicate AMD model crossed adapters");
  var clock=new[]{new WindowsProcessorClock.Record{Number=0,Maximum=4800,Current=2800},new WindowsProcessorClock.Record{Number=1,Maximum=4800,Current=3100}};
  Check(WindowsProcessorClock.Highest(clock)==3100,"Windows clock unit or aggregation");
  clock[0].Current=0;Check(!WindowsProcessorClock.Highest(clock).HasValue,"Missing Windows clock converted to zero");
  Check(AsusNotebookFans.Supported("ROG Zephyrus G14 GA402RK_GA402RK") && !AsusNotebookFans.Supported("GA402RKA"),"ASUS model gate");
  Check(AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan,0x1001a)==2600 && AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.GpuFan,0x10000)==0 &&
   !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan,0).HasValue && !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuFan,0x1ffff).HasValue,"Firmware presence/scale/range");
  Check(AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuTemperature,0x1003b)==59 &&
   !AsusNotebookFans.Decode(AsusNotebookFans.Endpoint.CpuTemperature,0x100ff).HasValue,"CPU firmware temperature units or unsupported sentinel");
  var chassis=new SensorReading{Sensor="ASUS EC: GA402RK",Label="GPU Fan",Unit="RPM",Value=2400,Provider="HWiNFO"};
  chassis.Metric=HwInfoSource.Classify(chassis);
  var chassisSample=new MonitorSnapshot();chassisSample.Sensors.Add(chassis);
  MonitoringSampler.FillSensors(chassisSample,null,null);
  Check(chassisSample.GpuFanIsChassis && chassisSample.GpuFan==2400 && !chassis.IsGpuMetric,"Firmware tachometer incorrectly bound to a graphics adapter");
  var packet=AsusNotebookFans.StatusRequest(AsusNotebookFans.Endpoint.CpuTemperature);
  Check(BitConverter.ToUInt32(packet,0)==0x53545344 && BitConverter.ToUInt32(packet,4)==8 && BitConverter.ToUInt32(packet,8)==0x00120094 &&
   BitConverter.ToUInt32(packet,12)==0,"ASUS status command must stay read-only");
  Check(System.Runtime.InteropServices.Marshal.SizeOf(typeof(AmdSensorSource.Adapter))==1572 &&
   System.Runtime.InteropServices.Marshal.SizeOf(typeof(WindowsProcessorClock.Record))==24,"Driver ABI record sizes");
  bool rejected=false;try{AsusNotebookFans.StatusRequest((AsusNotebookFans.Endpoint)42);}catch(ArgumentOutOfRangeException){rejected=true;}
  Check(rejected,"Unexpected ASUS endpoint accepted");
  var ryzen=new SensorReading{Sensor="CPU [#0]: AMD Ryzen 9 6900HS: Enhanced",Label="CPU (Tctl/Tdie)",Unit="°C",Value=56};
  Check(HwInfoSource.Classify(ryzen)==SensorMetric.CpuTemperature,"Ryzen Tctl/Tdie mapping");
 }

 static void Main(string[] args){
  if(args.Length>0)CheckNativeNvidiaFixture(args[0]);
  CheckWddmTelemetry();
  CheckNvidiaTelemetry();
  CheckLaptopTelemetry();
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
