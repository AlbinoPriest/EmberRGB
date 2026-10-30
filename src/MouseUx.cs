using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB {
 public sealed partial class App {
  MouseState mouseState;
  bool mouseSync;
  int mouseGeneration;
  readonly Dictionary<int,RadioButton> mouseRates=new Dictionary<int,RadioButton>();
  void ConfigureMouse() {
   Find<Button>("MouseNav").Click+=async(s,e)=>{
    HideMonitoring();HideAmbient();
    Find<Grid>("LightingPage").Visibility=Visibility.Collapsed;Find<ScrollViewer>("LightingScroll").Visibility=Visibility.Collapsed;
    Find<ScrollViewer>("SettingsPage").Visibility=Visibility.Collapsed;
    Find<Border>("LightingStatus").Visibility=Visibility.Collapsed;
    Find<Border>("ApplyBar").Visibility=Visibility.Collapsed;
    Find<ScrollViewer>("MousePage").Visibility=Visibility.Visible;
    Find<Border>("MouseApplyBar").Visibility=Visibility.Visible;
    Find<TextBlock>("PageTitle").Text="Your mouse, your way.";Navigation("MouseNav");
    if(mouseState==null)await RefreshMouse();else MouseDraft();
   };
   Find<Button>("MouseRefresh").Click+=async(s,e)=>await RefreshMouse();
   Find<Button>("MouseApply").Click+=async(s,e)=>await ApplyMouse();
   foreach(int hz in RazerProtocol.PollingRates) {
    var choice=new RadioButton{Content=hz+" Hz",GroupName="MousePolling",Padding=new Thickness(0),Margin=new Thickness(0,0,7,8),Style=(Style)window.FindResource(typeof(RadioButton))};
    choice.Checked+=(s,e)=>MouseDraft();mouseRates.Add(hz,choice);Find<WrapPanel>("MouseRates").Children.Add(choice);
   }
   Find<TextBox>("MouseDpiX").TextChanged+=(s,e)=>{if(!mouseSync&&Find<CheckBox>("MouseLinkDpi").IsChecked==true)Find<TextBox>("MouseDpiY").Text=Find<TextBox>("MouseDpiX").Text;MouseDraft();};
   Find<TextBox>("MouseDpiY").TextChanged+=(s,e)=>MouseDraft();
   Find<TextBox>("MouseIdle").TextChanged+=(s,e)=>MouseDraft();
   Find<CheckBox>("MouseLinkDpi").Click+=(s,e)=>{bool linked=Find<CheckBox>("MouseLinkDpi").IsChecked==true;Find<TextBox>("MouseDpiY").IsEnabled=!linked;if(linked)Find<TextBox>("MouseDpiY").Text=Find<TextBox>("MouseDpiX").Text;MouseDraft();};
  }
  void Navigation(string active) {
   foreach(string name in new[]{"MonitoringNav","SpecsNav","LightingNav","AmbientNav","MouseNav","SettingsNav"})Find<Button>(name).Background=name==active?new SolidColorBrush(Color.FromRgb(65,50,54)):Brushes.Transparent;
   Find<TextBlock>("PageHeading").Text=active=="MonitoringNav"?"Monitoring":active=="SpecsNav"?"System specs":active=="LightingNav"?"Device lighting":active=="AmbientNav"?"Ambient lighting":active=="MouseNav"?"Mouse":"Preferences";
  }
  bool MouseValues(out int x,out int y,out int hz,out int idle) {
   x=y=hz=idle=0;decimal minutes;
   if(!Int32.TryParse(Find<TextBox>("MouseDpiX").Text,out x)||x<100||x>35000||!Int32.TryParse(Find<TextBox>("MouseDpiY").Text,out y)||y<100||y>35000)return false;
   hz=mouseRates.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).FirstOrDefault();
   if(!Decimal.TryParse(Find<TextBox>("MouseIdle").Text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out minutes)||minutes<1||minutes>15)return false;
   idle=(int)Math.Round(minutes*60,MidpointRounding.AwayFromZero);return hz!=0;
  }
  void MouseDraft() {
   if(mouseSync)return;
   int x,y,hz,idle;bool valid=MouseValues(out x,out y,out hz,out idle);
   bool changed=mouseState!=null&&(x!=mouseState.DpiX||y!=mouseState.DpiY||hz!=mouseState.Polling||idle!=mouseState.IdleSeconds);
   Find<Button>("MouseApply").IsEnabled=!busy&&mouseState!=null&&valid&&changed;
   Find<Button>("MouseRefresh").IsEnabled=!busy;
   Find<StackPanel>("MouseInputs").IsEnabled=!busy&&mouseState!=null;
   Find<TextBlock>("MouseSummary").Text=mouseState==null?"Refresh to read your mouse settings.":!valid?"Check your settings":changed?"Mouse settings ready to apply":"Your mouse is up to date";
   Find<TextBlock>("MouseHint").Text=mouseState==null?"Your existing settings stay as they are.":!valid?"DPI: 100–35,000. Sleep: 1–15 minutes.":changed?"Changes take effect when you apply them.":"No background mouse service is needed.";
   UpdateTrayQuick();
  }
  void RenderMouse(MouseState state) {
   mouseState=state;mouseSync=true;
   quickMouse=new QuickMouseState{Polling=state.Polling,BatteryRaw=state.BatteryRaw,Charging=state.Charging,ChargeKnown=state.ChargeKnown};quickMouseError=null;
   Find<TextBox>("MouseDpiX").Text=state.DpiX.ToString();Find<TextBox>("MouseDpiY").Text=state.DpiY.ToString();
   Find<CheckBox>("MouseLinkDpi").IsChecked=state.DpiX==state.DpiY;Find<TextBox>("MouseDpiY").IsEnabled=state.DpiX!=state.DpiY;
   Find<TextBox>("MouseIdle").Text=(state.IdleSeconds/60m).ToString("0.##",CultureInfo.CurrentCulture);
   mouseRates[state.Polling].IsChecked=true;
   Find<TextBlock>("MouseBattery").Text=state.BatteryRaw<0?"—":state.BatteryPercent+"%";
   Find<TextBlock>("MouseConnection").Text="Wireless · Firmware "+state.Firmware+" · "+(!state.ChargeKnown?"Charging status unavailable":state.Charging?"Charging":"On battery");
   Find<TextBlock>("MouseStatus").Text=state.Notes.Count==0?"Read from your mouse at "+DateTime.Now.ToString("t")+". Refresh for a new battery reading.":"Settings ready. "+String.Join(" ",state.Notes);
   Find<TextBlock>("MouseDetails").Text="Reported active stage: "+(state.ActiveStage==0?"unavailable":state.ActiveStage.ToString())+". Low-battery threshold: "+(state.LowBatteryRaw<0?"unavailable":Math.Round(state.LowBatteryRaw*100.0/255)+"% (read-only)")+".\nDPI, polling and sleep settings retained after closing the control connection in testing. Power-cycle persistence is not yet verified. Button remapping, macros and calibration are not included.";
   var stages=Find<WrapPanel>("MouseStages");stages.Children.Clear();
   if(state.StageX.Length==0)stages.Children.Add(new TextBlock{Text="Stage table unavailable. Refresh to try again.",FontSize=12});
   for(int i=0;i<state.StageX.Length;i++)stages.Children.Add(new Border{CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromRgb(41,45,51)),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,8,8),Child=new TextBlock{Text=(i+1)+" · "+state.StageX[i]+(state.StageX[i]==state.StageY[i]?" DPI":" / "+state.StageY[i]+" DPI"),FontSize=12}});
   mouseSync=false;MouseDraft();
  }
  void InvalidateMouse() {
   mouseGeneration++;mouseState=null;
   quickMouse=null;quickMouseError="Devices changed. Refresh the mouse.";
   Find<TextBlock>("MouseBattery").Text="—";
   Find<TextBlock>("MouseStatus").Text="Devices changed or Windows resumed. Refresh before changing mouse settings.";
   MouseDraft();
  }
  async Task RefreshMouse() {
   if(!await operation.WaitAsync(0))return;int generation=mouseGeneration;
   try {
    busy=true;SelectionChanged();MouseDraft();Find<TextBlock>("MouseStatus").Text="Reading your mouse…";
    var state=await Task.Run(()=>{using(var mouse=new RazerMouse())return mouse.ReadState();});
    if(generation!=mouseGeneration)throw new IOException("Devices changed while reading. Refresh your mouse again.");
    RenderMouse(state);
   }catch(Exception e){mouseState=null;Find<TextBlock>("MouseBattery").Text="—";Find<TextBlock>("MouseConnection").Text=e is RazerReplyException?"Wireless receiver detected · Waiting for mouse settings":"Mouse settings unavailable";Find<TextBlock>("MouseStatus").Text=e.GetBaseException().Message;}
   finally{busy=false;SelectionChanged();MouseDraft();operation.Release();}
  }
  async Task ApplyMouse() {
   int x,y,hz,idle;if(mouseState==null||!MouseValues(out x,out y,out hz,out idle))return;
   if(!await operation.WaitAsync(0))return;var before=mouseState;int generation=mouseGeneration;
   try {
    busy=true;SelectionChanged();MouseDraft();Find<TextBlock>("MouseStatus").Text="Applying and checking your settings…";
    var state=await Task.Run(()=>{using(var mouse=new RazerMouse()) {
     var current=mouse.ReadState();
     if(current.DpiX!=before.DpiX||current.DpiY!=before.DpiY||current.Polling!=before.Polling||current.IdleSeconds!=before.IdleSeconds)throw new IOException("Your settings changed elsewhere. Refresh before applying your changes.");
     if(x!=before.DpiX||y!=before.DpiY)mouse.SetDpi(x,y);
     if(hz!=before.Polling)mouse.SetPolling(hz);
     if(idle!=before.IdleSeconds)mouse.SetIdle(idle);
     var confirmed=mouse.ReadState();
     if(confirmed.DpiX!=x||confirmed.DpiY!=y||confirmed.Polling!=hz||confirmed.IdleSeconds!=idle)throw new IOException("Final mouse settings did not match the requested values.");
     return confirmed;
    }});
    if(generation!=mouseGeneration)throw new IOException("Devices changed during the update. Refresh to check the current settings.");
    RenderMouse(state);Find<TextBlock>("MouseStatus").Text="Settings applied and confirmed by the mouse. You can close EmberRGB.";
   }catch(Exception e){mouseState=null;Find<TextBlock>("MouseStatus").Text=e.GetBaseException().Message+" Some settings may already have changed; refresh to check.";}
   finally{busy=false;SelectionChanged();MouseDraft();operation.Release();}
  }
 }
}
