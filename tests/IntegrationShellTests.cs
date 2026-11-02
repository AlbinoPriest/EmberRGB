using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EmberRGB {
 public sealed partial class App {
  public static void VerifyIntegrationShell(string output){
   var app=new App();app.settings=new Settings();using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(stream);
   app.ConfigureUx();app.ConfigureMouse();app.ConfigureAmbient();app.ConfigureMonitoring();app.ConfigureMonitoringDetails();app.ConfigureSystemSpecs();app.ConfigureDisplays();app.ConfigureHomeAssistant();app.ConfigureShell();
   if(app.haRemote.IsEnabled||app.haShutdown.IsEnabled)throw new Exception("Permission controls must wait for an authoritative helper snapshot");
   app.haLast=new HomeAssistantStatus{ServiceVersion=Assembly.GetExecutingAssembly().GetName().Version.ToString(),Connected=true,State="Connected",RustDesk="Service running · connection not verified",Configuration=new HomeAssistantConfiguration{Host="broker.example.test",Enabled=true,AllowRustDesk=true,AllowShutdown=true}};app.HaRender(true);
   if(app.haSetup.Visibility!=Visibility.Collapsed||app.haRepair.Visibility!=Visibility.Visible||!app.haRemote.IsEnabled||app.haCancel.HorizontalAlignment!=HorizontalAlignment.Left)throw new Exception("Configured Home Assistant controls lost their everyday layout");app.haWorking=true;app.HaEnable();if(app.haRemote.IsEnabled||app.haShutdown.IsEnabled)throw new Exception("Permission controls accept edits while a helper refresh is in flight");app.haWorking=false;app.HaEnable();
   var confirmed=app.haLast;app.haHost.Text="unsaved-broker.example.test";app.HaUnknownSettings();if(app.haRemote.IsEnabled||app.haShutdown.IsEnabled||app.haRemote.IsChecked.HasValue||app.haHost.Text!="unsaved-broker.example.test")throw new Exception("Unknown save outcome must disable permissions and preserve the connection draft");app.haLast=confirmed;app.HaRender(true);
   var display=new DisplayScreen{Id="fixture",DeviceName=@"\\.\DISPLAY1",Name="ROG Swift PG34WCDN",Current=new DisplayMode{Width=3440,Height=1440,Hertz=360},HdrSupported=true,HdrEnabled=false};display.Modes.Add(display.Current);app.displaySync=true;app.displayChoice.ItemsSource=new[]{display};app.displayChoice.SelectedItem=display;app.displaySync=false;app.RenderDisplaySelection();
   var content=(FrameworkElement)app.window.Content;((Panel)content).Background=app.window.Background;
   foreach(bool expanded in new[]{false,true})foreach(var size in new[]{new Size(720,480),new Size(960,640),new Size(1240,800)}){
    app.settings.SidebarExpanded=expanded;app.UpdateShellLayout(size.Width,size.Height);
    foreach(string page in new[]{"DisplaysNav","HomeAssistantNav"}){
     app.NavigateAdditionalPage(page,page=="DisplaysNav"?app.displaysPage:app.homeAssistantPage);content.Measure(size);content.Arrange(new Rect(new Point(),size));content.UpdateLayout();
     foreach(string id in NavigationIds){var nav=app.Find<Button>(id);if(nav.ActualWidth<40||nav.ActualHeight<40)throw new Exception("Small navigation target: "+id+" "+nav.ActualWidth+" × "+nav.ActualHeight);if(((SidebarIcon)((StackPanel)nav.Content).Children[0]).IsActive!=(id==page))throw new Exception("Incorrect active icon: "+id);}
     var active=page=="DisplaysNav"?app.displaysPage:app.homeAssistantPage;var other=page=="DisplaysNav"?app.homeAssistantPage:app.displaysPage;if(active.Visibility!=Visibility.Visible||other.Visibility!=Visibility.Collapsed)throw new Exception("Additional pages overlap");
     if(output!=null&&(!expanded||size.Width==1240)){var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(output,page+"-"+size.Width+"-"+(expanded?"expanded":"compact")+".png")))encoder.Save(file);}
     app.MonitoringPage();if(active.Visibility!=Visibility.Collapsed)throw new Exception("Monitoring did not dismiss "+page);app.NavigateAdditionalPage(page,active);app.Page(false);if(active.Visibility!=Visibility.Collapsed)throw new Exception("Lighting did not dismiss "+page);
    }
   }
   foreach(string invalid in new[]{"","ab","!","F1",null})if(DisplayShortcut.VirtualKey(invalid)!=0)throw new Exception("Invalid shortcut accepted");if(DisplayShortcut.VirtualKey("9")!=57||DisplayShortcut.VirtualKey("A")!=65)throw new Exception("Valid shortcut mapping lost");
   string scripts=HomeAssistantTemplates.Scripts("emberrgb/0123456789abcdef");foreach(System.Text.RegularExpressions.Match range in System.Text.RegularExpressions.Regex.Matches(scripts,@"range\((\d+),\s*(\d+)\)")){if(Int32.Parse(range.Groups[2].Value)-Int32.Parse(range.Groups[1].Value)>100000)throw new Exception("Generated request ID exceeds Home Assistant's Jinja sandbox range limit");}if(!scripts.Contains("confirm_shutdown | default(false) | bool")||!scripts.Contains("default: false"))throw new Exception("Shutdown script must require explicit confirmation");
   app.BuildTrayQuick();if(app.Quick<Button>("QuickMainHdr")==null||app.Quick<Button>("QuickDisplaysOpen")==null||app.quickWindow.IsVisible)throw new Exception("Tray display controls are missing or opened during construction");app.quickWindow.Close();
   if(app.displayTimer.IsEnabled||app.monitorTimer.IsEnabled||app.window.IsVisible)throw new Exception("Offscreen UI test started work or displayed a window");app.DisposeDisplays();app.window.Close();
  }
 }
}
public static class IntegrationShellTests {
 [STAThread]public static int Main(string[] args){try{string output=args.FirstOrDefault();if(output!=null)Directory.CreateDirectory(output);var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};EmberRGB.App.VerifyIntegrationShell(output);application.Shutdown();Console.WriteLine("PASS: eight-page navigation, compact/expanded hit targets, page isolation, rendering and shortcut key validation. No device changes or service installation.");return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}}
}
