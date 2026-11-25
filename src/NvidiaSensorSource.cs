using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB {
 // Read-only NVML queries against the DLL installed by the display driver.
 // Load the vendor-installed library from its standard protected location.
 internal sealed class NvidiaSensorSource : ISensorSource {
  const string Library = "nvml.dll";
  const CallingConvention Abi = CallingConvention.Cdecl;
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlInit_v2();
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlShutdown();
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetCount_v2(out uint count);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi, ExactSpelling=true, CharSet=CharSet.Ansi)]
  static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint degrees);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetClockInfo(IntPtr device, uint domain, out uint mhz);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);

  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
  [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
  IntPtr library;
  [StructLayout(LayoutKind.Sequential)] struct MemoryInfo { public ulong Total,Free,Used; }
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Library, CallingConvention=Abi)]
  static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out MemoryInfo info);
  bool initialized;
  IntPtr device;
  string model;
  public string Name { get { return "NVIDIA driver (NVML)"; } }

  bool Open() {
   if (initialized) return device != IntPtr.Zero;
   if(library==IntPtr.Zero) {
    string directory=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    string path=Path.Combine(directory,"NVIDIA Corporation","NVSMI","nvml.dll");
    library=LoadLibraryEx(path,IntPtr.Zero,0x00000100 | 0x00000800);
   }
   if (nvmlInit_v2() != 0) return false;
   initialized = true;
   uint count;
   var name = new StringBuilder(96);
   if (nvmlDeviceGetCount_v2(out count) != 0 || count != 1 ||
       nvmlDeviceGetHandleByIndex_v2(0, out device) != 0 ||
       nvmlDeviceGetName(device, name, (uint)name.Capacity) != 0) return false;
   model = name.ToString().Trim();
   return model.Length != 0;
  }

  void Add(List<SensorReading> rows, SensorMetric metric, string label, string unit, double value) {
   rows.Add(new SensorReading { Metric=metric, Provider=Name, Sensor=model, Label=label, Unit=unit, Value=value });
  }
  public List<SensorReading> Read(GpuSensorRequest request) {
   var rows = new List<SensorReading>();
   if (!Open() || !request.AcceptsModel(model)) return rows;
   uint value;
   if ((request.Missing & GpuFields.Temperature) != 0 && nvmlDeviceGetTemperature(device, 0, out value) == 0)
    Add(rows, SensorMetric.GpuTemperature, "GPU die temperature", "°C", value);
   if ((request.Missing & GpuFields.GraphicsClock) != 0 && nvmlDeviceGetClockInfo(device, 0, out value) == 0)
    Add(rows, SensorMetric.GpuClock, "Graphics domain clock", "MHz", value);
   if ((request.Missing & GpuFields.MemoryClock) != 0 && nvmlDeviceGetClockInfo(device, 2, out value) == 0)
    Add(rows, SensorMetric.GpuMemoryClock, "Memory domain clock", "MHz", value);
   if ((request.Missing & GpuFields.Power) != 0 && nvmlDeviceGetPowerUsage(device, out value) == 0)
    Add(rows, SensorMetric.GpuPower, "Device power", "W", value / 1000.0);
   MemoryInfo memory;
   if ((request.Missing & (GpuFields.MemoryAllocated | GpuFields.MemoryAvailable)) == (GpuFields.MemoryAllocated | GpuFields.MemoryAvailable) && nvmlDeviceGetMemoryInfo(device,out memory)==0 && memory.Total>0 && memory.Used<=memory.Total && memory.Free<=memory.Total) {
    if ((request.Missing & GpuFields.MemoryAllocated)!=0) Add(rows,SensorMetric.GpuMemoryAllocated,"Dedicated VRAM used","MB",memory.Used/1048576.0);
    if ((request.Missing & GpuFields.MemoryAvailable)!=0) Add(rows,SensorMetric.GpuMemoryAvailable,"Dedicated VRAM free","MB",memory.Free/1048576.0);
   }
   return rows;
  }
  public void Dispose() {
   try { if(initialized) nvmlShutdown(); }
   finally { initialized=false; device=IntPtr.Zero; model=null; if(library!=IntPtr.Zero){FreeLibrary(library);library=IntPtr.Zero;} }
  }
 }
}
