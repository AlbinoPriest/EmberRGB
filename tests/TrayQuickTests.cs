using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB {
 public sealed partial class App {
  static void CheckQuick(bool value,string message){if(!value)throw new Exception(message);}
  static void FlushQuickBindings(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
  public static void VerifyTrayConstruction(){
   // Exercise the real view construction on an STA thread, without showing a
   // window, creating a tray icon, reading user settings or touching devices.
   var app=new App();app.settings=new Settings();
   using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(xaml);
   app.ConfigureUx();app.ConfigureMouse();app.ConfigureAmbient();
   app.BuildTrayQuick();app.UpdateTrayQuick();FlushQuickBindings();
   foreach(string name in new[]{"QuickClose","QuickBody","QuickTargets","QuickBrightness","QuickApply","QuickOff","QuickPresets","QuickAmbientApply","QuickAmbientToggle","QuickOpen","QuickQuit"})CheckQuick(app.quickWindow.FindName(name)!=null,"Missing popup control: "+name);
   CheckQuick(!app.quickWindow.IsVisible&&!app.window.IsVisible,"Construction must not show windows");
   CheckQuick(!app.Quick<Button>("QuickApply").IsEnabled&&!app.Quick<Button>("QuickAmbientToggle").IsEnabled,"Unavailable hardware actions stay disabled");
   app.Find<Slider>("Brightness").Value=67;FlushQuickBindings();CheckQuick(app.Quick<Slider>("QuickBrightness").Value==67,"Main brightness reaches popup");
   app.Quick<Slider>("QuickBrightness").Value=42;FlushQuickBindings();CheckQuick(app.Find<Slider>("Brightness").Value==42,"Popup brightness reaches main draft");
   app.RenderAmbient(new Reply{Ok=true,Title="Running",Detail="Fixture",Running=true,SettingsKey="fixture",Settings=new Options{Mode="screen",Colour="#8CBFFF",Monitor="fixture",Brightness=55,Smoothing=45,Rate=20,Top=41,Side=15},Displays=new[]{new Display{Id="fixture",Name="Test display"}}});
   FlushQuickBindings();CheckQuick(app.Quick<Slider>("QuickAmbientBrightness").Value==55,"Ambient brightness binding");
   CheckQuick(app.Quick<Button>("QuickAmbientToggle").IsEnabled&&app.Quick<Button>("QuickAmbientToggle").Content.ToString()=="Pause","Live ambient state enables Pause");
   app.busy=true;app.SelectionChanged();app.AmbientDraft();CheckQuick(!app.Quick<Button>("QuickAmbientToggle").IsEnabled&&!app.Quick<Button>("QuickQuit").IsEnabled,"Actions disabled during an operation");
   app.busy=false;app.SelectionChanged();app.AmbientDraft();
   app.quickWindow.Measure(new Size(400,900));app.quickWindow.Arrange(new Rect(0,0,400,app.quickWindow.DesiredSize.Height));
   CheckQuick(!app.quickWindow.IsVisible&&!app.window.IsVisible,"Layout must not show windows");
   app.quickWindow.Close();app.window.Close();
  }
 }
}
class TrayQuickTests {
 [STAThread] static int Main(){try{var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};EmberRGB.App.VerifyTrayConstruction();application.Shutdown();Console.WriteLine("PASS: real popup construction/namescope, draft bindings, ambient state, busy gating and hidden layout; no windows shown or hardware accessed.");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
