using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB {
 // Read-only telemetry exported by the installed display driver.
 internal sealed class NvidiaSensorSource : ISensorSource {
  const string Nvml = "NVIDIA driver (NVML)", Nvapi = "NVIDIA driver (NVAPI)";
  const CallingConvention Abi = CallingConvention.Cdecl;
  const GpuFields MemoryFields = GpuFields.MemoryAllocated | GpuFields.MemoryAvailable;
  const GpuFields NvmlFields = GpuFields.Temperature | GpuFields.GraphicsClock | GpuFields.MemoryClock | GpuFields.Power | MemoryFields;
  const uint SearchDllDirectory = 0x00000100, SearchSystem32 = 0x00000800;
  const uint PowerAverage = 185, PowerInstant = 186;

  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
  [DllImport("kernel32.dll",ExactSpelling=true)] static extern bool FreeLibrary(IntPtr module);
  [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
  static extern IntPtr GetProcAddress(IntPtr module,string name);

  [UnmanagedFunctionPointer(Abi)] delegate int StatusCall();
  [UnmanagedFunctionPointer(Abi)] delegate int DeviceCount(out uint count);
  [UnmanagedFunctionPointer(Abi)] delegate int DeviceByIndex(uint index,out IntPtr device);
  [UnmanagedFunctionPointer(Abi,CharSet=CharSet.Ansi)] delegate int DeviceName(IntPtr device,StringBuilder name,uint length);
  [UnmanagedFunctionPointer(Abi)] delegate int DeviceValue(IntPtr device,uint kind,out uint value);
  [UnmanagedFunctionPointer(Abi)] delegate int DevicePower(IntPtr device,out uint milliwatts);
  [UnmanagedFunctionPointer(Abi)] delegate int DeviceMemory(IntPtr device,out MemoryInfo memory);
  [UnmanagedFunctionPointer(Abi)] delegate int DeviceField(IntPtr device,int count,ref FieldValue value);
  [UnmanagedFunctionPointer(Abi)] delegate IntPtr QueryInterface(uint id);
  [UnmanagedFunctionPointer(Abi)] delegate int PhysicalGpus([Out,MarshalAs(UnmanagedType.LPArray,SizeConst=64)] IntPtr[] devices,out int count);
  [UnmanagedFunctionPointer(Abi,CharSet=CharSet.Ansi)] delegate int PhysicalName(IntPtr device,StringBuilder name);
  [UnmanagedFunctionPointer(Abi)] delegate int AdapterId(IntPtr device,out OsAdapterId luid);
  [UnmanagedFunctionPointer(Abi)] delegate int PhysicalMemory(IntPtr device,ref ExtendedMemory memory);
  [UnmanagedFunctionPointer(Abi)] delegate int PhysicalThermal(IntPtr device,ref ThermalSensors thermal);

  [StructLayout(LayoutKind.Sequential)] struct OsAdapterId { public uint Low,High; }
  [StructLayout(LayoutKind.Sequential)] struct MemoryInfo { public ulong Total,Free,Used; }
  // NVIDIA nvapi_lite_common.h: NV_GPU_MEMORY_INFO_EX_V1; memory sizes are in bytes.
  [StructLayout(LayoutKind.Sequential,Pack=8)] internal struct ExtendedMemory {
   public uint Version;
   public ulong Dedicated,Available,System,Shared,CurrentAvailable,Evicted,Evictions,Promoted,Promotions;
  }
  [StructLayout(LayoutKind.Sequential)] internal struct FieldValue {
   public uint Field,Scope;
   public long Timestamp,Latency;
   public int Type,Status;
   public ulong Value;
  }
  [StructLayout(LayoutKind.Sequential)] internal struct ThermalSensors {
   public uint Version,Mask;
   [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)] public int[] Reserved;
   [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public int[] Temperatures;
  }

  IntPtr nvmlModule,nvapiModule,nvmlDevice,nvapiDevice;
  bool triedNvml,triedNvapi,nvmlInitialized,nvapiInitialized;
  string nvmlModel,nvapiModel,nvapiDriverModel;
  StatusCall nvmlShutdown,nvapiUnload;
  DeviceValue temperature,clock;
  DevicePower power;
  DeviceMemory memory;
  DeviceField field;
  PhysicalMemory extendedMemory;
  PhysicalThermal thermal;
  ThermalSensors thermalData;
  uint thermalMask,powerField;
  bool checkedThermal,checkedPower;
  public string Name { get { return "NVIDIA driver"; } }

  static T Bind<T>(IntPtr address) where T:class {
   return address==IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
  }
  static T Export<T>(IntPtr module,string name) where T:class { return Bind<T>(GetProcAddress(module,name)); }
  static uint Version<T>(uint version) { return (uint)Marshal.SizeOf(typeof(T)) | (version<<16); }

  bool OpenNvml(GpuSensorRequest request) {
   if(triedNvml)return nvmlDevice!=IntPtr.Zero;
   triedNvml=true;
   nvmlModule=LoadLibraryEx("nvml.dll",IntPtr.Zero,SearchSystem32);
   if(nvmlModule==IntPtr.Zero) {
    string programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    if(!Path.IsPathRooted(programFiles))return false;
    string path=Path.Combine(programFiles,"NVIDIA Corporation","NVSMI","nvml.dll");
    nvmlModule=LoadLibraryEx(path,IntPtr.Zero,SearchDllDirectory | SearchSystem32);
   }
   if(nvmlModule==IntPtr.Zero)return false;
   var initialize=Export<StatusCall>(nvmlModule,"nvmlInit_v2");
   nvmlShutdown=Export<StatusCall>(nvmlModule,"nvmlShutdown");
   var countDevices=Export<DeviceCount>(nvmlModule,"nvmlDeviceGetCount_v2");
   var getDevice=Export<DeviceByIndex>(nvmlModule,"nvmlDeviceGetHandleByIndex_v2");
   var getName=Export<DeviceName>(nvmlModule,"nvmlDeviceGetName");
   if(initialize==null || nvmlShutdown==null || countDevices==null || getDevice==null || getName==null || initialize()!=0)return false;
   nvmlInitialized=true;
   uint count;
   if(countDevices(out count)!=0 || count==0 || (request.Model==null && count!=1))return false;
   var name=new StringBuilder(96);
   IntPtr match=IntPtr.Zero;
   for(uint i=0;i<count;i++){
    IntPtr device;
    name.Length=0;
    if(getDevice(i,out device)!=0 || getName(device,name,(uint)name.Capacity)!=0)return false;
    string model=name.ToString().Trim();
    if(!request.AcceptsModel(model))continue;
    if(match!=IntPtr.Zero)return false;
    match=device;
    nvmlModel=request.Model??model;
   }
   if(match==IntPtr.Zero)return false;
   nvmlDevice=match;
   temperature=Export<DeviceValue>(nvmlModule,"nvmlDeviceGetTemperature");
   clock=Export<DeviceValue>(nvmlModule,"nvmlDeviceGetClockInfo");
   power=Export<DevicePower>(nvmlModule,"nvmlDeviceGetPowerUsage");
   field=Export<DeviceField>(nvmlModule,"nvmlDeviceGetFieldValues");
   memory=Export<DeviceMemory>(nvmlModule,"nvmlDeviceGetMemoryInfo");
   return true;
  }

  bool OpenNvapi(GpuSensorRequest request) {
   if(triedNvapi)return nvapiDevice!=IntPtr.Zero;
   triedNvapi=true;
   nvapiModule=LoadLibraryEx("nvapi64.dll",IntPtr.Zero,SearchSystem32);
   if(nvapiModule==IntPtr.Zero)return false;
   var query=Export<QueryInterface>(nvapiModule,"nvapi_QueryInterface");
   if(query==null)return false;
   // Public IDs from NVIDIA's nvapi_interface.h.
   var initialize=Bind<StatusCall>(query(0x0150e828));
   nvapiUnload=Bind<StatusCall>(query(0xd22bdd7e));
   var enumerate=Bind<PhysicalGpus>(query(0xe5ac921f));
   var getName=Bind<PhysicalName>(query(0xceee8e9f));
   var getLuid=Bind<AdapterId>(query(0x0ff07fde));
   if(initialize==null || nvapiUnload==null || enumerate==null || getName==null || initialize()!=0)return false;
   nvapiInitialized=true;
   var devices=new IntPtr[64];
   int count;
   if(enumerate(devices,out count)!=0 || count<1 || count>devices.Length)return false;
   uint high=0,low=0;
   bool useLuid=!String.IsNullOrEmpty(request.Luid);
   if(useLuid && (getLuid==null || !WddmSensorSource.TryLuid(request.Luid,out high,out low)))return false;
   if(!useLuid && request.Model==null && count!=1)return false;
   var name=new StringBuilder(64);
   IntPtr match=IntPtr.Zero;
   for(int i=0;i<count;i++){
    if(useLuid){
     OsAdapterId luid;
     if(getLuid(devices[i],out luid)!=0 || luid.High!=high || luid.Low!=low)continue;
    }
    name.Length=0;
    if(getName(devices[i],name)!=0)return false;
    string model=name.ToString().Trim();
    if(!model.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase))model="NVIDIA "+model;
    if(!useLuid && !request.AcceptsModel(model))continue;
    if(match!=IntPtr.Zero)return false;
    match=devices[i];
    nvapiModel=request.Model??model;
    nvapiDriverModel=model;
   }
   if(match==IntPtr.Zero)return false;
   nvapiDevice=match;
   extendedMemory=Bind<PhysicalMemory>(query(0xc0599498));
   // Thermal channel mapping follows LibreHardwareMonitor (MPL-2.0):
   // https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LibreHardwareMonitorLib/Hardware/Gpu/NvidiaGpu.cs
   // The driver-private thermal table has generation-specific channel meanings.
   // RTX 40-series drivers expose hotspot in slot 1, in signed 1/256 °C units.
   if(IsAdaGeForce(nvapiDriverModel))thermal=Bind<PhysicalThermal>(query(0x65fe3aad));
   return true;
  }

  static bool IsAdaGeForce(string model) {
   return model!=null && model.StartsWith("NVIDIA GeForce RTX 40",StringComparison.OrdinalIgnoreCase);
  }

  internal static double? DecodeHotspot(string model,int raw) {
   return IsAdaGeForce(model) && raw>0 && raw<=150*256 ? (double?)(raw/256.0) : null;
  }

  double? ReadHotspot() {
   if(thermal==null)return null;
   if(!checkedThermal) {
    checkedThermal=true;
    thermalData=new ThermalSensors{Version=Version<ThermalSensors>(2),Reserved=new int[8],Temperatures=new int[32]};
    // Select the mask size advertised by this driver before reading its table.
    for(int i=0;i<32;i++){
     uint bit=1u<<i;
     thermalData.Mask=bit;
     if(thermal(nvapiDevice,ref thermalData)!=0)break;
     thermalMask|=bit;
    }
   }
   if((thermalMask & 2)==0)return null;
   thermalData.Mask=thermalMask;
   thermalData.Temperatures[1]=0;
   return thermal(nvapiDevice,ref thermalData)==0 ? DecodeHotspot(nvapiDriverModel,thermalData.Temperatures[1]) : null;
  }

  internal static double? DecodePower(FieldValue value) {
   if(value.Status!=0 || (value.Type!=1 && value.Type!=2 && value.Type!=3))return null;
   ulong milliwatts=value.Type==3 ? value.Value : (uint)value.Value;
   return milliwatts<=5000000 ? (double?)(milliwatts/1000.0) : null;
  }

  double? ReadPower() {
   uint milliwatts;
   if(power!=null && power(nvmlDevice,out milliwatts)==0 && milliwatts<=5000000)return milliwatts/1000.0;
   if(field==null)return null;
   if(!checkedPower) {
    checkedPower=true;
    foreach(uint id in new[]{PowerAverage,PowerInstant}){
     var value=new FieldValue{Field=id};
     if(field(nvmlDevice,1,ref value)!=0)continue;
     var watts=DecodePower(value);
     if(watts.HasValue){powerField=id;return watts;}
    }
   }
   if(powerField==0)return null;
   var sample=new FieldValue{Field=powerField};
   return field(nvmlDevice,1,ref sample)==0 ? DecodePower(sample) : null;
  }

  static void Add(List<SensorReading> rows,GpuSensorRequest request,string model,string provider,SensorMetric metric,string label,string unit,double value) {
   rows.Add(new SensorReading{Metric=metric,Provider=provider,Sensor=model,Device=request.Luid,Label=label,Unit=unit,Value=value});
  }

  internal static bool AddMemory(List<SensorReading> rows,GpuSensorRequest request,string model,string provider,ulong total,ulong free,ulong used) {
   if(total==0 || free>total || used!=total-free)return false;
   Add(rows,request,model,provider,SensorMetric.GpuMemoryAllocated,"Dedicated VRAM used","MB",used/1048576.0);
   Add(rows,request,model,provider,SensorMetric.GpuMemoryAvailable,"Dedicated VRAM free","MB",free/1048576.0);
   return true;
  }

  public List<SensorReading> Read(GpuSensorRequest request) {
   var rows=new List<SensorReading>();
   bool needMemory=(request.Missing & MemoryFields)!=0;
   if((needMemory || (request.Missing & GpuFields.Hotspot)!=0) && OpenNvapi(request)) {
    if((request.Missing & GpuFields.Hotspot)!=0) {
     var hotspot=ReadHotspot();
     if(hotspot.HasValue)Add(rows,request,nvapiModel,Nvapi,SensorMetric.GpuHotspot,"GPU hotspot","°C",hotspot.Value);
    }
    if(needMemory && extendedMemory!=null) {
     var info=new ExtendedMemory{Version=Version<ExtendedMemory>(1)};
     if(extendedMemory(nvapiDevice,ref info)==0 && info.Available>0 && info.Available<=info.Dedicated && info.CurrentAvailable<=info.Dedicated &&
        AddMemory(rows,request,nvapiModel,Nvapi,info.Dedicated,info.CurrentAvailable,info.Dedicated-info.CurrentAvailable))needMemory=false;
    }
   }
   GpuFields remaining=needMemory ? request.Missing : request.Missing & ~MemoryFields;
   if((remaining & NvmlFields)==0 || !OpenNvml(request))return rows;
   uint value;
   if((remaining & GpuFields.Temperature)!=0 && temperature!=null && temperature(nvmlDevice,0,out value)==0 && value<=150)
    Add(rows,request,nvmlModel,Nvml,SensorMetric.GpuTemperature,"GPU die temperature","°C",value);
   if((remaining & GpuFields.GraphicsClock)!=0 && clock!=null && clock(nvmlDevice,0,out value)==0)
    Add(rows,request,nvmlModel,Nvml,SensorMetric.GpuClock,"Graphics domain clock","MHz",value);
   if((remaining & GpuFields.MemoryClock)!=0 && clock!=null && clock(nvmlDevice,2,out value)==0)
    Add(rows,request,nvmlModel,Nvml,SensorMetric.GpuMemoryClock,"Memory domain clock","MHz",value);
   if((remaining & GpuFields.Power)!=0) {
    var watts=ReadPower();
    if(watts.HasValue)Add(rows,request,nvmlModel,Nvml,SensorMetric.GpuPower,"Device power","W",watts.Value);
   }
   MemoryInfo vram;
   if(needMemory && memory!=null && memory(nvmlDevice,out vram)==0)AddMemory(rows,request,nvmlModel,Nvml,vram.Total,vram.Free,vram.Used);
   return rows;
  }

  public void Dispose() {
   if(nvmlInitialized)nvmlShutdown();
   if(nvapiInitialized)nvapiUnload();
   if(nvmlModule!=IntPtr.Zero)FreeLibrary(nvmlModule);
   if(nvapiModule!=IntPtr.Zero)FreeLibrary(nvapiModule);
   nvmlModule=nvapiModule=nvmlDevice=nvapiDevice=IntPtr.Zero;
   triedNvml=triedNvapi=nvmlInitialized=nvapiInitialized=checkedThermal=checkedPower=false;
   thermalMask=powerField=0;
  }
 }
}
