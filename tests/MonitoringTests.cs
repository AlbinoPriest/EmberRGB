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
   app.RenderMonitoring(fixture);app.Page(false);if(app.monitoringPage.Visibility!=Visibility.Collapsed)throw new Exception("Lighting navigation must hide monitoring.");app.MonitoringPage();
   var source=new MonitoringSampler();var first=source.Read();Thread.Sleep(3100);var sample=source.Read();app.RenderMonitoring(sample);
   Console.WriteLine("Actual read-only sample: CPU="+sample.Cpu+"%, CPU package="+sample.CpuTemperature+"°C, GPU="+sample.Gpu+"%, GPU temperature="+sample.GpuTemperature+"°C, CPU fan="+sample.CpuFan+" RPM; "+sample.SensorStatus);
   if(app.monitorTimer.IsEnabled||app.window.IsVisible)throw new Exception("Offscreen checks must not show a window or start polling.");
   var root=(FrameworkElement)app.window.Content;((System.Windows.Controls.Grid)root).Background=app.window.Background;root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,app.window.Foreground);root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,app.window.FontFamily);app.window.Content=null;root.Resources.MergedDictionaries.Add(app.window.Resources);root.Measure(new Size(1240,760));root.Arrange(new Rect(0,0,1240,760));root.UpdateLayout();
   Action render=()=>{var bitmap=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bitmap.Render(root);if(preview!=null){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(preview))encoder.Save(output);}};
   render();
   if(seconds>0){Console.WriteLine("BEGIN offscreen dashboard workload; interval=1 second; duration="+seconds);var process=Process.GetCurrentProcess();double cpuStart=process.TotalProcessorTime.TotalSeconds;var watch=Stopwatch.StartNew();int frames=0;long ws=0,commit=0;
    while(watch.Elapsed.TotalSeconds<seconds){Thread.Sleep(1000);app.RenderMonitoring(source.Read());root.UpdateLayout();render();process.Refresh();ws+=process.WorkingSet64;commit+=process.PrivateMemorySize64;frames++;}
    double cpu=process.TotalProcessorTime.TotalSeconds-cpuStart;Console.WriteLine("BENCH seconds="+watch.Elapsed.TotalSeconds.ToString("0.00")+" CPU-seconds="+cpu.ToString("0.0000")+" machine-CPU="+(100*cpu/watch.Elapsed.TotalSeconds/Environment.ProcessorCount).ToString("0.0000")+"% average-working-set-MiB="+(ws/(double)frames/1048576).ToString("0.00")+" average-private-commit-MiB="+(commit/(double)frames/1048576).ToString("0.00")+" frames="+frames);
   }
   app.window.Close();
  }
 }
}
class MonitoringTests {
 [STAThread] static int Main(string[] args){try{
  bool rejected=false;try{HwInfoFeed.Validate(1000,48,392,10,3968,460,1);}catch(IOException){rejected=true;}if(!rejected)throw new Exception("Out-of-bounds sensor table accepted.");HwInfoFeed.Validate(1000,48,264,1,312,316,1);
  var sample=new MonitorSnapshot();sample.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Fan1",Unit="RPM",Value=0});sample.Sensors.Add(new SensorReading{Sensor="CPU [#0]: Test",Label="CPU Package",Unit="°C",Value=40});MonitoringSampler.FillSensors(sample,null,null);if(sample.CpuTemperature!=40||sample.GpuFan.HasValue)throw new Exception("Sensor mapping invented a GPU cooling source.");
  var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};App.VerifyMonitoring(args.Length>0&&args[0]!="-"?args[0]:null,args.Length>1?Int32.Parse(args[1]):0);application.Shutdown();Console.WriteLine("PASS: sensor bounds, source mapping, native landing page and navigation, hidden timer gating, and live read-only sampling; no windows shown or cooling settings changed.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
