using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB {
 public sealed partial class App {
  void WireMonitorDetails(Border card,string key,bool showIndicator=true){
   card.Focusable=true;card.Cursor=Cursors.Hand;card.ToolTip=(key=="Cpu"?"CPU busy time across all logical processors. ":key=="Gpu"?"Load on the displayed graphics adapter. ":"")+"Open "+(key=="Memory"?"memory":key.ToLowerInvariant())+" details";
   card.BorderThickness=new Thickness(1);card.BorderBrush=Brushes.Transparent;var hover=ThemeBrush("CardHoverBrush");var focus=ThemeBrush("AccentBrush");Action update=()=>card.BorderBrush=card.IsKeyboardFocused?focus:card.IsMouseOver?hover:Brushes.Transparent;card.MouseEnter+=(s,e)=>update();card.MouseLeave+=(s,e)=>update();card.GotKeyboardFocus+=(s,e)=>update();card.LostKeyboardFocus+=(s,e)=>update();if(showIndicator&&key!="Power"&&key!="Coolant"){var contents=card.Child;card.Child=null;var layer=new Grid();layer.Children.Add(contents);layer.Children.Add(new TextBlock{Text="↗",FontSize=13,Foreground=MonitorMuted,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false,ToolTip="View details"});card.Child=layer;}
   System.Windows.Automation.AutomationProperties.SetName(card,(key=="Memory"?"Memory":key)+" details");
   card.MouseLeftButtonUp+=(s,e)=>{if(IsEmbeddedAction(e.OriginalSource as DependencyObject,card))return;e.Handled=true;OpenMonitoringDetail(key);};
   card.KeyDown+=(s,e)=>{if(e.OriginalSource==card&&(e.Key==Key.Enter||e.Key==Key.Space)){e.Handled=true;OpenMonitoringDetail(key);}};
  }
  static bool IsEmbeddedAction(DependencyObject source,DependencyObject stop){for(var current=source;current!=null&&current!=stop;){if(current is ButtonBase||current is ScrollBar)return true;current=current is Visual?VisualTreeHelper.GetParent(current):LogicalTreeHelper.GetParent(current);}return false;}
  void WireProcessDetails(Grid row){
   row.Background=Brushes.Transparent;row.Focusable=true;row.Cursor=Cursors.Hand;row.ToolTip="Open app/process details";
   row.MouseLeftButtonUp+=(s,e)=>{var selected=row.Tag as AppUsage;if(selected!=null){e.Handled=true;OpenProcessDetail(selected);}};
   row.KeyDown+=(s,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space){var selected=row.Tag as AppUsage;if(selected!=null){e.Handled=true;OpenProcessDetail(selected);}}};
   var hover=ThemeBrush("SoftSelectionBrush");Action update=()=>row.Background=row.IsKeyboardFocusWithin||row.IsMouseOver?hover:Brushes.Transparent;row.MouseEnter+=(s,e)=>update();row.MouseLeave+=(s,e)=>update();row.GotKeyboardFocus+=(s,e)=>update();row.LostKeyboardFocus+=(s,e)=>update();
  }
  Border EnvironmentCard(string title,string key){var body=new DockPanel();var rule=MonitorRule(1);rule.SetResourceReference(Border.VisibilityProperty,"MonitoringDividerVisibility");DockPanel.SetDock(rule,Dock.Bottom);body.Children.Add(rule);var label=MonitorLabel(title,11);label.Foreground=MonitorMuted;label.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(label,Dock.Left);body.Children.Add(label);var value=MonitorValue(key,16);value.Margin=new Thickness(12,0,0,0);body.Children.Add(value);var card=MonitorCard(body);card.Margin=new Thickness(6,0,6,0);card.Padding=new Thickness(12,9,12,9);return card;}
  void RenderEnvironment(MonitorSnapshot sample){
   bool power=sample.PsuPowerOut.HasValue||sample.PsuPowerIn.HasValue,water=sample.CoolantTemperature.HasValue;monitorText["CpuPower"].Visibility=sample.CpuPower.HasValue?Visibility.Visible:Visibility.Collapsed;monitorText["GpuPower"].Visibility=sample.GpuPower.HasValue?Visibility.Visible:Visibility.Collapsed;MonitorText(monitorText["CpuPower"],sample.CpuPower.HasValue?"· "+sample.CpuPower.Value.ToString("0")+" W":"—");MonitorText(monitorText["GpuPower"],sample.GpuPower.HasValue?"· "+sample.GpuPower.Value.ToString("0")+" W":"—");
   monitorEnvironment.Visibility=power||water?Visibility.Visible:Visibility.Collapsed;monitorPowerCard.Visibility=power?Visibility.Visible:Visibility.Collapsed;monitorWaterCard.Visibility=water?Visibility.Visible:Visibility.Collapsed;
   monitorPowerLabel.Text=sample.PsuPowerOut.HasValue?"PSU output":sample.PsuPowerInEstimated?"PSU input · est.":"PSU input";
   double? watts=sample.PsuPowerOut??sample.PsuPowerIn;MonitorText(monitorText["SystemPower"],watts.HasValue?watts.Value.ToString("0")+" W":"—");
   monitorPowerCard.ToolTip=(sample.PsuName??"PSU")+" · "+(sample.PsuPowerOut.HasValue?"DC output reported by the PSU; not wall consumption or CPU + GPU power.":sample.PsuPowerInEstimated?"Estimated AC input reported by the PSU; not a wall-meter measurement.":"AC input reported by the PSU; not a wall-meter measurement.");
   MonitorText(monitorText["Coolant"],sample.CoolantTemperature.HasValue?sample.CoolantTemperature.Value.ToString("0.0")+"°C":"—");monitorWaterCard.ToolTip=sample.CoolantSource;AlignEnvironmentCards();
  }
 }
}
