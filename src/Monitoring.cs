using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB {
 public sealed class SensorReading {public string Key,Sensor,Label,Unit;public double Value;}
 public static class HwInfoFeed {
  public static List<SensorReading> Read(){
   using(var map=MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2",MemoryMappedFileRights.Read))
   using(var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
    if(view.Capacity<44||view.ReadUInt32(0)!=0x53695748||view.ReadUInt32(4)!=2)throw new IOException("Unsupported HWiNFO shared-memory format.");
    long stamp=view.ReadInt64(12),now=(long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds;
    if(stamp>now+10||now-stamp>15)throw new IOException("HWiNFO sensor feed is stale.");
    uint so=view.ReadUInt32(20),ss=view.ReadUInt32(24),sn=view.ReadUInt32(28),ro=view.ReadUInt32(32),rs=view.ReadUInt32(36),rn=view.ReadUInt32(40);
    Validate(view.Capacity,so,ss,sn,ro,rs,rn);
    var sensors=new string[sn];var keys=new string[sn];
    for(int i=0;i<sn;i++){long p=so+(long)i*ss;sensors[i]=Text(view,p+8,128);keys[i]=view.ReadUInt32(p).ToString("X8")+":"+view.ReadUInt32(p+4).ToString("X8");}
    var readings=new List<SensorReading>();
    for(int i=0;i<rn;i++){long p=ro+(long)i*rs;uint sensor=view.ReadUInt32(p+4);if(sensor>=sn)throw new IOException("Invalid sensor index.");double value=view.ReadDouble(p+284);if(Double.IsNaN(value)||Double.IsInfinity(value))continue;readings.Add(new SensorReading{Key=keys[sensor]+":"+view.ReadUInt32(p+8).ToString("X8"),Sensor=sensors[sensor],Label=Text(view,p+12,128),Unit=Text(view,p+268,16),Value=value});}
    if(view.ReadInt64(12)!=stamp)throw new IOException("HWiNFO is updating its feed; waiting for a consistent sample.");
    return readings;
   }
  }
  public static void Validate(long capacity,uint so,uint ss,uint sn,uint ro,uint rs,uint rn){
   if(ss<264||ss>4096||rs<316||rs>4096||sn>1024||rn>16384||so<44||ro<44||(long)so+(long)ss*sn>capacity||(long)ro+(long)rs*rn>capacity||(long)so+(long)ss*sn>ro)throw new IOException("Invalid HWiNFO sensor table bounds.");
  }
  static string Text(MemoryMappedViewAccessor view,long position,int count){byte[] b=new byte[count];view.ReadArray(position,b,0,count);int end=Array.IndexOf(b,(byte)0);return Encoding.Default.GetString(b,0,end<0?count:end);}
 }
 public sealed class ProcessUsage {public string Name;public int Id;public double Cpu;public bool CpuKnown;public long Memory;}
 public sealed class DiskUsage {public string Name;public long Total,Free;}
 public sealed class MonitorSnapshot {
  public double? Cpu,Gpu,CpuTemperature,GpuTemperature,CpuClock,GpuClock,CpuFan,GpuFan;
  public ulong MemoryTotal,MemoryAvailable;public double? Download,Upload;
  public string CpuName="Processor",GpuName="Graphics",SensorStatus;
  public List<SensorReading> Sensors=new List<SensorReading>();public List<ProcessUsage> Processes=new List<ProcessUsage>();public List<DiskUsage> Disks=new List<DiskUsage>();
 }
 public sealed class MonitoringSampler {
  [StructLayout(LayoutKind.Sequential)] struct Memory {public uint Length,Load;public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,AvailableExtended;}
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  long lastIdle,lastTotal;double lastTime,lastProcessTime;readonly Stopwatch clock=Stopwatch.StartNew();
  readonly Dictionary<string,Tuple<long,long>> network=new Dictionary<string,Tuple<long,long>>();
  readonly Dictionary<int,Tuple<long,double>> processCpu=new Dictionary<int,Tuple<long,double>>();
  List<ProcessUsage> processes=new List<ProcessUsage>();List<DiskUsage> disks=new List<DiskUsage>();double lastDisk=-60;
  public MonitorSnapshot Read(string cpuFanKey=null,string gpuFanKey=null){
   double now=clock.Elapsed.TotalSeconds;var result=new MonitorSnapshot();
   long idle,kernel,user;if(GetSystemTimes(out idle,out kernel,out user)){long total=kernel+user;if(lastTotal>0&&total>lastTotal)result.Cpu=Clamp(100.0*(total-lastTotal-(idle-lastIdle))/(total-lastTotal));lastIdle=idle;lastTotal=total;}
   var memory=new Memory{Length=(uint)Marshal.SizeOf(typeof(Memory))};if(GlobalMemoryStatusEx(ref memory)){result.MemoryTotal=memory.TotalPhysical;result.MemoryAvailable=memory.AvailablePhysical;}
   try{result.Sensors=HwInfoFeed.Read();result.SensorStatus="Live sensors · HWiNFO";FillSensors(result,cpuFanKey,gpuFanKey);}catch(Exception){result.SensorStatus="Sensors unavailable · Check HWiNFO Shared Memory Support";}
   double received=0,sent=0;bool hasNetwork=false;var active=new HashSet<string>();
   try{foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces().Where(a=>a.OperationalStatus==OperationalStatus.Up&&(a.NetworkInterfaceType==NetworkInterfaceType.Ethernet||a.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)&&a.Description.IndexOf("virtual",StringComparison.OrdinalIgnoreCase)<0)){
    try{var stats=adapter.GetIPStatistics();Tuple<long,long> old;active.Add(adapter.Id);if(lastTime>0&&now>lastTime&&network.TryGetValue(adapter.Id,out old)&&stats.BytesReceived>=old.Item1&&stats.BytesSent>=old.Item2){received+=(stats.BytesReceived-old.Item1)/(now-lastTime);sent+=(stats.BytesSent-old.Item2)/(now-lastTime);hasNetwork=true;}network[adapter.Id]=Tuple.Create(stats.BytesReceived,stats.BytesSent);}catch{}
   }}catch{}foreach(var key in network.Keys.Where(k=>!active.Contains(k)).ToArray())network.Remove(key);lastTime=now;if(hasNetwork){result.Download=received;result.Upload=sent;}
   if(now-lastProcessTime>=3||processes.Count==0){processes=ReadProcesses(now);lastProcessTime=now;}result.Processes=processes;
   if(now-lastDisk>=30){var found=new List<DiskUsage>();foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){try{if(drive.IsReady)found.Add(new DiskUsage{Name=drive.Name,Total=drive.TotalSize,Free=drive.TotalFreeSpace});}catch{}}disks=found;lastDisk=now;}result.Disks=disks;
   return result;
  }
  List<ProcessUsage> ReadProcesses(double now){
   var result=new List<ProcessUsage>();var active=new HashSet<int>();
   foreach(var process in Process.GetProcesses())using(process){try{int id=process.Id;if(id==0)continue;long started=process.StartTime.Ticks;double cpu=process.TotalProcessorTime.TotalSeconds;Tuple<long,double> old;bool known=processCpu.TryGetValue(id,out old)&&old.Item1==started&&now>lastProcessTime;double usage=known?Clamp(100*(cpu-old.Item2)/(now-lastProcessTime)/Environment.ProcessorCount):0;processCpu[id]=Tuple.Create(started,cpu);active.Add(id);result.Add(new ProcessUsage{Name=process.ProcessName,Id=id,Cpu=usage,CpuKnown=known,Memory=process.WorkingSet64});}catch{}}
   foreach(int id in processCpu.Keys.Where(k=>!active.Contains(k)).ToArray())processCpu.Remove(id);return result;
  }
  public static double Clamp(double value){return Math.Max(0,Math.Min(100,value));}
  static double? Find(MonitorSnapshot s,Func<SensorReading,bool> predicate){var reading=s.Sensors.FirstOrDefault(predicate);return reading==null?(double?)null:reading.Value;}
  public static void FillSensors(MonitorSnapshot s,string cpuFanKey,string gpuFanKey){
   Func<SensorReading,bool> cpu=r=>r.Sensor.StartsWith("CPU [#0]",StringComparison.OrdinalIgnoreCase),gpu=r=>r.Sensor.StartsWith("GPU [#0]",StringComparison.OrdinalIgnoreCase);
   var c=s.Sensors.FirstOrDefault(cpu);var g=s.Sensors.FirstOrDefault(gpu);if(c!=null)s.CpuName=c.Sensor.Replace("CPU [#0]: ","").Split(':')[0];if(g!=null)s.GpuName=g.Sensor.Replace("GPU [#0]: ","").Split(':')[0];
   s.CpuTemperature=Find(s,r=>cpu(r)&&r.Label=="CPU Package"&&r.Unit.Contains("C"));s.GpuTemperature=Find(s,r=>gpu(r)&&r.Label=="GPU Temperature");s.Gpu=Find(s,r=>gpu(r)&&r.Label=="GPU Core Load");
   var clocks=s.Sensors.Where(r=>cpu(r)&&r.Label.EndsWith(" Clock")&&r.Unit=="MHz").Select(r=>r.Value).ToArray();if(clocks.Length>0)s.CpuClock=clocks.Average();
   s.GpuClock=Find(s,r=>gpu(r)&&r.Label=="GPU Clock"&&r.Unit=="MHz");
   s.CpuFan=String.IsNullOrEmpty(cpuFanKey)?Find(s,r=>r.Label=="CPU"&&r.Unit=="RPM"&&r.Sensor.IndexOf("Nuvoton",StringComparison.OrdinalIgnoreCase)>=0):Find(s,r=>r.Key==cpuFanKey&&r.Unit=="RPM");
   s.GpuFan=String.IsNullOrEmpty(gpuFanKey)?null:Find(s,r=>r.Key==gpuFanKey&&r.Unit=="RPM");
  }
 }
}
