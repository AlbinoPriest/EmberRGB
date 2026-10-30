using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace EmberRGB {
 public sealed partial class App {
  Window window; ColourWheel wheel; Settings settings; ILighting aura;
  readonly Dictionary<AuraZone,CheckBox> zones=new Dictionary<AuraZone,CheckBox>(); readonly Dictionary<string,CheckBox> deviceChecks=new Dictionary<string,CheckBox>();
  Forms.NotifyIcon tray;bool quitting,busy,sessionConnected;
  readonly SemaphoreSlim operation=new SemaphoreSlim(1,1);
  readonly DispatcherTimer reconnect=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
  T Find<T>(string name) where T:class {return window.FindName(name) as T;}
  [STAThread] public static void Main(string[] args) {
   if(args.Contains("--software-rendering"))RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly; bool created; using(var single=new Mutex(true,"Local\\EmberRGB",out created)) {
    if(!created) {MessageBox.Show("EmberRGB is already running. Open it from the tray.","EmberRGB");return;}
    try {new App().Run(args.Contains("--tray"),!args.Contains("--disconnected"));}catch(Exception e) {MessageBox.Show(e.Message,"EmberRGB could not start");}
   }
  }
  void Run(bool hidden,bool connect) {
   settings=Settings.Load();var application=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
   using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI")) window=(Window)XamlReader.Load(xaml);
   application.MainWindow=window; window.Icon=AppIcon.WindowIcon(); ConfigureUx(); ConfigureMouse(); ConfigureAmbient();
   wheel=new ColourWheel();Find<ContentControl>("WheelHost").Content=wheel;
   wheel.ColourChanged+=c=>Find<TextBox>("Hex").Text="#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");
   Find<TextBox>("Hex").TextChanged+=(s,e)=>Preview();
   Find<Slider>("Brightness").ValueChanged+=(s,e)=>{Find<TextBlock>("BrightnessLabel").Text=((int)e.NewValue)+"%"; DraftChanged();};
   AddColours();
   Find<Button>("ConnectButton").Click+=async(s,e)=>await Connect(false);
   Find<Button>("ApplyButton").Click+=async(s,e)=>await Apply(false);
   Find<Button>("SavePreset").Click+=(s,e)=>SavePreset();
   Find<Button>("LightingNav").Click+=(s,e)=>Page(false);Find<Button>("SettingsNav").Click+=(s,e)=>Page(true);
   Find<CheckBox>("Restore").IsChecked=settings.Restore;
   Find<CheckBox>("Restore").Click+=(s,e)=> {settings.Restore=Find<CheckBox>("Restore").IsChecked==true;SaveSettings();};
   using(var key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) Find<CheckBox>("Startup").IsChecked=key!=null && key.GetValue("EmberRGB")!=null;
   Find<CheckBox>("Startup").Click+=(s,e)=>{try {using(var key=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")){if(Find<CheckBox>("Startup").IsChecked==true)key.SetValue("EmberRGB","\""+Assembly.GetExecutingAssembly().Location+"\" --tray");else key.DeleteValue("EmberRGB",false);}}catch(Exception ex){State("Startup could not be changed",ex.Message);}};
   RefreshPresets();
   if(settings.Last!=null) LoadPreset(settings.Last);Preview();
   tray=new Forms.NotifyIcon { Text="EmberRGB · Lighting",Icon=AppIcon.TrayIcon(),Visible=true };
   var menu=new Forms.ContextMenuStrip();menu.Items.Add("Open EmberRGB",null,(s,e)=>Show());
   menu.Items.Add("Apply last lighting",null,async(s,e)=>await OnUi(async()=>{if(settings.Last!=null){if(aura==null)await Connect(false);LoadPreset(settings.Last);await Apply(false);}}));
   menu.Items.Add("Lights off (selected zones)",null,async(s,e)=>await OnUi(async()=>{await ApplyOff();}));
   menu.Items.Add("Release lighting access",null,(s,e)=>window.Dispatcher.BeginInvoke(new Action(ReleaseLighting)));
   menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("Quit",null,(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>Quit())));tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Show();
   window.Closing+=(s,e)=>{if(!quitting){e.Cancel=true;window.Hide();}};
   window.SourceInitialized+=(s,e)=>{var handle=new WindowInteropHelper(window).Handle;NativeChrome.Apply(handle);HwndSource.FromHwnd(handle).AddHook(Message);};
   reconnect.Tick+=async(s,e)=>{reconnect.Stop();if(!operation.Wait(0)){reconnect.Start();return;}operation.Release();await Scan();if(sessionConnected && settings.Restore && settings.Last!=null)await Connect(true);};
   window.Loaded+=async(s,e)=>{await Scan();if(Settings.Warning!=null)State("Settings need attention",Settings.Warning);if(settings.Restore && settings.Last!=null){sessionConnected=true;await Connect(true);}else if(connect)await Connect(false);if(settings.AmbientOnLaunch)await RefreshAmbient(true);if(hidden)window.Hide();};
   uxReady=true; SelectionChanged(); window.Show();application.Run();
  }
  async Task OnUi(Func<Task> action) {await window.Dispatcher.InvokeAsync(action).Task.Unwrap();}
  void Show() {window.Dispatcher.BeginInvoke(new Action(()=>{window.Show();window.WindowState=WindowState.Normal;window.Activate();}));}
  void State(string title,string detail){Find<TextBlock>("StateTitle").Text=title;Find<TextBlock>("StateDetail").Text=detail;tray.Text="EmberRGB · "+(aura!=null?"Connected":"Lighting released");}
  void SaveSettings(){try{settings.Save();}catch(Exception e){State("Settings could not be saved",e.Message);}}
  IntPtr Message(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){if(msg==0x219 || (msg==0x218 && (wParam.ToInt32()==4||wParam.ToInt32()==7||wParam.ToInt32()==18)))InvalidateMouse();if(msg==0x218 && wParam.ToInt32()==4){reconnect.Stop();Disconnect();}else if(msg==0x219 || (msg==0x218 && (wParam.ToInt32()==7||wParam.ToInt32()==18))){reconnect.Stop();reconnect.Start();}return IntPtr.Zero;}
  async void Quit(){if(quitting)return;if(busy){State("Finishing a device command","Wait a moment, then choose Quit again.");return;}quitting=true;reconnect.Stop();Disconnect();await CloseAmbientOwned();tray.Visible=false;tray.Dispose();window.Close();Application.Current.Shutdown();}
 }
}
