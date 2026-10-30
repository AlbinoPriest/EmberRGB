using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AmbientLite.Control;
using Forms=System.Windows.Forms;

namespace EmberRGB {
 public sealed partial class App {
  Window quickWindow;DispatcherTimer quickClickDelay;DateTime ignoreQuickUntil;bool quickReading,quickBuilt;
  System.Drawing.Point quickAnchor;
  QuickMouseState quickMouse;string quickMouseError;
  readonly Dictionary<string,Button> quickDeviceColours=new Dictionary<string,Button>(),quickAmbientColours=new Dictionary<string,Button>();
  readonly Dictionary<int,Button> quickMouseRates=new Dictionary<int,Button>();
  static readonly string[] QuickColourNames={"Coral","Candlelight","Sage","Mist","Lavender","Orange","White"};
  static readonly string[] QuickColourHex={"#F39485","#FFD5A0","#A6C6AD","#A7C8DE","#B7A6D9","#FF7A25","#FFFFFF"};
  T Quick<T>(string name)where T:class{return quickWindow.FindName(name)as T;}
  T QuickName<T>(T element,string name)where T:FrameworkElement{element.Name=name;quickWindow.RegisterName(name,element);return element;}
  TextBlock QuickText(string text,int size=12){return new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap};}
  TextBlock QuickNote(string name){return QuickName(new TextBlock{FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176)),Margin=new Thickness(0,5,0,10),TextWrapping=TextWrapping.Wrap},name);}
  Button QuickButton(string name,string text,Action action){var b=QuickName(new Button{Content=text,Padding=new Thickness(12,8,12,8),FontSize=12,Background=Brushes.Transparent},name);b.Click+=(s,e)=>action();return b;}
  Border QuickCard(UIElement child){return new Border{Background=new SolidColorBrush(Color.FromRgb(32,35,40)),CornerRadius=new CornerRadius(14),Padding=new Thickness(14),Margin=new Thickness(0,0,0,10),Child=child};}
  StackPanel QuickRow(params UIElement[] items){var row=new StackPanel{Orientation=Orientation.Horizontal};foreach(var item in items)row.Children.Add(item);return row;}
  WrapPanel QuickColours(string name,Dictionary<string,Button> buttons,Func<string,Task> choose,bool isAmbient){
   var row=QuickName(new WrapPanel{Margin=new Thickness(0,0,0,9)},name);
   for(int i=0;i<QuickColourNames.Length;i++){
    string hex=QuickColourHex[i],label=QuickColourNames[i];
    var dot=new System.Windows.Shapes.Ellipse{Width=18,Height=18,Fill=(Brush)new BrushConverter().ConvertFromString(hex)};
    var button=new Button{Content=dot,Width=35,Height=33,Padding=new Thickness(0),Margin=new Thickness(0,0,6,0),Background=Brushes.Transparent,ToolTip=label+" · "+hex+(isAmbient?"\nApply in static mode":"\nApply to selected devices")};
    System.Windows.Automation.AutomationProperties.SetName(button,"Apply "+label+(isAmbient?" to ambient lighting":" to selected devices"));
    button.Click+=async(s,e)=>await choose(hex);buttons.Add(hex,button);row.Children.Add(button);
   }
   return row;
  }
  void SetupTrayQuick(){
   Find<Button>("QuickAccess").Click+=(s,e)=>OpenTrayQuick();
   quickClickDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime)};
   quickClickDelay.Tick+=(s,e)=>{quickClickDelay.Stop();ToggleTrayQuick();};
   tray.MouseClick+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>{if(DateTime.UtcNow<ignoreQuickUntil)return;if(e.Button==Forms.MouseButtons.Right){quickClickDelay.Stop();ToggleTrayQuick();}else if(e.Button==Forms.MouseButtons.Left){quickClickDelay.Stop();quickClickDelay.Start();}}));
   tray.MouseDoubleClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)window.Dispatcher.BeginInvoke(new Action(()=>{ignoreQuickUntil=DateTime.UtcNow.AddMilliseconds(Forms.SystemInformation.DoubleClickTime);quickClickDelay.Stop();Show();}));};
   window.Closed+=(s,e)=>{quickClickDelay.Stop();if(quickWindow!=null)quickWindow.Close();};
  }
  void HideTrayQuick(){if(quickWindow!=null)quickWindow.Hide();}
  void ToggleTrayQuick(){if(quickWindow!=null&&quickWindow.IsVisible)HideTrayQuick();else OpenTrayQuick();}
  void BuildTrayQuick(){
   quickWindow=new Window{Title="EmberRGB quick access",Width=400,SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,Foreground=new SolidColorBrush(Color.FromRgb(241,237,232)),FontFamily=new FontFamily("Segoe UI"),ShowInTaskbar=false,Topmost=true,UseLayoutRounding=true};
   NameScope.SetNameScope(quickWindow,new NameScope());quickWindow.Resources.MergedDictionaries.Add(window.Resources);
   quickWindow.Deactivated+=(s,e)=>HideTrayQuick();quickWindow.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){HideTrayQuick();e.Handled=true;}};quickWindow.SizeChanged+=(s,e)=>{if(quickWindow.IsVisible)PlaceTrayQuick();};
   var grid=new Grid();for(int i=0;i<3;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var heading=new Grid{Margin=new Thickness(0,0,0,14)};var brand=new StackPanel();brand.Children.Add(QuickText("EmberRGB",19));brand.Children.Add(new TextBlock{Text="A little control, close at hand.",FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176)),Margin=new Thickness(0,4,40,0)});heading.Children.Add(brand);
   var close=QuickButton("QuickClose","×",HideTrayQuick);close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;close.Padding=new Thickness(10,3,10,3);System.Windows.Automation.AutomationProperties.SetName(close,"Close quick access");heading.Children.Add(close);grid.Children.Add(heading);
   var body=new StackPanel();var scroll=QuickName(new ScrollViewer{Style=(Style)window.FindResource(typeof(ScrollViewer)),Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=560},"QuickBody");Grid.SetRow(scroll,1);grid.Children.Add(scroll);

   var lighting=new StackPanel();lighting.Children.Add(QuickText("Device lighting",14));lighting.Children.Add(QuickNote("QuickTargets"));
   lighting.Children.Add(QuickColours("QuickDeviceColours",quickDeviceColours,QuickDeviceColour,false));
   var presets=QuickButton("QuickPresetToggle","Presets ▾",()=>{var area=Quick<ScrollViewer>("QuickPresetArea");bool open=area.Visibility!=Visibility.Visible;area.Visibility=open?Visibility.Visible:Visibility.Collapsed;Quick<Button>("QuickPresetToggle").Content=open?"Presets ▴":"Presets ▾";});presets.Margin=new Thickness(0,0,8,0);
   lighting.Children.Add(QuickRow(presets,QuickButton("QuickOff","Turn off",async()=>await ApplyOff())));
   lighting.Children.Add(QuickName(new ScrollViewer{Style=(Style)window.FindResource(typeof(ScrollViewer)),Content=QuickName(new WrapPanel(),"QuickPresets"),MaxHeight=94,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed,Margin=new Thickness(0,8,0,0)},"QuickPresetArea"));
   var hint=QuickNote("QuickLightingHint");hint.FontSize=10;hint.Margin=new Thickness(0,9,0,0);lighting.Children.Add(hint);body.Children.Add(QuickName(QuickCard(lighting),"QuickDeviceCard"));

   var ambientPanel=new StackPanel();ambientPanel.Children.Add(QuickText("Ambient lighting",14));ambientPanel.Children.Add(QuickNote("QuickAmbientStatus"));
   var solid=QuickButton("QuickAmbientStatic","Static",async()=>await QuickAmbientChange("static",null));solid.Margin=new Thickness(0,0,7,0);
   var screen=QuickButton("QuickAmbientScreen","Screen sync",async()=>await QuickAmbientChange("screen",null));
   var modes=QuickRow(solid,screen);modes.Margin=new Thickness(0,0,0,10);ambientPanel.Children.Add(modes);
   ambientPanel.Children.Add(QuickColours("QuickAmbientColours",quickAmbientColours,hex=>QuickAmbientChange("static",hex),true));
   var toggle=QuickButton("QuickAmbientToggle","Pause",async()=>await QuickAmbientPlayback());toggle.Margin=new Thickness(0,0,7,0);
   ambientPanel.Children.Add(QuickRow(toggle,QuickButton("QuickAmbientOpen","Full controls",()=>{Show();Find<Button>("AmbientNav").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));})));body.Children.Add(QuickCard(ambientPanel));

   var mousePanel=new StackPanel();var mouseHeader=new Grid();mouseHeader.Children.Add(QuickText("Viper V3 Pro",14));
   var battery=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
   var icon=new Grid{Width=28,Height=14,Margin=new Thickness(0,0,7,0)};icon.Children.Add(new Border{BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(178,176,176)),CornerRadius=new CornerRadius(3),Width=25,Height=13,HorizontalAlignment=HorizontalAlignment.Left});
   icon.Children.Add(QuickName(new Border{Width=0,Height=7,CornerRadius=new CornerRadius(1),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,0,0),Background=new SolidColorBrush(Color.FromRgb(243,148,133))},"QuickMouseBatteryFill"));
   icon.Children.Add(new Border{Width=2,Height=5,Background=new SolidColorBrush(Color.FromRgb(178,176,176)),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(1)});
   battery.Children.Add(icon);battery.Children.Add(QuickName(QuickText("—",12),"QuickMouseBattery"));mouseHeader.Children.Add(battery);mousePanel.Children.Add(mouseHeader);
   mousePanel.Children.Add(QuickNote("QuickMouseStatus"));var rates=QuickName(new WrapPanel{Margin=new Thickness(0,0,0,9)},"QuickMouseRates");
   foreach(int rate in RazerProtocol.PollingRates){int chosen=rate;string label=rate>=1000?(rate/1000)+"k":rate.ToString();var button=new Button{Content=label,MinWidth=42,Padding=new Thickness(7,7,7,7),Margin=new Thickness(0,0,6,0),FontSize=11,Background=Brushes.Transparent,ToolTip="Set polling rate to "+rate+" Hz"};System.Windows.Automation.AutomationProperties.SetName(button,"Set polling rate "+rate+" Hz");button.Click+=async(s,e)=>await QuickSetPolling(chosen);quickMouseRates.Add(rate,button);rates.Children.Add(button);}mousePanel.Children.Add(rates);
   var refresh=QuickButton("QuickMouseRefresh","Refresh",async()=>await QuickRefreshMouse());refresh.FontSize=11;refresh.Padding=new Thickness(10,6,10,6);refresh.HorizontalAlignment=HorizontalAlignment.Left;System.Windows.Automation.AutomationProperties.SetName(refresh,"Refresh mouse battery and polling rate");mousePanel.Children.Add(refresh);body.Children.Add(QuickCard(mousePanel));

   var footer=new Grid{Margin=new Thickness(0,4,0,0)};var openApp=QuickButton("QuickOpen","Open EmberRGB",Show);openApp.HorizontalAlignment=HorizontalAlignment.Left;footer.Children.Add(openApp);var quit=QuickButton("QuickQuit","Quit",()=>{HideTrayQuick();Quit();});quit.HorizontalAlignment=HorizontalAlignment.Right;footer.Children.Add(quit);Grid.SetRow(footer,2);grid.Children.Add(footer);
   quickWindow.Content=new Border{CornerRadius=new CornerRadius(18),BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(66,70,78)),Background=new SolidColorBrush(Color.FromRgb(23,25,28)),Padding=new Thickness(18),Child=grid};quickBuilt=true;
  }
  void PopulateQuickPresets(){
   var presets=Quick<WrapPanel>("QuickPresets");presets.Children.Clear();
   foreach(var preset in settings.Presets){var chosen=preset;var label=new TextBlock{Text=preset.Name,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=260};var b=new Button{Content=label,MaxWidth=290,FontSize=11,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,7,6),Background=Brushes.Transparent,ToolTip=preset.Name+" · Apply to its saved devices"};System.Windows.Automation.AutomationProperties.SetName(b,"Apply preset "+preset.Name);b.Click+=async(s,e)=>{if(busy)return;if(aura==null)await Connect(false);if(aura!=null){LoadPreset(chosen);await Apply(false);}UpdateTrayQuick();};presets.Children.Add(b);}
   if(presets.Children.Count==0)presets.Children.Add(QuickText("Save presets in the full app.",11));
  }
  void SelectQuickDeviceColour(string hex){draftOff=false;Find<RadioButton>("StaticMode").IsChecked=true;Find<TextBox>("Hex").Text=hex;DraftChanged();}
  async Task QuickDeviceColour(string hex){if(busy||aura==null)return;SelectQuickDeviceColour(hex);await Apply(false);}
  internal static Options QuickAmbientOptions(Options current,string mode,string colour){
   if(mode!="screen"&&mode!="static")throw new ArgumentException("Unknown ambient mode.");
   var options=Wire.Decode<Options>(Wire.Encode(current));options.Mode=mode;
   if(colour!=null){if(!System.Text.RegularExpressions.Regex.IsMatch(colour,"^#[0-9a-fA-F]{6}$"))throw new ArgumentException("Invalid quick colour.");options.Colour=colour.ToUpperInvariant();}
   return options;
  }
  async Task QuickAmbientChange(string mode,string colour){
   if(ambient==null||!await operation.WaitAsync(0))return;CancelAmbientLive();
   try{busy=true;SelectionChanged();AmbientDraft();var current=await AmbientCall("status");var reply=await Wire.Call(new Request{Command="apply",Settings=QuickAmbientOptions(current.Settings,mode,colour),ExpectedKey=current.SettingsKey});if(!reply.Ok)throw new IOException(reply.Error);if(!reply.Running)reply=await AmbientReady(await AmbientCall("start"));RenderAmbient(reply);}
   catch(Exception e){ambient=null;Find<TextBlock>("AmbientDetail").Text=e.GetBaseException().Message+" Refresh before repeating a change.";}
   finally{busy=false;operation.Release();SelectionChanged();AmbientDraft();UpdateTrayQuick();}
  }
  async Task QuickAmbientPlayback(){
   if(ambient==null||!await operation.WaitAsync(0))return;CancelAmbientLive();
   try{busy=true;SelectionChanged();AmbientDraft();var current=await AmbientCall("status");RenderAmbient(await AmbientReady(await AmbientCall(current.Running?"pause":"start")));}
   catch(Exception e){ambient=null;Find<TextBlock>("AmbientDetail").Text=e.GetBaseException().Message;}
   finally{busy=false;operation.Release();SelectionChanged();AmbientDraft();}
  }
  async Task ReadQuickMouse(){
   int generation=mouseGeneration;
   try{var state=await Task.Run(()=>{using(var mouse=new RazerMouse())return mouse.ReadQuickState();});if(generation!=mouseGeneration)throw new IOException("Devices changed. Refresh the mouse.");quickMouse=state;quickMouseError=null;}
   catch(Exception e){quickMouse=null;quickMouseError=e.GetBaseException().Message;}
  }
  async Task QuickRefreshMouse(){
   if(!await operation.WaitAsync(0))return;
   try{quickReading=true;busy=true;SelectionChanged();AmbientDraft();await ReadQuickMouse();}
   finally{quickReading=false;busy=false;operation.Release();SelectionChanged();AmbientDraft();UpdateTrayQuick();}
  }
  async Task QuickSetPolling(int rate){
   if(quickMouse==null||!await operation.WaitAsync(0))return;
   int generation=mouseGeneration;
   var pendingMouse=mousePending;CancelPendingMouseChange();try{busy=true;SelectionChanged();AmbientDraft();quickMouse=await Task.Run(()=>{using(var mouse=new RazerMouse()){var current=mouse.ReadQuickState();if(current.Polling!=rate)mouse.SetPolling(rate);var confirmed=mouse.ReadQuickState();if(confirmed.Polling!=rate)throw new IOException("Polling readback did not match.");return confirmed;}});quickMouseError=null;
    if(generation!=mouseGeneration)throw new IOException("Devices changed. Refresh the mouse.");
    if(mouseState!=null){mouseState.Polling=quickMouse.Polling;mouseState.BatteryRaw=quickMouse.BatteryRaw;mouseState.Charging=quickMouse.Charging;mouseState.ChargeKnown=quickMouse.ChargeKnown;bool priorMouseSync=mouseSync;mouseSync=true;try{mouseRates[rate].IsChecked=true;}finally{mouseSync=priorMouseSync;}Find<TextBlock>("MouseBattery").Text=quickMouse.BatteryRaw<0?"—":quickMouse.BatteryPercent+"%";MouseDraft();}
    if(pendingMouse!=null&&mouseState!=null){pendingMouse.Polling=rate;if(!pendingMouse.Matches(mouseState)){mousePending=pendingMouse;mouseLiveTimer.Start();}}
   }catch(Exception){quickMouse=null;quickMouseError="Couldn't confirm polling. Refresh to check the mouse.";}
   finally{busy=false;operation.Release();SelectionChanged();AmbientDraft();MouseDraft();UpdateTrayQuick();}
  }
  async Task ReadQuickAmbient(){
   try{bool preserve=false;if(ambientBaseline!=null)try{preserve=AmbientChanged(AmbientOptions());}catch{preserve=true;}var reply=await AmbientCall("status");RenderAmbient(reply,!preserve);}
   catch(Exception){ambient=null;AmbientDraft();}
  }
  async void OpenTrayQuick(){try{await ShowTrayQuick();}catch(Exception e){HideTrayQuick();if(!quickBuilt){if(quickWindow!=null)quickWindow.Close();quickWindow=null;}State("Quick access couldn't open",e.GetBaseException().Message);}}
  async Task ShowTrayQuick(){
   if(quitting)return;if(quickWindow==null)BuildTrayQuick();quickAnchor=Forms.Cursor.Position;PopulateQuickPresets();UpdateTrayQuick();quickWindow.Opacity=0;quickWindow.Show();quickWindow.UpdateLayout();PlaceTrayQuick();quickWindow.Opacity=1;quickWindow.Activate();
   if(!await operation.WaitAsync(0))return;
   try{quickReading=true;busy=true;SelectionChanged();AmbientDraft();await Task.WhenAll(ReadQuickAmbient(),ReadQuickMouse());}
   finally{quickReading=false;busy=false;operation.Release();SelectionChanged();AmbientDraft();UpdateTrayQuick();}
  }
  static void QuickChoice(Button button,bool selected){button.BorderBrush=new SolidColorBrush(selected?Color.FromRgb(243,148,133):Color.FromRgb(70,75,83));button.Background=selected?new SolidColorBrush(Color.FromRgb(65,50,54)):Brushes.Transparent;}
  void UpdateTrayQuick(){
   if(quickWindow==null||!quickBuilt)return;
   Quick<TextBlock>("QuickTargets").Text=Find<TextBlock>("SelectionSummary").Text;
   Quick<WrapPanel>("QuickDeviceColours").IsEnabled=!busy&&aura!=null&&zones.Values.Any(z=>z.IsChecked==true);
   foreach(var item in quickDeviceColours)QuickChoice(item.Value,!draftOff&&Find<RadioButton>("StaticMode").IsChecked==true&&String.Equals(Find<TextBox>("Hex").Text,item.Key,StringComparison.OrdinalIgnoreCase));
   Quick<Button>("QuickOff").IsEnabled=Find<Button>("OffButton").IsEnabled;Quick<WrapPanel>("QuickPresets").IsEnabled=!busy;
   Quick<TextBlock>("QuickLightingHint").Text=quickReading?"Refreshing quick controls…":busy?"Finishing your changes…":"Colours apply immediately · Current brightness is kept.";
   Quick<TextBlock>("QuickAmbientStatus").Text=ambient==null?"Open Full controls to connect AmbientLite.":(ambient.Running?"Running · ":"Paused · ")+(ambient.Settings.Mode=="static"?"Static colour":"Screen sync");
   foreach(string name in new[]{"QuickAmbientStatic","QuickAmbientScreen"})Quick<Button>(name).IsEnabled=ambient!=null&&!busy;
   QuickChoice(Quick<Button>("QuickAmbientStatic"),ambient!=null&&ambient.Settings.Mode=="static");QuickChoice(Quick<Button>("QuickAmbientScreen"),ambient!=null&&ambient.Settings.Mode=="screen");
   Quick<WrapPanel>("QuickAmbientColours").IsEnabled=ambient!=null&&!busy;
   foreach(var item in quickAmbientColours)QuickChoice(item.Value,ambient!=null&&ambient.Settings.Mode=="static"&&String.Equals(ambient.Settings.Colour,item.Key,StringComparison.OrdinalIgnoreCase));
   Quick<Button>("QuickAmbientToggle").IsEnabled=ambient!=null&&!busy;Quick<Button>("QuickAmbientToggle").Content=ambient!=null&&ambient.Running?"Pause":"Start";Quick<Button>("QuickAmbientOpen").IsEnabled=!busy;
   bool knownBattery=quickMouse!=null&&quickMouse.BatteryRaw>=0;
   Quick<TextBlock>("QuickMouseBattery").Text=knownBattery?quickMouse.BatteryPercent+"%"+(quickMouse.ChargeKnown&&quickMouse.Charging?" · charging":""):"—";
   Quick<Border>("QuickMouseBatteryFill").Width=knownBattery?19.0*quickMouse.BatteryRaw/255:0;
   Quick<TextBlock>("QuickMouseStatus").Text=quickReading?"Reading mouse…":quickMouse==null?(quickMouseError??"Open to refresh battery and polling rate."):"Polling rate · "+quickMouse.Polling+" Hz";
   foreach(var item in quickMouseRates){item.Value.IsEnabled=!busy&&quickMouse!=null;QuickChoice(item.Value,quickMouse!=null&&quickMouse.Polling==item.Key);}
   Quick<Button>("QuickMouseRefresh").IsEnabled=!busy;Quick<Button>("QuickQuit").IsEnabled=!busy;
  }
  void PlaceTrayQuick(){
   var source=PresentationSource.FromVisual(quickWindow);if(source==null||source.CompositionTarget==null)return;var transform=source.CompositionTarget.TransformFromDevice;var area=Forms.Screen.FromPoint(quickAnchor).WorkingArea;Point p=transform.Transform(new Point(quickAnchor.X,quickAnchor.Y)),a=transform.Transform(new Point(area.Left,area.Top)),b=transform.Transform(new Point(area.Right,area.Bottom));
   quickWindow.MaxHeight=Math.Max(180,b.Y-a.Y-16);Quick<ScrollViewer>("QuickBody").MaxHeight=Math.Max(60,quickWindow.MaxHeight-140);
   double w=quickWindow.ActualWidth,h=quickWindow.ActualHeight;quickWindow.Left=Math.Max(a.X+8,Math.Min(p.X-w+24,b.X-w-8));double y=p.Y-h-12;if(y<a.Y+8)y=p.Y+12;quickWindow.Top=Math.Max(a.Y+8,Math.Min(y,b.Y-h-8));
  }
 }
}
