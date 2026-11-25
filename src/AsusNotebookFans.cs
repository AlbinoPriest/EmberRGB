using System;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace EmberRGB {
 // Firmware tachometers exposed by ASUS System Control Interface on GA402RK.
 // Only the two DSTS (device status) properties are queried.
 internal sealed class AsusNotebookFans : IDisposable {
  const uint Cpu=0x00110013,Gpu=0x00110014;
  readonly Stopwatch clock=Stopwatch.StartNew();
  ManagementObject instance;
  long nextRead;
  double? cpu,gpu;
  bool previousCpu,previousGpu;
  internal static bool Supported(string model) {
   return !String.IsNullOrEmpty(model) && model.Split(' ','_','-','.',',','/').Contains("GA402RK",StringComparer.OrdinalIgnoreCase);
  }
  internal static double? Rpm(uint value) {
   uint ticks=value & 0xffff;
   if((value & 0x10000)==0 || ticks>120)return null;
   return ticks*100;
  }
  bool Connect() {
   if(instance!=null)return true;
   var options=new EnumerationOptions{ReturnImmediately=true,Timeout=TimeSpan.FromSeconds(2)};
   using(var query=new ManagementObjectSearcher(new ManagementScope(@"\\.\root\wmi"),
    new ObjectQuery("SELECT * FROM AsusAtkWmi_WMNB"),options))
   using(var rows=query.Get()){
    if(rows.Count!=1)return false;
    foreach(ManagementObject row in rows){instance=row;break;}
   }
   return instance!=null;
  }
  double? Read(uint endpoint) {
   using(var input=instance.GetMethodParameters("DSTS")){
    input["Device_ID"]=endpoint;
    using(var reply=instance.InvokeMethod("DSTS",input,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(2)})){
     if(reply==null)return null;
     foreach(var key in new[]{"device_status","result","ReturnValue"})
      foreach(PropertyData field in reply.Properties)
       if(String.Equals(field.Name,key,StringComparison.OrdinalIgnoreCase) && field.Value is uint){
        var rpm=Rpm((uint)field.Value);
        if(rpm.HasValue)return rpm;
       }
    }
   }
   return null;
  }
  public void Apply(MonitorSnapshot sample,string board,bool needCpu,bool needGpu) {
   if(!Supported(board) || (!needCpu && !needGpu)){Dispose();return;}
   long now=clock.ElapsedMilliseconds;
   if(needCpu!=previousCpu || needGpu!=previousGpu){nextRead=0;cpu=null;gpu=null;}
   previousCpu=needCpu;previousGpu=needGpu;
   if(now>=nextRead){
    cpu=null;gpu=null;
    try {if(Connect()){
     if(needCpu)cpu=Read(Cpu);
     if(needGpu)gpu=Read(Gpu);
    }} catch(ManagementException){Dispose();}catch(UnauthorizedAccessException){Dispose();}
      catch(COMException){Dispose();}catch(InvalidOperationException){Dispose();}
    nextRead=now+(cpu.HasValue || gpu.HasValue?3000:30000);
   }
   if(needCpu && cpu.HasValue){sample.CpuFan=cpu;sample.CpuFanSource="ASUS firmware · CPU fan tachometer (100 RPM increments)";}
   if(needGpu && gpu.HasValue){sample.GpuFan=gpu;sample.GpuFanSource="ASUS firmware · chassis GPU fan tachometer (100 RPM increments)";}
  }
  public void Dispose(){if(instance!=null){instance.Dispose();instance=null;}cpu=null;gpu=null;nextRead=0;}
 }
}
