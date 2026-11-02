using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EmberRGB;
namespace EmberRGB {
 public sealed partial class App {
  public static void VerifyRefinements(string output){
   var app=new App();app.settings=new Settings();using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(xaml);app.ConfigureUx();app.ConfigureMouse();app.ConfigureAmbient();app.ConfigureMonitoring();app.ConfigureMonitoringDetails();app.ConfigureSystemSpecs();app.ConfigureShell();app.MonitoringPage();
   var sample=new MonitorSnapshot{Cpu=13,Gpu=9,CpuName="Intel Core i7-13700K",GpuName="NVIDIA GeForce RTX 4080",CpuTemperature=42,CpuClock=5300,CpuEClock=4100,CpuFan=981,GpuTemperature=28,GpuHotspot=36,GpuClock=750,GpuMemoryClock=625,MemoryTotal=32UL*1024*1024*1024,MemoryAvailable=16UL*1024*1024*1024,MemoryDataRate=6800,MemoryDataRateSource="Verified DDR clock",GpuMemoryAllocated=4.6*1073741824,GpuMemoryTotal=16.0*1073741824,Download=74*1024,Upload=13*1024,PsuPowerOut=114,CoolantTemperature=24};sample.Links.Add(new MonitorLink{Name="Ethernet",Type="Ethernet",BitsPerSecond=2500000000});for(int i=0;i<4;i++)sample.Processes.Add(new ProcessUsage{Id=10+i,Name=new[]{"Firefox","Discord","Steam","EmberRGB"}[i],Cpu=1,CpuKnown=true,Memory=1000000});foreach(string name in new[]{"C:\\","D:\\","E:\\"})sample.Disks.Add(new DiskUsage{Name=name,Total=2L*1024*1024*1024*1024,Free=400L*1024*1024*1024});app.RenderMonitoring(sample);
   if(!app.monitorRamSpeed.Text.Contains("6800")||app.monitorRamSpeed.Visibility!=Visibility.Visible||!app.monitorVram.Text.Contains("VRAM")||app.monitorVram.Visibility!=Visibility.Visible)throw new Exception("Available speed/VRAM details were lost.");if(!app.monitorNetworkNote.Text.Contains("2,5")&&!app.monitorNetworkNote.Text.Contains("2.5"))throw new Exception("Link rate missing.");if(!app.driveRows.All(r=>r.Free.Text.Contains("free")))throw new Exception("Free storage label missing.");
   var root=(FrameworkElement)app.window.Content;((Grid)root).Background=app.window.Background;root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,app.window.Foreground);root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,app.window.FontFamily);app.window.Content=null;root.Resources.MergedDictionaries.Add(app.window.Resources);
   foreach(var size in new[]{new Size(960,640),new Size(1240,800),new Size(720,480)}){app.UpdateShellLayout(size.Width,size.Height);root.Measure(size);root.Arrange(new Rect(new Point(),size));root.UpdateLayout();if(size.Width==960){double bottom=app.processRows[3].Root.TransformToAncestor(root).TransformBounds(new Rect(app.processRows[3].Root.RenderSize)).Bottom;if(bottom>size.Height-8)throw new Exception("New details pushed four app rows out of compact dashboard: "+bottom);}if(output!=null){var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(output,"monitoring-"+size.Width+".png")))png.Save(file);}}
   sample.MemoryDataRate=null;sample.GpuMemoryAllocated=null;sample.GpuMemoryTotal=null;sample.Links.Clear();app.RenderMonitoring(sample);if(app.monitorRamSpeed.Visibility!=Visibility.Collapsed||app.monitorVram.Visibility!=Visibility.Collapsed||!app.monitorNetworkNote.Text.StartsWith("No active"))throw new Exception("Missing readings left stale optional values.");
   var sampler=new MonitoringSampler();var live=sampler.Read();sampler.Dispose();Console.WriteLine("Actual read-only: RAM="+live.MemoryDataRate+" MT/s ("+live.MemoryDataRateSource+"); VRAM="+live.GpuMemoryAllocated+" / "+live.GpuMemoryTotal+" bytes; "+LinkCaption(live.Links));app.window.Close();
  }
 }
}
class MonitoringRefinementTests {
 [STAThread] static int Main(string[] args){try{
  var sample=new MonitorSnapshot();sample.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Memory Allocated",Unit="MB",Value=1024});sample.Sensors.Add(new SensorReading{Sensor="GPU [#0]: Test",Label="GPU Memory Available",Unit="MB",Value=15360});MonitoringSampler.FillSensors(sample,null,null);if(sample.GpuMemoryAllocated!=1073741824||sample.GpuMemoryTotal!=17179869184)throw new Exception("VRAM conversion failed.");sample.Sensors.Clear();MonitoringSampler.FillSensors(sample,null,null);if(sample.GpuMemoryAllocated.HasValue||sample.GpuMemoryTotal.HasValue)throw new Exception("Stale VRAM survived a missing source.");if(App.LinkCaption(new[]{new MonitorLink(),new MonitorLink()})!="2 active links · combined traffic")throw new Exception("Multiple adapter totals imply one link.");
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};App.VerifyRefinements(args.Length>0?args[0]:null);app.Shutdown();Console.WriteLine("PASS: optional readings, units, aggregate link labels, compact four-row layout and live read-only sources.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
