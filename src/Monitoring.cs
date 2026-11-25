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
  public static List<SensorReading> Read(HwInfoDecoder decoder=null){
   if(decoder==null)decoder=new HwInfoDecoder();
   using(var map=MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2",MemoryMappedFileRights.Read))
   using(var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
    if(view.Capacity<44||view.ReadUInt32(0)!=0x53695748||view.ReadUInt32(4)!=2)throw new IOException("Unsupported HWiNFO shared-memory format.");
    uint so=view.ReadUInt32(20),ss=view.ReadUInt32(24),sn=view.ReadUInt32(28),ro=view.ReadUInt32(32),rs=view.ReadUInt32(36),rn=view.ReadUInt32(40);Validate(view.Capacity,so,ss,sn,ro,rs,rn);
    int length=checked((int)Math.Max((long)so+(long)ss*sn,(long)ro+(long)rs*rn));long stamp=view.ReadInt64(12);byte[] data=decoder.Buffer(length);view.ReadArray(0,data,0,length);
    if(view.ReadInt64(12)!=stamp||BitConverter.ToInt64(data,12)!=stamp)throw new IOException("HWiNFO is updating its feed; waiting for a consistent sample.");
    return decoder.Decode(data,length,(long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
   }
  }
  public static void Validate(long capacity,uint so,uint ss,uint sn,uint ro,uint rs,uint rn){
   if(ss<264||ss>4096||rs<316||rs>4096||sn>1024||rn>16384||so<44||ro<44||(long)so+(long)ss*sn>capacity||(long)ro+(long)rs*rn>capacity||(long)so+(long)ss*sn>ro)throw new IOException("Invalid HWiNFO sensor table bounds.");
  }
 }
 // Cache only immutable table metadata. Values remain immutable per published
 // snapshot; every read still checks producer freshness, layout and identity.
 public sealed class HwInfoDecoder {
  readonly Func<SensorReading,bool> include;
  public HwInfoDecoder(Func<SensorReading,bool> include=null){this.include=include;}
  byte[] buffer,metadata;SensorReading[] descriptors;double[] values;List<SensorReading> published;uint sensorOffset,sensorStride,sensorCount,readingOffset,readingStride,readingCount;
  public byte[] Buffer(int length){if(buffer==null||buffer.Length!=length)buffer=new byte[length];return buffer;}
  static string Text(byte[] data,int position,int count){int end=Array.IndexOf(data,(byte)0,position,count);return Encoding.Default.GetString(data,position,end<0?count:end-position);}
  public List<SensorReading> Decode(byte[] data,int length,long now){
   if(data==null||length<44||length>data.Length||BitConverter.ToUInt32(data,0)!=0x53695748||BitConverter.ToUInt32(data,4)!=2)throw new IOException("Unsupported HWiNFO shared-memory format.");
   long stamp=BitConverter.ToInt64(data,12);if(stamp>now+10||now-stamp>15)throw new IOException("HWiNFO sensor feed is stale.");
   uint so=BitConverter.ToUInt32(data,20),ss=BitConverter.ToUInt32(data,24),sn=BitConverter.ToUInt32(data,28),ro=BitConverter.ToUInt32(data,32),rs=BitConverter.ToUInt32(data,36),rn=BitConverter.ToUInt32(data,40);HwInfoFeed.Validate(length,so,ss,sn,ro,rs,rn);
   bool same=metadata!=null&&so==sensorOffset&&ss==sensorStride&&sn==sensorCount&&ro==readingOffset&&rs==readingStride&&rn==readingCount;
   int cursor=0;if(same){for(int i=0;i<sn&&same;i++)for(int j=0;j<264;j++)if(data[(int)(so+i*ss)+j]!=metadata[cursor++]){same=false;break;}for(int i=0;i<rn&&same;i++)for(int j=0;j<284;j++)if(data[(int)(ro+i*rs)+j]!=metadata[cursor++]){same=false;break;}}
   if(!same){
    var names=new string[sn];var keys=new string[sn];for(int i=0;i<sn;i++){int p=(int)(so+i*ss);names[i]=Text(data,p+8,128);keys[i]=BitConverter.ToUInt32(data,p).ToString("X8")+":"+BitConverter.ToUInt32(data,p+4).ToString("X8");}
    var next=new SensorReading[rn];for(int i=0;i<rn;i++){int p=(int)(ro+i*rs);uint sensor=BitConverter.ToUInt32(data,p+4);if(sensor>=sn)throw new IOException("Invalid sensor index.");next[i]=new SensorReading{Key=keys[sensor]+":"+BitConverter.ToUInt32(data,p+8).ToString("X8"),Sensor=names[sensor],Label=Text(data,p+12,128),Unit=Text(data,p+268,16)};if(include!=null&&!include(next[i]))next[i]=null;}
    var copy=new byte[sn*264+rn*284];cursor=0;for(int i=0;i<sn;i++){System.Buffer.BlockCopy(data,(int)(so+i*ss),copy,cursor,264);cursor+=264;}for(int i=0;i<rn;i++){System.Buffer.BlockCopy(data,(int)(ro+i*rs),copy,cursor,284);cursor+=284;}
    descriptors=next;metadata=copy;sensorOffset=so;sensorStride=ss;sensorCount=sn;readingOffset=ro;readingStride=rs;readingCount=rn;values=new double[rn];published=null;
   }
   bool changed=published==null;for(int i=0;i<rn;i++)if(descriptors[i]!=null&&BitConverter.DoubleToInt64Bits(values[i])!=BitConverter.DoubleToInt64Bits(BitConverter.ToDouble(data,(int)(ro+i*rs)+284))){changed=true;break;}
   if(!changed)return published;
   var result=new List<SensorReading>((int)rn);for(int i=0;i<rn;i++){if(descriptors[i]==null)continue;double value=BitConverter.ToDouble(data,(int)(ro+i*rs)+284);values[i]=value;if(Double.IsNaN(value)||Double.IsInfinity(value))continue;var description=descriptors[i];result.Add(new SensorReading{Key=description.Key,Sensor=description.Sensor,Label=description.Label,Unit=description.Unit,Value=value});}published=result;return result;
  }
 }
 public sealed class ProcessUsage {public string Name;public int Id;public double Cpu;public bool CpuKnown;public long Memory;public double? Gpu,Download,Upload;public Dictionary<string,double> GpuEngines;}
 public sealed class DiskUsage {public string Name;public long Total,Free;}
 public sealed class MonitorSnapshot {
  public double? Cpu,Gpu,CpuTemperature,GpuTemperature,CpuClock,GpuClock,CpuFan,GpuFan;
  public double? CpuEClock,GpuHotspot,GpuMemoryClock,CpuAverageClock,CpuEffectiveClock,CpuUtility,CpuPower,GpuPower,PsuPowerOut,PsuPowerIn,CoolantTemperature;
  public double? MemoryDataRate,GpuMemoryAllocated,GpuMemoryTotal;public string MemoryDataRateSource;public List<MonitorLink> Links=new List<MonitorLink>();
  public string CpuClockLabel="Fastest core",PsuName,CoolantSource;public bool PsuPowerInEstimated;
  public List<SensorReading> CpuCoreClocks=new List<SensorReading>();
  public ulong MemoryTotal,MemoryAvailable;public double? Download,Upload;
  public string CpuName="Processor",GpuName="Graphics",SensorStatus,ProcessStatus;
  public List<AppUsage> Apps=new List<AppUsage>();
  public List<SensorReading> Sensors=new List<SensorReading>();public List<ProcessUsage> Processes=new List<ProcessUsage>();public List<DiskUsage> Disks=new List<DiskUsage>();
 }
 public sealed class MonitoringSampler : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct Memory {public uint Length,Load;public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,AvailableExtended;}
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  long lastIdle,lastTotal;double lastTime,lastProcessTime;readonly Stopwatch clock=Stopwatch.StartNew();readonly HwInfoDecoder sensorDecoder=new HwInfoDecoder(UsedSensor);
  readonly Dictionary<string,Tuple<long,long>> network=new Dictionary<string,Tuple<long,long>>();
  ProcessCounters counters;public ProcessNetworkClient Network;public string ProcessStatus;
  List<ProcessUsage> processes=new List<ProcessUsage>();List<AppUsage> apps=new List<AppUsage>();List<DiskUsage> disks=new List<DiskUsage>();double lastDisk=-60;
  public MonitorSnapshot Read(string cpuFanKey=null,string gpuFanKey=null){
   double now=clock.Elapsed.TotalSeconds;var result=new MonitorSnapshot();
   long idle,kernel,user;if(GetSystemTimes(out idle,out kernel,out user)){long total=kernel+user;if(lastTotal>0&&total>lastTotal)result.Cpu=Clamp(100.0*(total-lastTotal-(idle-lastIdle))/(total-lastTotal));lastIdle=idle;lastTotal=total;}
   var memory=new Memory{Length=(uint)Marshal.SizeOf(typeof(Memory))};if(GlobalMemoryStatusEx(ref memory)){result.MemoryTotal=memory.TotalPhysical;result.MemoryAvailable=memory.AvailablePhysical;}
   ReadSensorFeed(result,cpuFanKey,gpuFanKey);
   var configuration=MonitorMemoryConfiguration.Current;if(configuration.Ddr){var clockReading=result.Sensors.FirstOrDefault(r=>r.Sensor.Equals("Memory Timings",StringComparison.OrdinalIgnoreCase)&&r.Label=="Memory Clock"&&r.Unit=="MHz"&&r.Value>0);result.MemoryDataRate=clockReading!=null?(double?)(clockReading.Value*2):configuration.DataRate;result.MemoryDataRateSource=clockReading!=null?"Live DDR memory clock × 2, from HWiNFO":"Configured DDR transfer rate, reported by firmware";}
   double received=0,sent=0;bool hasNetwork=false;var active=new HashSet<string>();
   try{foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces().Where(a=>a.OperationalStatus==OperationalStatus.Up&&(a.NetworkInterfaceType==NetworkInterfaceType.Ethernet||a.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)&&a.Description.IndexOf("virtual",StringComparison.OrdinalIgnoreCase)<0)){
    try{var stats=adapter.GetIPStatistics();result.Links.Add(new MonitorLink{Name=adapter.Name,Type=adapter.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Wi-Fi":"Ethernet",BitsPerSecond=adapter.Speed});Tuple<long,long> old;active.Add(adapter.Id);if(lastTime>0&&now>lastTime&&network.TryGetValue(adapter.Id,out old)&&stats.BytesReceived>=old.Item1&&stats.BytesSent>=old.Item2){received+=(stats.BytesReceived-old.Item1)/(now-lastTime);sent+=(stats.BytesSent-old.Item2)/(now-lastTime);hasNetwork=true;}network[adapter.Id]=Tuple.Create(stats.BytesReceived,stats.BytesSent);}catch{}
   }}catch{}foreach(var key in network.Keys.Where(k=>!active.Contains(k)).ToArray())network.Remove(key);lastTime=now;if(hasNetwork){result.Download=received;result.Upload=sent;}
   if(now-lastProcessTime>=3||processes.Count==0){processes=ReadProcesses(now);apps=AppUsageGroups.Group(processes);lastProcessTime=now;}result.Processes=processes;result.Apps=apps;result.ProcessStatus=ProcessStatus;
   if(now-lastDisk>=30){var found=new List<DiskUsage>();foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){try{if(drive.IsReady)found.Add(new DiskUsage{Name=drive.Name,Total=drive.TotalSize,Free=drive.TotalFreeSpace});}catch{}}disks=found;lastDisk=now;}result.Disks=disks;
   return result;
  }
  public MonitorSnapshot ReadSensors(string cpuFanKey=null,string gpuFanKey=null){var result=new MonitorSnapshot();ReadSensorFeed(result,cpuFanKey,gpuFanKey);return result;}
  void ReadSensorFeed(MonitorSnapshot result,string cpuFanKey,string gpuFanKey){try{result.Sensors=HwInfoFeed.Read(sensorDecoder);result.SensorStatus="Live sensors · HWiNFO";FillSensors(result,cpuFanKey,gpuFanKey);}catch(Exception){result.SensorStatus="Sensors unavailable · Check HWiNFO Shared Memory Support";}}
  List<ProcessUsage> ReadProcesses(double now){
   try{if(counters==null)counters=new ProcessCounters();var result=counters.Read();var rates=Network==null?null:Network.Read();if(rates!=null)foreach(var process in result){NetworkRate rate;process.Download=rates.TryGetValue(process.Id,out rate)?rate.Download:0;process.Upload=rate==null?0:rate.Upload;}ProcessStatus=Network==null||!Network.Connected?"Enable app network details for traffic by app":Network.Status;return result;}
   catch(Exception e){if(counters!=null){counters.Dispose();counters=null;}ProcessStatus=e.Message;return new List<ProcessUsage>();}
  }
  public void Dispose(){if(counters!=null){counters.Dispose();counters=null;}}
  internal static bool UsedSensor(SensorReading r){return (r.Sensor.Equals("Memory Timings",StringComparison.OrdinalIgnoreCase)&&r.Label=="Memory Clock"&&r.Unit=="MHz")||r.Unit=="RPM"||(r.Sensor.StartsWith("CPU [#0]",StringComparison.OrdinalIgnoreCase)&&(r.Label=="CPU Package"||r.Label=="CPU Package Power"||r.Label=="Total CPU Utility"||(r.Unit=="MHz"&&(RegularCoreClock(r)||r.Label=="Average Effective Clock"))))||(r.Sensor.StartsWith("GPU [#0]",StringComparison.OrdinalIgnoreCase)&&(r.Label=="GPU Temperature"||r.Label=="GPU Core Load"||r.Label=="GPU Clock"||r.Label=="GPU Hot Spot Temperature"||r.Label=="GPU Memory Clock"||r.Label=="GPU Power"||r.Label=="GPU Memory Allocated"||r.Label=="GPU Memory Available"))||(r.Unit=="W"&&(r.Label=="PSU Power Out"||r.Label=="PSU Power In"||r.Label=="PSU Power In (est)"))||(r.Sensor.StartsWith("ASUS EC:",StringComparison.OrdinalIgnoreCase)&&r.Label.Equals("Water In T Sensor",StringComparison.OrdinalIgnoreCase)&&r.Unit.Contains("C"));}
  static bool RegularCoreClock(SensorReading r){return r.Unit=="MHz"&&r.Label.EndsWith(" Clock",StringComparison.Ordinal)&&r.Label.IndexOf("Effective",StringComparison.OrdinalIgnoreCase)<0&&(r.Label.StartsWith("P-core ",StringComparison.Ordinal)||r.Label.StartsWith("E-core ",StringComparison.Ordinal)||r.Label.StartsWith("Core ",StringComparison.Ordinal));}
  public static double Clamp(double value){return Math.Max(0,Math.Min(100,value));}
  static double? Find(MonitorSnapshot s,Func<SensorReading,bool> predicate){var reading=s.Sensors.FirstOrDefault(predicate);return reading==null?(double?)null:reading.Value;}
  public static void FillSensors(MonitorSnapshot s,string cpuFanKey,string gpuFanKey){
   Func<SensorReading,bool> cpu=r=>r.Sensor.StartsWith("CPU [#0]",StringComparison.OrdinalIgnoreCase),gpu=r=>r.Sensor.StartsWith("GPU [#0]",StringComparison.OrdinalIgnoreCase);
   var c=s.Sensors.FirstOrDefault(cpu);var g=s.Sensors.FirstOrDefault(gpu);if(c!=null)s.CpuName=c.Sensor.Replace("CPU [#0]: ","").Split(':')[0];if(g!=null)s.GpuName=g.Sensor.Replace("GPU [#0]: ","").Split(':')[0];
   s.CpuTemperature=Find(s,r=>cpu(r)&&r.Label=="CPU Package"&&r.Unit.Contains("C"));s.GpuTemperature=Find(s,r=>gpu(r)&&r.Label=="GPU Temperature");s.Gpu=Find(s,r=>gpu(r)&&r.Label=="GPU Core Load");
   // HWiNFO also exposes bus/ring clocks and per-thread effective clocks. Those
   // describe different quantities and must never be averaged into core MHz.
   s.CpuCoreClocks=s.Sensors.Where(r=>cpu(r)&&RegularCoreClock(r)&&r.Value>=0).ToList();var pClocks=s.CpuCoreClocks.Where(r=>r.Label.StartsWith("P-core ",StringComparison.Ordinal)).ToArray();
   var eClocks=s.CpuCoreClocks.Where(r=>r.Label.StartsWith("E-core ",StringComparison.Ordinal)).ToArray();s.CpuEClock=eClocks.Length>0?(double?)eClocks.Max(r=>r.Value):null;s.GpuHotspot=Find(s,r=>gpu(r)&&r.Label=="GPU Hot Spot Temperature"&&r.Unit.Contains("C")&&r.Value>=0);s.GpuMemoryClock=Find(s,r=>gpu(r)&&r.Label=="GPU Memory Clock"&&r.Unit=="MHz"&&r.Value>=0);
   s.CpuAverageClock=s.CpuCoreClocks.Count>0?(double?)s.CpuCoreClocks.Average(r=>r.Value):null;s.CpuClock=pClocks.Length>0?(double?)pClocks.Max(r=>r.Value):s.CpuCoreClocks.Count>0?(double?)s.CpuCoreClocks.Max(r=>r.Value):null;s.CpuClockLabel=pClocks.Length>0?"Fastest P-core":"Fastest core";
   s.CpuEffectiveClock=Find(s,r=>cpu(r)&&r.Label=="Average Effective Clock"&&r.Unit=="MHz"&&r.Value>=0);s.CpuUtility=Find(s,r=>cpu(r)&&r.Label=="Total CPU Utility"&&r.Unit=="%"&&r.Value>=0);
   s.CpuPower=Find(s,r=>cpu(r)&&r.Label=="CPU Package Power"&&r.Unit=="W"&&r.Value>=0);s.GpuPower=Find(s,r=>gpu(r)&&r.Label=="GPU Power"&&r.Unit=="W"&&r.Value>=0);
   var psuOut=s.Sensors.FirstOrDefault(r=>r.Label=="PSU Power Out"&&r.Unit=="W"&&r.Value>=0);var psuIn=s.Sensors.FirstOrDefault(r=>(psuOut==null||r.Sensor==psuOut.Sensor)&&r.Label=="PSU Power In"&&r.Unit=="W"&&r.Value>=0)??s.Sensors.FirstOrDefault(r=>(psuOut==null||r.Sensor==psuOut.Sensor)&&r.Label=="PSU Power In (est)"&&r.Unit=="W"&&r.Value>=0);s.PsuPowerOut=psuOut==null?(double?)null:psuOut.Value;s.PsuPowerIn=psuIn==null?(double?)null:psuIn.Value;s.PsuPowerInEstimated=psuIn!=null&&psuIn.Label=="PSU Power In (est)";s.PsuName=psuOut!=null?psuOut.Sensor:psuIn!=null?psuIn.Sensor:null;
   var coolant=s.Sensors.FirstOrDefault(r=>r.Sensor.StartsWith("ASUS EC:",StringComparison.OrdinalIgnoreCase)&&r.Label.Equals("Water In T Sensor",StringComparison.OrdinalIgnoreCase)&&r.Unit.Contains("C"));s.CoolantTemperature=coolant==null?(double?)null:coolant.Value;s.CoolantSource=coolant==null?null:coolant.Sensor+" · "+coolant.Label;
   s.GpuClock=Find(s,r=>gpu(r)&&r.Label=="GPU Clock"&&r.Unit=="MHz");
   var allocated=Find(s,r=>gpu(r)&&r.Label=="GPU Memory Allocated"&&r.Unit=="MB"&&r.Value>=0);var available=Find(s,r=>gpu(r)&&r.Label=="GPU Memory Available"&&r.Unit=="MB"&&r.Value>=0);s.GpuMemoryAllocated=allocated.HasValue?allocated.Value*1048576:(double?)null;s.GpuMemoryTotal=allocated.HasValue&&available.HasValue?(allocated.Value+available.Value)*1048576:(double?)null;
   s.CpuFan=String.IsNullOrEmpty(cpuFanKey)?Find(s,r=>r.Label=="CPU"&&r.Unit=="RPM"&&r.Sensor.IndexOf("Nuvoton",StringComparison.OrdinalIgnoreCase)>=0):Find(s,r=>r.Key==cpuFanKey&&r.Unit=="RPM");
   s.GpuFan=String.IsNullOrEmpty(gpuFanKey)?null:Find(s,r=>r.Key==gpuFanKey&&r.Unit=="RPM");
  }
 }
}
