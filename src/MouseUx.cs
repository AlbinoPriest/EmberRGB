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
  readonly System.Windows.Threading.DispatcherTimer mouseReconnect = new System.Windows.Threading.DispatcherTimer {
   Interval = TimeSpan.FromMilliseconds(750)
  };
  int mouseGeneration;
  readonly Dictionary<int,RadioButton> mouseRates=new Dictionary<int,RadioButton>();
  void ConfigureMouse() {
   mouseReconnect.Tick += async (s,e) => {
    mouseReconnect.Stop();
    if (quitting || exitDraining || !window.IsVisible || activeNavigation != "MouseNav") return;
    if (busy) { mouseReconnect.Start(); return; }
    await RefreshMouse();
   };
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
   ConfigureLiveMouse();
   foreach(int hz in RazerProtocol.PollingRates) {
    var choice=new RadioButton{Content=hz+" Hz",GroupName="MousePolling",Padding=new Thickness(0),Margin=new Thickness(0,0,7,8),Style=(Style)window.FindResource(typeof(RadioButton))};
    choice.Checked+=(s,e)=>{MouseEdited();CommitMouseFields(false,true,false);};mouseRates.Add(hz,choice);Find<WrapPanel>("MouseRates").Children.Add(choice);
   }
   Find<TextBox>("MouseDpiX").TextChanged+=(s,e)=>{if(!mouseSync&&Find<CheckBox>("MouseLinkDpi").IsChecked==true)Find<TextBox>("MouseDpiY").Text=Find<TextBox>("MouseDpiX").Text;MouseEdited();};
   Find<TextBox>("MouseDpiY").TextChanged+=(s,e)=>MouseEdited();
   Find<TextBox>("MouseIdle").TextChanged+=(s,e)=>MouseEdited();
   Find<CheckBox>("MouseLinkDpi").Click+=(s,e)=>{bool linked=Find<CheckBox>("MouseLinkDpi").IsChecked==true;Find<TextBox>("MouseDpiY").IsEnabled=!linked;if(linked)Find<TextBox>("MouseDpiY").Text=Find<TextBox>("MouseDpiX").Text;MouseEdited();CommitMouseFields(true,false,false);};
  }
  string activeNavigation="MonitoringNav";
  void Navigation(string active) {
   activeNavigation=active;
   HideAdditionalPages(active);
   foreach(string name in NavigationIds){var button=Find<Button>(name);bool selected=name==active;button.Background=Brushes.Transparent;button.Tag=selected?"True":"False";System.Windows.Automation.AutomationProperties.SetHelpText(button,selected?"Current page":"");var row=button.Content as StackPanel;if(row!=null&&row.Children.Count>0&&row.Children[0] is SidebarIcon)((SidebarIcon)row.Children[0]).IsActive=selected;}
   Find<TextBlock>("PageHeading").Text=active=="MonitoringNav"?"Monitoring":active=="SpecsNav"?"System specs":active=="DisplaysNav"?"Displays":active=="HomeAssistantNav"?"Home Assistant":active=="LightingNav"?"Device lighting":active=="AmbientNav"?"Ambient lighting":active=="MouseNav"?"Mouse":active=="ScenesNav"?"Scenes":"Preferences";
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
   var availability = mouseState==null ? Visibility.Collapsed : Visibility.Visible;
   Find<Border>("MouseControls").Visibility=availability;
   Find<Expander>("MouseOnboard").Visibility=availability;
   Find<TextBlock>("MouseInstructions").Visibility=availability;
   Find<StackPanel>("MouseInputs").IsEnabled=(!busy||mouseWriteActive)&&mouseState!=null;
   Find<TextBlock>("MouseSummary").Text=mouseState==null?"Refresh to read your mouse settings.":!valid?"Check your settings":mouseWriteActive||mousePending!=null?"Saving your mouse settings…":changed?"Finish editing to save":"Your mouse is up to date";
   Find<TextBlock>("MouseHint").Text=mouseState==null?"Your existing settings stay as they are.":!valid?"DPI: 100–35,000. Sleep: 1–15 minutes.":"Polling saves immediately. Press Enter or leave a DPI/sleep field to save it.";
   UpdateTrayQuick();
  }
  void RenderMouse(MouseState state,bool preserveDraft=false) {
   mouseState=state;mouseSync=true;Find<TextBlock>("MouseModel").Text="Viper V3 Pro";PublishHeaderBattery(state.BatteryRaw,state.ChargeKnown&&state.Charging);
   quickMouse=new QuickMouseState{Polling=state.Polling,BatteryRaw=state.BatteryRaw,Charging=state.Charging,ChargeKnown=state.ChargeKnown};quickMouseError=null;
   if(!preserveDraft){Find<TextBox>("MouseDpiX").Text=state.DpiX.ToString();Find<TextBox>("MouseDpiY").Text=state.DpiY.ToString();
   Find<CheckBox>("MouseLinkDpi").IsChecked=state.DpiX==state.DpiY;Find<TextBox>("MouseDpiY").IsEnabled=state.DpiX!=state.DpiY;
   Find<TextBox>("MouseIdle").Text=(state.IdleSeconds/60m).ToString("0.##",CultureInfo.CurrentCulture);
   mouseRates[state.Polling].IsChecked=true;}
   Find<TextBlock>("MouseBattery").Text=state.BatteryRaw<0?"—":state.BatteryPercent+"%";
   Find<TextBlock>("MouseConnection").Text="Wireless · Firmware "+state.Firmware+" · "+(!state.ChargeKnown?"Charging status unavailable":state.Charging?"Charging":"On battery");
   Find<TextBlock>("MouseStatus").Text=state.Notes.Count==0?"Read from your mouse at "+DateTime.Now.ToString("t")+". Refresh for a new battery reading.":"Settings ready. "+String.Join(" ",state.Notes);
   Find<TextBlock>("MouseDetails").Text="Reported active stage: "+(state.ActiveStage==0?"unavailable":state.ActiveStage.ToString())+". Low-battery threshold: "+(state.LowBatteryRaw<0?"unavailable":Math.Round(state.LowBatteryRaw*100.0/255)+"% (read-only)")+".\nDPI, polling and sleep settings retained after closing the control connection in testing. Power-cycle persistence is not yet verified. Button remapping, macros and calibration are not included.";
   var stages=Find<WrapPanel>("MouseStages");stages.Children.Clear();
   if(state.StageX.Length==0)stages.Children.Add(new TextBlock{Text="Stage table unavailable. Refresh to try again.",FontSize=12});
   for(int i=0;i<state.StageX.Length;i++)stages.Children.Add(new Border{CornerRadius=new CornerRadius(9),Background=ThemeBrush("RaisedBrush"),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,8,8),Child=new TextBlock{Text=(i+1)+" · "+state.StageX[i]+(state.StageX[i]==state.StageY[i]?" DPI":" / "+state.StageY[i]+" DPI"),FontSize=12}});
   mouseSync=false;MouseDraft();
  }
  void InvalidateMouse(bool rediscover = false) {
   mouseReconnect.Stop();
   if (rediscover && window.IsVisible && !quitting && !exitDraining) headerBatteryTimer.Start();
   if (rediscover && !quitting && !exitDraining && window.IsVisible && activeNavigation == "MouseNav")
    mouseReconnect.Start();
   CancelPendingMouseChange();mouseGeneration++;mouseState=null;Find<TextBlock>("MouseModel").Text="Mouse";MarkHeaderBatteryUnavailable();
   quickMouse=null;quickMouseError="Devices changed. Refresh the mouse.";
   Find<TextBlock>("MouseBattery").Text="—";
   Find<TextBlock>("MouseStatus").Text="Devices changed or Windows resumed. Refresh before changing mouse settings.";
   MouseDraft();
  }
  async Task RefreshMouse() {
   if(!await operation.WaitAsync(0))return;CancelPendingMouseChange();int generation=mouseGeneration;
   try {
    busy=true;SelectionChanged();MouseDraft();Find<TextBlock>("MouseStatus").Text="Reading your mouse…";
    var state=await Task.Run(()=>{using(var mouse=new RazerMouse(true))return mouse.ReadState();});
    if(generation!=mouseGeneration)throw new IOException("Devices changed while reading. Refresh your mouse again.");
    RenderMouse(state);
   }catch(Exception e){mouseState=null;Find<TextBlock>("MouseModel").Text="Mouse";MarkHeaderBatteryUnavailable();Find<TextBlock>("MouseBattery").Text="—";Find<TextBlock>("MouseConnection").Text=e is RazerReplyException?"Wireless receiver detected · Waiting for mouse settings":"Mouse settings unavailable";Find<TextBlock>("MouseStatus").Text=e.GetBaseException().Message;}
   finally{busy=false;SelectionChanged();MouseDraft();operation.Release();}
  }
  async Task ApplyMouse(){CommitMouseFields(true,true,true);mouseLiveTimer.Stop();await FlushMouseChange();}
 }
}
