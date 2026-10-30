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
 public sealed class App {
  Window window; ColourWheel wheel; Settings settings; ILighting aura;
  readonly Dictionary<AuraZone,CheckBox> zones=new Dictionary<AuraZone,CheckBox>(); readonly Dictionary<string,CheckBox> deviceChecks=new Dictionary<string,CheckBox>();
  Forms.NotifyIcon tray;bool quitting,busy,sessionConnected;
  List<HidInfo> devices=new List<HidInfo>();
  readonly SemaphoreSlim operation=new SemaphoreSlim(1,1);
  readonly DispatcherTimer reconnect=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
  T Find<T>(string name) where T:class {return window.FindName(name) as T;}
  [STAThread] public static void Main(string[] args) {
   if(args.Contains("--software-rendering"))RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly; bool created; using(var single=new Mutex(true,"Local\\EmberRGB",out created)) {
    if(!created) {MessageBox.Show("EmberRGB is already running. Open it from the tray.","EmberRGB");return;}
    try {new App().Run(args.Contains("--tray"),args.Contains("--connect"));}catch(Exception e) {MessageBox.Show(e.Message,"EmberRGB could not start");}
   }
  }
  void Run(bool hidden,bool connect) {
   settings=Settings.Load();var application=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
   using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI")) window=(Window)XamlReader.Load(xaml);
   application.MainWindow=window;
   wheel=new ColourWheel();Find<ContentControl>("WheelHost").Content=wheel;
   wheel.ColourChanged+=c=>Find<TextBox>("Hex").Text="#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");
   Find<TextBox>("Hex").TextChanged+=(s,e)=>Preview();
   Find<Slider>("Brightness").ValueChanged+=(s,e)=>Find<TextBlock>("BrightnessLabel").Text=((int)e.NewValue)+"%";
   string[] names={"Coral","Candlelight","Sage","Mist","Lavender"},colours={"#F39485","#FFD5A0","#A6C6AD","#A7C8DE","#B7A6D9"};
   for(int i=0;i<names.Length;i++) {string colour=colours[i];var b=new Button { Width=36,Height=30,Margin=new Thickness(0,0,9,0),Padding=new Thickness(0),Background=(Brush)new BrushConverter().ConvertFromString(colour),ToolTip=names[i] };System.Windows.Automation.AutomationProperties.SetName(b,names[i]);b.Click+=(s,e)=>Find<TextBox>("Hex").Text=colour;Find<StackPanel>("Swatches").Children.Add(b);}
   Find<Button>("ConnectButton").Click+=async(s,e)=>{if(busy)return;if(aura!=null){sessionConnected=false;Disconnect();State("Lighting released","VIA lighting access released. OpenRGB still owns its controllers.");}else await Connect(false);};
   Find<Button>("ApplyButton").Click+=async(s,e)=>await Apply(false);
   Find<Button>("SavePreset").Click+=(s,e)=>SavePreset();
   Find<Button>("LightingNav").Click+=(s,e)=>Page(false);Find<Button>("SettingsNav").Click+=(s,e)=>Page(true);
   Find<CheckBox>("Restore").IsChecked=settings.Restore;
   Find<CheckBox>("Restore").Click+=(s,e)=> {settings.Restore=Find<CheckBox>("Restore").IsChecked==true;SaveSettings();};
   using(var key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) Find<CheckBox>("Startup").IsChecked=key!=null && key.GetValue("EmberRGB")!=null;
   Find<CheckBox>("Startup").Click+=(s,e)=>{try {using(var key=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")){if(Find<CheckBox>("Startup").IsChecked==true)key.SetValue("EmberRGB","\""+Assembly.GetExecutingAssembly().Location+"\" --tray");else key.DeleteValue("EmberRGB",false);}}catch(Exception ex){State("Startup could not be changed",ex.Message);}};
   RefreshPresets();
   if(settings.Last!=null) LoadPreset(settings.Last);Preview();
   tray=new Forms.NotifyIcon { Text="EmberRGB · Lighting",Icon=System.Drawing.SystemIcons.Application,Visible=true };
   var menu=new Forms.ContextMenuStrip();menu.Items.Add("Open EmberRGB",null,(s,e)=>Show());
   menu.Items.Add("Apply last lighting",null,async(s,e)=>await OnUi(async()=>{if(settings.Last!=null){LoadPreset(settings.Last);await Apply(false);}}));
   menu.Items.Add("Lights off (selected zones)",null,async(s,e)=>await OnUi(async()=>{await ApplyOff();}));
   menu.Items.Add("Release lighting",null,(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>{if(busy)return;sessionConnected=false;Disconnect();State("Lighting released","VIA lighting access released. OpenRGB still owns its controllers.");})));
   menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("Quit",null,(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>Quit())));tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Show();
   window.Closing+=(s,e)=>{if(!quitting){e.Cancel=true;window.Hide();}};
   window.SourceInitialized+=(s,e)=>{var handle=new WindowInteropHelper(window).Handle;NativeChrome.Apply(handle);HwndSource.FromHwnd(handle).AddHook(Message);};
   reconnect.Tick+=async(s,e)=>{reconnect.Stop();if(!operation.Wait(0)){reconnect.Start();return;}operation.Release();await Scan();if(sessionConnected && settings.Restore && settings.Last!=null)await Connect(true);};
   window.Loaded+=async(s,e)=>{await Scan();if(Settings.Warning!=null)State("Settings need attention",Settings.Warning);if(settings.Restore && settings.Last!=null){sessionConnected=true;await Connect(true);}else if(connect)await Connect(false);if(hidden)window.Hide();};
   window.Show();application.Run();
  }
  async Task OnUi(Func<Task> action) {await window.Dispatcher.InvokeAsync(action).Task.Unwrap();}
  void Show() {window.Dispatcher.BeginInvoke(new Action(()=>{window.Show();window.WindowState=WindowState.Normal;window.Activate();}));}
  void Page(bool preferences){Find<Grid>("LightingPage").Visibility=preferences?Visibility.Collapsed:Visibility.Visible;Find<ScrollViewer>("SettingsPage").Visibility=preferences?Visibility.Visible:Visibility.Collapsed;}
  void State(string title,string detail){Find<TextBlock>("StateTitle").Text=title;Find<TextBlock>("StateDetail").Text=detail;tray.Text="EmberRGB · "+(aura!=null?"Connected":"Lighting released");}
  void Preview(){string hex=Find<TextBox>("Hex").Text;if(Regex.IsMatch(hex,"^#[0-9A-Fa-f]{6}$")){Find<Border>("Swatch").Background=(Brush)new BrushConverter().ConvertFromString(hex);if(wheel!=null)wheel.SetColour((Color)ColorConverter.ConvertFromString(hex));}}
  async Task Scan() {
   try {
    devices=await Task.Run(()=>Hid.Enumerate());
    if(aura==null){Find<StackPanel>("Devices").Children.Clear();Card("Your lighting","Connect to discover OpenRGB devices and the VIA keyboard.",false);Card("ROG Swift PG34WCDN","Direct adapter tested separately · not controlled in this SDK build",false);}
    Find<TextBox>("Diagnostics").Text="Local OpenRGB SDK: 127.0.0.1:6742.\r\nOpenRGB owns its controllers. The keyboard uses only its dedicated VIA raw-HID interface.\r\n\r\n"+String.Join("\r\n",devices.Where(d=>d.Vid==0x0B05||d.Vid==0x320F||d.Vid==0x1B1C).Select(d=>d.ToString()).ToArray());
    if(Find<TextBlock>("StateTitle").Text=="Discovering your lighting")State("Ready to connect","Connect OpenRGB devices and your keyboard lighting.");
   }catch(Exception e){State("Discovery needs attention",e.Message);}
  }
  void Card(string title,string detail,bool unused){var stack=new StackPanel();stack.Children.Add(new TextBlock {Text=title,FontSize=13,FontWeight=FontWeights.Medium});stack.Children.Add(new TextBlock {Text=detail,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176)),Margin=new Thickness(0,7,0,0)});Find<StackPanel>("Devices").Children.Add(new Border {Background=new SolidColorBrush(Color.FromRgb(32,35,40)),CornerRadius=new CornerRadius(14),Padding=new Thickness(17),Margin=new Thickness(0,0,0,10),Child=stack});}
  void RenderDevices(bool restore) {
   Find<StackPanel>("Devices").Children.Clear();zones.Clear();deviceChecks.Clear();var sdk=aura as LightingHub;
   foreach(var group in aura.Zones.GroupBy(z=>z.DeviceName)){
    var stack=new StackPanel();var header=new CheckBox {Content=new TextBlock {Text=group.Key,TextWrapping=TextWrapping.Wrap},FontWeight=FontWeights.Medium,FontSize=12};stack.Children.Add(header);deviceChecks[group.Key]=header;
    var members=new List<CheckBox>();bool first=zones.Count==0;
    foreach(var zone in group){var check=new CheckBox {Content=zone.Name+(zone.Name.StartsWith("Addressable")||zone.Count==0?"":(" · "+zone.Count+(zone.Count==1?" LED":" LEDs"))),IsChecked=restore&&settings.Last!=null?settings.Last.Zones.Contains(zone.Key):first,FontSize=11,Margin=new Thickness(16,5,0,3)};zones.Add(zone,check);members.Add(check);stack.Children.Add(check);check.Click+=(s,e)=>{header.IsChecked=members.All(x=>x.IsChecked==true);SelectionChanged();};}
    header.IsChecked=members.All(x=>x.IsChecked==true);header.Click+=(s,e)=>{foreach(var c in members)c.IsChecked=header.IsChecked==true;SelectionChanged();};
    Find<StackPanel>("Devices").Children.Add(new Border {Background=new SolidColorBrush(Color.FromRgb(32,35,40)),CornerRadius=new CornerRadius(14),Padding=new Thickness(16),Margin=new Thickness(0,0,0,12),Child=stack});
   }
   if(!aura.Zones.Any(z=>z.DeviceName=="GMMK Pro ISO"))Card("GMMK Pro ISO",sdk.Notes.FirstOrDefault(n=>n.StartsWith("Keyboard:")||n.StartsWith("VIA keyboard"))??"Not available for VIA control",false);
   if(!sdk.Devices.Any(d=>d.Type==1))Card("G.Skill DDR5","Not detected by OpenRGB · checking SMBus access",false);
   Card("GPU waterblock","Lighting is connected to a motherboard ARGB header. GPU onboard LEDs are disconnected.",false);Card("Monitor Aura","Direct adapter available for later integration",false);
   SelectionChanged();
  }
  void SelectionChanged(){foreach(var header in deviceChecks)header.Value.IsChecked=zones.Where(z=>z.Key.DeviceName==header.Key).All(z=>z.Value.IsChecked==true);var sdk=aura as LightingHub;var chosen=zones.Where(z=>z.Value.IsChecked==true).Select(z=>z.Key).ToArray();Find<RadioButton>("BreatheMode").IsEnabled=sdk!=null&&sdk.Supports(chosen,"Breathing");Find<RadioButton>("CycleMode").IsEnabled=sdk!=null&&sdk.Supports(chosen,"Spectrum Cycle");if((Find<RadioButton>("BreatheMode").IsChecked==true&&!Find<RadioButton>("BreatheMode").IsEnabled)||(Find<RadioButton>("CycleMode").IsChecked==true&&!Find<RadioButton>("CycleMode").IsEnabled))Find<RadioButton>("StaticMode").IsChecked=true;}
  async Task Connect(bool restore) {
   if(!await operation.WaitAsync(0))return;
   try {busy=true;Find<Button>("ConnectButton").IsEnabled=false;Disconnect();
    if(Process.GetProcessesByName("SignalRgb").Length>0)throw new IOException("Pause SignalRGB lighting before using OpenRGB.");
    aura=new LightingHub();await aura.DiscoverAsync();sessionConnected=true;RenderDevices(restore);
    Find<Button>("ApplyButton").IsEnabled=zones.Count>0;Find<Button>("ConnectButton").Content="Disconnect";
    State("Your devices, together",zones.Select(z=>z.Key.DeviceName).Distinct().Count()+" lighting devices ready · local control.");
    var sdk=(LightingHub)aura;Find<TextBox>("Diagnostics").Text+="\r\n\r\n"+aura.Firmware+"\r\n"+String.Join("\r\n",sdk.Devices.Select(d=>d.Name+" · "+d.Version+" · "+(d.Allowed?"enabled":"excluded from EmberRGB writes")).ToArray())+"\r\n"+String.Join("\r\n",sdk.Notes);
   }catch(Exception e){Disconnect();State("Backend is unavailable",e.Message);}
   finally{busy=false;Find<Button>("ConnectButton").IsEnabled=true;operation.Release();}
   if(restore && aura!=null){LoadPreset(settings.Last);await Apply(true);}
  }
  void Disconnect(){if(aura!=null){aura.Dispose();aura=null;}zones.Clear();deviceChecks.Clear();Find<StackPanel>("Zones").Children.Clear();Find<Border>("ZonesCard").Visibility=Visibility.Collapsed;Find<Button>("ApplyButton").IsEnabled=false;Find<Button>("ConnectButton").Content="Connect lighting";}
  LightingPreset ReadPreset(){string hex=Find<TextBox>("Hex").Text.Trim();if(!Regex.IsMatch(hex,"^#[0-9A-Fa-f]{6}$"))throw new IOException("Enter a six-digit hex colour, such as #F39485.");return new LightingPreset {Name=Find<TextBox>("PresetName").Text.Trim(),Colour=hex.ToUpperInvariant(),Brightness=(int)Find<Slider>("Brightness").Value,Mode=Find<RadioButton>("BreatheMode").IsChecked==true?2:Find<RadioButton>("CycleMode").IsChecked==true?4:1,Zones=zones.Where(z=>z.Value.IsChecked==true).Select(z=>z.Key.Key).ToList()};}
  async Task Apply(bool restore) {
   if(!await operation.WaitAsync(0))return;
   try{busy=true;Find<Button>("ApplyButton").IsEnabled=false;if(aura==null)throw new IOException("Connect lighting before applying a colour.");
    var p=ReadPreset();var colour=(Color)ColorConverter.ConvertFromString(p.Colour);double scale=p.Brightness/100.0;
    await aura.ApplyAsync(zones.Where(z=>z.Value.IsChecked==true).Select(z=>z.Key),(byte)Math.Round(colour.R*scale),(byte)Math.Round(colour.G*scale),(byte)Math.Round(colour.B*scale),p.Mode);
    settings.Last=p;settings.Save();State(restore?"Your lighting is restored":"A little more you.","Lighting settings read back correctly. No frames are streamed by EmberRGB.");
   }catch(Exception e){State("Lighting was not applied",e.Message);if(e is IOException || e is ObjectDisposedException)Disconnect();}
   finally{busy=false;Find<Button>("ApplyButton").IsEnabled=aura!=null;operation.Release();}
  }
  async Task ApplyOff(){if(!await operation.WaitAsync(0))return;try{if(aura==null)throw new IOException("Connect lighting first.");await aura.ApplyAsync(zones.Where(z=>z.Value.IsChecked==true).Select(z=>z.Key),0,0,0,0);State("Selected lighting is off","Use Apply to bring your colour back.");}catch(Exception e){State("Lighting was not changed",e.Message);}finally{operation.Release();}}
  void SavePreset(){try{var p=ReadPreset();if(p.Name.Length==0)throw new IOException("Give your preset a name.");if(settings.Presets.Count>=100)throw new IOException("The 100 preset limit has been reached.");settings.Presets.RemoveAll(x=>String.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase));settings.Presets.Add(p);settings.Save();RefreshPresets();State("Favourite saved",p.Name+" is saved on this computer. Apply it when you are ready.");}catch(Exception e){State("Preset was not saved",e.Message);}}
  void SaveSettings(){try{settings.Save();}catch(Exception e){State("Settings could not be saved",e.Message);}}
  void LoadPreset(LightingPreset p){if(p==null)return;Find<TextBox>("Hex").Text=p.Colour;Find<Slider>("Brightness").Value=p.Brightness;Find<TextBox>("PresetName").Text=p.Name;Find<RadioButton>("StaticMode").IsChecked=p.Mode==1||p.Mode==0;Find<RadioButton>("BreatheMode").IsChecked=p.Mode==2;Find<RadioButton>("CycleMode").IsChecked=p.Mode==4;foreach(var z in zones)z.Value.IsChecked=p.Zones.Contains(z.Key.Key);SelectionChanged();}
  void RefreshPresets(){var panel=Find<WrapPanel>("Presets");panel.Children.Clear();foreach(var p in settings.Presets){var b=new Button {Content=p.Name,Margin=new Thickness(0,0,7,7),Padding=new Thickness(10,6,10,6)};b.Click+=(s,e)=>LoadPreset(p);panel.Children.Add(b);}}
  IntPtr Message(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){if(msg==0x218 && wParam.ToInt32()==4){reconnect.Stop();Disconnect();}else if(msg==0x219 || (msg==0x218 && (wParam.ToInt32()==7||wParam.ToInt32()==18))){reconnect.Stop();reconnect.Start();}return IntPtr.Zero;}
  void Quit(){if(busy){State("Finishing a lighting command","Wait a moment, then choose Quit again.");return;}quitting=true;reconnect.Stop();Disconnect();tray.Visible=false;tray.Dispose();window.Close();Application.Current.Shutdown();}
 }
}
