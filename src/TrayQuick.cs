using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace EmberRGB {
 public sealed partial class App {
  Window quickWindow;DispatcherTimer quickClickDelay;DateTime ignoreQuickUntil;bool quickReading,quickBuilt;
  System.Drawing.Point quickAnchor;
  T Quick<T>(string name)where T:class{return quickWindow.FindName(name)as T;}
  T QuickName<T>(T element,string name)where T:FrameworkElement{element.Name=name;quickWindow.RegisterName(name,element);return element;}
  TextBlock QuickText(string text,int size=12){return new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap};}
  Button QuickButton(string name,string text,Action action){var b=QuickName(new Button{Content=text,Padding=new Thickness(12,8,12,8),FontSize=12,Background=Brushes.Transparent},name);b.Click+=(s,e)=>action();return b;}
  Border QuickCard(UIElement child){return new Border{Background=new SolidColorBrush(Color.FromRgb(32,35,40)),CornerRadius=new CornerRadius(13),Padding=new Thickness(14),Margin=new Thickness(0,0,0,10),Child=child};}
  StackPanel QuickRow(params UIElement[] items){var row=new StackPanel{Orientation=Orientation.Horizontal};foreach(var item in items)row.Children.Add(item);return row;}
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
   NameScope.SetNameScope(quickWindow,new NameScope());
   quickWindow.Resources.MergedDictionaries.Add(window.Resources);
   quickWindow.Deactivated+=(s,e)=>HideTrayQuick();quickWindow.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){HideTrayQuick();e.Handled=true;}};quickWindow.SizeChanged+=(s,e)=>{if(quickWindow.IsVisible)PlaceTrayQuick();};
   var grid=new Grid();grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var heading=new Grid{Margin=new Thickness(0,0,0,14)};var brand=new StackPanel();brand.Children.Add(QuickText("EmberRGB",19));brand.Children.Add(new TextBlock{Text="A little control, close at hand.",FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176)),Margin=new Thickness(0,4,40,0)});heading.Children.Add(brand);var close=QuickButton("QuickClose","×",HideTrayQuick);close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;close.Padding=new Thickness(10,3,10,3);System.Windows.Automation.AutomationProperties.SetName(close,"Close quick access");heading.Children.Add(close);grid.Children.Add(heading);
   var body=new StackPanel();var scroll=QuickName(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=560},"QuickBody");Grid.SetRow(scroll,1);grid.Children.Add(scroll);
   var lighting=new StackPanel();lighting.Children.Add(QuickText("Device lighting",14));lighting.Children.Add(QuickName(new TextBlock{FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176)),Margin=new Thickness(0,5,0,10),TextWrapping=TextWrapping.Wrap},"QuickTargets"));
   var brightness=new Grid();brightness.Children.Add(QuickText("Brightness",11));brightness.Children.Add(QuickName(new TextBlock{HorizontalAlignment=HorizontalAlignment.Right,FontSize=11},"QuickBrightnessLabel"));lighting.Children.Add(brightness);
   var slider=QuickName(new Slider{Minimum=0,Maximum=100,TickFrequency=1,Margin=new Thickness(0,3,0,8)},"QuickBrightness");slider.SetBinding(Slider.ValueProperty,new Binding("Value"){Source=Find<Slider>("Brightness"),Mode=BindingMode.TwoWay});System.Windows.Automation.AutomationProperties.SetName(slider,"Device lighting brightness");lighting.Children.Add(slider);
   var apply=QuickButton("QuickApply","Apply colour",async()=>await Apply(false));apply.Background=new SolidColorBrush(Color.FromRgb(243,148,133));apply.Foreground=new SolidColorBrush(Color.FromRgb(36,27,27));apply.Margin=new Thickness(0,0,8,0);lighting.Children.Add(QuickRow(apply,QuickButton("QuickOff","Turn off",async()=>await ApplyOff())));lighting.Children.Add(QuickName(new TextBlock{FontSize=10,Margin=new Thickness(0,9,0,0),TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176))},"QuickLightingHint"));body.Children.Add(QuickCard(lighting));
   var saved=new StackPanel();saved.Children.Add(QuickText("Apply a saved preset",12));saved.Children.Add(QuickName(new WrapPanel{Margin=new Thickness(0,9,0,0)},"QuickPresets"));body.Children.Add(QuickName(QuickCard(saved),"QuickPresetCard"));
   var ambientPanel=new StackPanel();ambientPanel.Children.Add(QuickText("Ambient lighting",14));ambientPanel.Children.Add(QuickName(new TextBlock{FontSize=11,Margin=new Thickness(0,5,0,10),TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(178,176,176))},"QuickAmbientStatus"));
   var ambientBrightness=new Grid();ambientBrightness.Children.Add(QuickText("Brightness",11));ambientBrightness.Children.Add(QuickName(new TextBlock{FontSize=11,HorizontalAlignment=HorizontalAlignment.Right},"QuickAmbientBrightnessLabel"));ambientPanel.Children.Add(ambientBrightness);
   var ambientSlider=QuickName(new Slider{Minimum=0,Maximum=100,TickFrequency=1,Margin=new Thickness(0,3,0,8)},"QuickAmbientBrightness");ambientSlider.SetBinding(Slider.ValueProperty,new Binding("Value"){Source=Find<Slider>("AmbientBrightness"),Mode=BindingMode.TwoWay});System.Windows.Automation.AutomationProperties.SetName(ambientSlider,"Ambient lighting brightness");ambientPanel.Children.Add(ambientSlider);
   var ambientApply=QuickButton("QuickAmbientApply","Apply",async()=>await AmbientCommand("apply"));ambientApply.Margin=new Thickness(0,0,7,0);var toggle=QuickButton("QuickAmbientToggle","Pause",async()=>await AmbientCommand(ambient!=null&&ambient.Running?"pause":"start"));toggle.Margin=new Thickness(0,0,7,0);ambientPanel.Children.Add(QuickRow(ambientApply,toggle,QuickButton("QuickAmbientOpen","Full controls",()=>{Show();Find<Button>("AmbientNav").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));})));body.Children.Add(QuickCard(ambientPanel));
   var footer=new Grid{Margin=new Thickness(0,4,0,0)};var open=QuickButton("QuickOpen","Open EmberRGB",Show);open.HorizontalAlignment=HorizontalAlignment.Left;footer.Children.Add(open);var quit=QuickButton("QuickQuit","Quit",()=>{HideTrayQuick();Quit();});quit.HorizontalAlignment=HorizontalAlignment.Right;footer.Children.Add(quit);Grid.SetRow(footer,2);grid.Children.Add(footer);
   quickWindow.Content=new Border{CornerRadius=new CornerRadius(18),BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(66,70,78)),Background=new SolidColorBrush(Color.FromRgb(23,25,28)),Padding=new Thickness(18),Child=grid};
   quickBuilt=true;
  }
  async void OpenTrayQuick(){
   try{await ShowTrayQuick();}catch(Exception e){HideTrayQuick();if(!quickBuilt){if(quickWindow!=null)quickWindow.Close();quickWindow=null;}State("Quick access couldn't open",e.GetBaseException().Message);}
  }
  async Task ShowTrayQuick(){
   if(quitting)return;if(quickWindow==null)BuildTrayQuick();quickAnchor=Forms.Cursor.Position;
   var presets=Quick<WrapPanel>("QuickPresets");presets.Children.Clear();foreach(var preset in settings.Presets.Take(6)){var chosen=preset;var b=new Button{Content=preset.Name,FontSize=11,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,7,6),Background=Brushes.Transparent,ToolTip="Apply this preset to its saved device selection"};System.Windows.Automation.AutomationProperties.SetName(b,"Apply preset "+preset.Name);b.Click+=async(s,e)=>{if(busy)return;if(aura==null)await Connect(false);if(aura!=null){LoadPreset(chosen);await Apply(false);}UpdateTrayQuick();};presets.Children.Add(b);}Quick<Border>("QuickPresetCard").Visibility=presets.Children.Count==0?Visibility.Collapsed:Visibility.Visible;
   UpdateTrayQuick();quickWindow.Opacity=0;quickWindow.Show();quickWindow.UpdateLayout();PlaceTrayQuick();quickWindow.Opacity=1;quickWindow.Activate();
   if(!await operation.WaitAsync(0))return;
   try{quickReading=true;busy=true;SelectionChanged();AmbientDraft();bool preserve=false;if(ambientBaseline!=null)try{preserve=AmbientChanged(AmbientOptions());}catch{preserve=true;}var reply=await AmbientCall("status");RenderAmbient(reply,!preserve);}
   catch(Exception){ambient=null;AmbientDraft();}
   finally{quickReading=false;busy=false;operation.Release();SelectionChanged();AmbientDraft();UpdateTrayQuick();}
  }
  void UpdateTrayQuick(){
   if(quickWindow==null||!quickBuilt)return;
   Quick<TextBlock>("QuickTargets").Text=Find<TextBlock>("SelectionSummary").Text;
   Quick<TextBlock>("QuickBrightnessLabel").Text=Find<TextBlock>("BrightnessLabel").Text;Quick<Slider>("QuickBrightness").IsEnabled=!busy&&aura!=null&&Find<Slider>("Brightness").IsEnabled;
   Quick<Button>("QuickApply").Content=quickReading?"Please wait…":Find<Button>("ApplyButton").Content;Quick<Button>("QuickApply").IsEnabled=Find<Button>("ApplyButton").IsEnabled;Quick<Button>("QuickOff").IsEnabled=Find<Button>("OffButton").IsEnabled;Quick<TextBlock>("QuickLightingHint").Text=quickReading?"Checking ambient lighting…":busy?"Finishing your changes…":Find<TextBlock>("StateTitle").Text+" · Changes wait for Apply.";
   Quick<WrapPanel>("QuickPresets").IsEnabled=!busy;
   Quick<TextBlock>("QuickAmbientStatus").Text=ambient==null?"Open Full controls to connect AmbientLite.":(ambient.Running?"Running · ":"Paused · ")+(ambient.Settings.Mode=="static"?"Static colour":"Screen sync");Quick<TextBlock>("QuickAmbientBrightnessLabel").Text=ambient==null?"—":Find<TextBlock>("AmbientBrightnessLabel").Text;
   Quick<Slider>("QuickAmbientBrightness").IsEnabled=ambient!=null&&!busy;Quick<Button>("QuickAmbientApply").IsEnabled=Find<Button>("AmbientApply").IsEnabled;Quick<Button>("QuickAmbientToggle").IsEnabled=Find<Button>("AmbientToggle").IsEnabled;Quick<Button>("QuickAmbientToggle").Content=Find<Button>("AmbientToggle").Content;Quick<Button>("QuickAmbientOpen").IsEnabled=!busy;Quick<Button>("QuickQuit").IsEnabled=!busy;
  }
  void PlaceTrayQuick(){
   var source=PresentationSource.FromVisual(quickWindow);if(source==null||source.CompositionTarget==null)return;var transform=source.CompositionTarget.TransformFromDevice;var area=Forms.Screen.FromPoint(quickAnchor).WorkingArea;Point p=transform.Transform(new Point(quickAnchor.X,quickAnchor.Y)),a=transform.Transform(new Point(area.Left,area.Top)),b=transform.Transform(new Point(area.Right,area.Bottom));
   quickWindow.MaxHeight=Math.Max(180,b.Y-a.Y-16);Quick<ScrollViewer>("QuickBody").MaxHeight=Math.Max(60,quickWindow.MaxHeight-140);
   double w=quickWindow.ActualWidth,h=quickWindow.ActualHeight;quickWindow.Left=Math.Max(a.X+8,Math.Min(p.X-w+24,b.X-w-8));double y=p.Y-h-12;if(y<a.Y+8)y=p.Y+12;quickWindow.Top=Math.Max(a.Y+8,Math.Min(y,b.Y-h-8));
  }
 }
}
