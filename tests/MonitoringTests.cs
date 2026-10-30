using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EmberRGB;
namespace EmberRGB {
 public sealed partial class App {
  public static void VerifyMonitoring(string preview,int seconds){
   var app=new App();app.settings=new Settings();using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(xaml);
   var previousContext=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(null);
   try{foreach(bool fail in new[]{false,true}){bool published=false;var task=app.DispatchMonitoringRead(()=>{if(fail)throw new IOException("Test sensor outage");return new MonitorSnapshot();},(value,error)=>{app.window.Dispatcher.VerifyAccess();if(fail!=(error!=null))throw new Exception("Sensor result/error was lost");published=true;});
    var frame=new DispatcherFrame();task.ContinueWith(t=>app.window.Dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)));Dispatcher.PushFrame(frame);task.GetAwaiter().GetResult();if(!published)throw new Exception("No monitoring result published");}
   }finally{SynchronizationContext.SetSynchronizationContext(previousContext);}
   app.ConfigureUx();app.ConfigureMouse();app.ConfigureAmbient();app.ConfigureMonitoring();app.MonitoringPage();
   if(app.monitorTimer.IsEnabled||app.MonitoringVisible)throw new Exception("Hidden monitoring must not run a timer.");
   var fixture=new MonitorSnapshot{Cpu=27,Gpu=12,CpuTemperature=43,GpuTemperature=31,CpuClock=4200,GpuClock=350,CpuFan=980,MemoryTotal=32UL*1024*1024*1024,MemoryAvailable=16UL*1024*1024*1024,Download=81920,Upload=10240,CpuName="Intel Core i7-13700K",GpuName="NVIDIA GeForce RTX 4080",SensorStatus="Fixture"};
   fixture.Disks.Add(new DiskUsage{Name="C:\\",Total=1000,Free=500});fixture.Processes.Add(new ProcessUsage{Name="First",Id=1,Cpu=5,CpuKnown=true,Memory=1024});fixture.Processes.Add(new ProcessUsage{Name="Second",Id=2,Cpu=1,CpuKnown=true,Memory=2048});
   app.RenderMonitoring(fixture);var diskRow=app.driveRows[0].Root;var processRow=app.processRows[0].Root;app.RenderMonitoring(fixture);
   if(!Object.ReferenceEquals(diskRow,app.driveRows[0].Root)||!Object.ReferenceEquals(processRow,app.processRows[0].Root))throw new Exception("Unchanged samples rebuilt visual rows");
   app.monitorSortMemory=true;app.RenderMonitorProcesses(fixture);if(app.processRows[0].Name.Text!="Second"||!Object.ReferenceEquals(processRow,app.processRows[0].Root))throw new Exception("Sorting must update existing rows");app.monitorSortMemory=false;
   fixture.Processes=new System.Collections.Generic.List<ProcessUsage>{new ProcessUsage{Name="Replacement",Id=3,Cpu=2,CpuKnown=true,Memory=4096}};fixture.Disks=new System.Collections.Generic.List<DiskUsage>();app.RenderMonitoring(fixture);
   if(app.processRows[0].Name.Text!="Replacement"||app.processRows[1].Root.Visibility!=Visibility.Collapsed||app.driveRows[0].Root.Visibility!=Visibility.Collapsed)throw new Exception("Changed/removed processes and disks did not update");
   app.RenderMonitoring(fixture);app.Page(false);if(app.monitoringPage.Visibility!=Visibility.Collapsed)throw new Exception("Lighting navigation must hide monitoring.");app.MonitoringPage();
   var source=new MonitoringSampler();var first=source.Read();Thread.Sleep(3100);var sample=source.Read();app.RenderMonitoring(sample);
   Console.WriteLine("Actual read-only sample: CPU="+sample.Cpu+"%, CPU package="+sample.CpuTemperature+"°C, GPU="+sample.Gpu+"%, GPU temperature="+sample.GpuTemperature+"°C, CPU fan="+sample.CpuFan+" RPM; "+sample.SensorStatus);
   if(app.monitorTimer.IsEnabled||app.window.IsVisible)throw new Exception("Offscreen checks must not show a window or start polling.");
   var root=(FrameworkElement)app.window.Content;((System.Windows.Controls.Grid)root).Background=app.window.Background;root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,app.window.Foreground);root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,app.window.FontFamily);app.window.Content=null;root.Resources.MergedDictionaries.Add(app.window.Resources);root.Measure(new Size(1240,760));root.Arrange(new Rect(0,0,1240,760));root.UpdateLayout();
   Action render=()=>{var bitmap=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bitmap.Render(root);if(preview!=null){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(preview))encoder.Save(output);}};
   render();
   if(seconds>0){AppDomain.MonitoringIsEnabled=true;long allocatedStart=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2);Console.WriteLine("BEGIN offscreen dashboard workload; interval=1 second; duration="+seconds);var process=Process.GetCurrentProcess();double cpuStart=process.TotalProcessorTime.TotalSeconds;var watch=Stopwatch.StartNew();int frames=0;long ws=0,commit=0;
    while(watch.Elapsed.TotalSeconds<seconds){Thread.Sleep(1000);app.RenderMonitoring(source.Read());root.UpdateLayout();render();process.Refresh();ws+=process.WorkingSet64;commit+=process.PrivateMemorySize64;frames++;}
    double cpu=process.TotalProcessorTime.TotalSeconds-cpuStart;Console.WriteLine("BENCH seconds="+watch.Elapsed.TotalSeconds.ToString("0.00")+" CPU-seconds="+cpu.ToString("0.0000")+" machine-CPU="+(100*cpu/watch.Elapsed.TotalSeconds/Environment.ProcessorCount).ToString("0.0000")+"% average-working-set-MiB="+(ws/(double)frames/1048576).ToString("0.00")+" average-private-commit-MiB="+(commit/(double)frames/1048576).ToString("0.00")+" frames="+frames+" allocated-MiB="+((AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-allocatedStart)/1048576.0).ToString("0.00")+" GC="+(GC.CollectionCount(0)-gen0)+"/"+(GC.CollectionCount(1)-gen1)+"/"+(GC.CollectionCount(2)-gen2));
   }
   app.window.Close();
  }
 }
}
class MonitoringTests {
 static void Put(byte[] data,int offset,byte[] value){Array.Copy(value,0,data,offset,value.Length);}
 static void CheckDecoder(){
  var data=new byte[628];Put(data,0,BitConverter.GetBytes(0x53695748u));Put(data,4,BitConverter.GetBytes(2u));Put(data,12,BitConverter.GetBytes(1000L));uint[] layout={48,264,1,312,316,1};for(int i=0;i<layout.Length;i++)Put(data,20+i*4,BitConverter.GetBytes(layout[i]));Put(data,48,BitConverter.GetBytes(1u));Put(data,56,System.Text.Encoding.Default.GetBytes("CPU [#0]: Fixture"));Put(data,320,BitConverter.GetBytes(7u));Put(data,324,System.Text.Encoding.Default.GetBytes("CPU Package"));Put(data,580,System.Text.Encoding.Default.GetBytes("C"));Put(data,596,BitConverter.GetBytes(40.0));
  var decoder=new HwInfoDecoder();var first=decoder.Decode(data,data.Length,1000);var same=decoder.Decode(data,data.Length,1000);if(!Object.ReferenceEquals(first,same)||first[0].Value!=40)throw new Exception("Unchanged sensor data was not reused");
  Put(data,596,BitConverter.GetBytes(42.0));var next=decoder.Decode(data,data.Length,1000);if(next[0].Value!=42||first[0].Value!=40||!Object.ReferenceEquals(first[0].Key,next[0].Key))throw new Exception("Value refresh mutated a published snapshot or rebuilt metadata");
  Array.Clear(data,324,128);Put(data,324,System.Text.Encoding.Default.GetBytes("New label"));var renamed=decoder.Decode(data,data.Length,1000);if(renamed[0].Label!="New label"||next[0].Label!="CPU Package")throw new Exception("Metadata changes were not detected");
  Put(data,320,BitConverter.GetBytes(8u));if(decoder.Decode(data,data.Length,1000)[0].Key==renamed[0].Key)throw new Exception("Changed sensor identity was reused");
  Put(data,596,BitConverter.GetBytes(Double.NaN));if(decoder.Decode(data,data.Length,1000).Count!=0)throw new Exception("Invalid value was published");
  bool stale=false;try{decoder.Decode(data,data.Length,1016);}catch(IOException){stale=true;}if(!stale)throw new Exception("Cached feed bypassed freshness checks");
  Put(data,316,BitConverter.GetBytes(3u));bool invalid=false;try{decoder.Decode(data,data.Length,1000);}catch(IOException){invalid=true;}if(!invalid)throw new Exception("Cached feed accepted an invalid sensor index");
  if(!Object.ReferenceEquals(decoder.Buffer(628),decoder.Buffer(628)))throw new Exception("Read buffer was not reused");
  Put(data,316,BitConverter.GetBytes(0u));Put(data,596,BitConverter.GetBytes(42.0));Array.Resize(ref data,944);Put(data,40,BitConverter.GetBytes(2u));Put(data,636,BitConverter.GetBytes(9u));Put(data,640,System.Text.Encoding.Default.GetBytes("CPU fan"));Put(data,896,System.Text.Encoding.Default.GetBytes("RPM"));Put(data,912,BitConverter.GetBytes(960.0));
  var filtered=new HwInfoDecoder(r=>r.Unit=="RPM");var fan=filtered.Decode(data,data.Length,1000);if(fan.Count!=1||fan[0].Value!=960)throw new Exception("Selected sensor filtering lost an RPM reading");
  Put(data,596,BitConverter.GetBytes(43.0));if(!Object.ReferenceEquals(fan,filtered.Decode(data,data.Length,1000)))throw new Exception("Unused values invalidated the selected sensor snapshot");
  Put(data,912,BitConverter.GetBytes(971.0));if(filtered.Decode(data,data.Length,1000)[0].Value!=971||fan[0].Value!=960)throw new Exception("Selected value update was lost or mutated the previous snapshot");
 }
 [STAThread] static int Main(string[] args){try{
  CheckDecoder();
  bool rejected=false;try{HwInfoFeed.Validate(1000,48,392,10,3968,460,1);}catch(IOException){rejected=true;}if(!rejected)throw new Exception("Out-of-bounds sensor table accepted.");HwInfoFeed.Validate(1000,48,264,1,312,316,1);
  var sample=new MonitorSnapshot();sample.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Fan1",Unit="RPM",Value=0});sample.Sensors.Add(new SensorReading{Sensor="CPU [#0]: Test",Label="CPU Package",Unit="°C",Value=40});MonitoringSampler.FillSensors(sample,null,null);if(sample.CpuTemperature!=40||sample.GpuFan.HasValue)throw new Exception("Sensor mapping invented a GPU cooling source.");
  var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};App.VerifyMonitoring(args.Length>0&&args[0]!="-"?args[0]:null,args.Length>1?Int32.Parse(args[1]):0);application.Shutdown();Console.WriteLine("PASS: sensor bounds, source mapping, native landing page and navigation, hidden timer gating, and live read-only sampling; no windows shown or cooling settings changed.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
