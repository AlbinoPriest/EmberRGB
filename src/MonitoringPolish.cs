using System.Windows;
using System.Windows.Controls;

namespace EmberRGB {
 public sealed partial class App {
  double monitorContentWidth;
  Border MonitorCardWithLeader(StackPanel body,string key){var leader=monitorLeaderRows[key];body.Children.Remove(leader);var grid=new Grid();grid.RowDefinitions.Add(new RowDefinition());grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});grid.Children.Add(body);Grid.SetRow(leader,1);grid.Children.Add(leader);return MonitorCard(grid);}
  void AlignEnvironmentCards(){int count=0;foreach(UIElement child in monitorEnvironment.Children)if(child.Visibility==Visibility.Visible)count++;monitorEnvironment.Columns=System.Math.Max(1,System.Math.Min(count,monitorContentWidth<760?2:4));foreach(FrameworkElement child in monitorEnvironment.Children)child.Margin=new Thickness(6,0,6,count>monitorEnvironment.Columns?6:0);}
  void ApplyMonitorDensity(bool dense){
   monitorDense=dense;if(monitorNetworkRates==null)return;
   foreach(var card in monitorCards)card.Padding=new Thickness(dense?10:window.Width<1080?12:16);
   foreach(var card in new[]{monitorPowerCard,monitorCpuPowerCard,monitorGpuPowerCard,monitorWaterCard})card.Padding=new Thickness(12,7,12,7);
   foreach(var pair in monitorGaugeHosts){int size=dense?84:pair.Key=="Memory"?92:100;pair.Value.Width=pair.Value.Height=size;monitorMeters[pair.Key].Width=monitorMeters[pair.Key].Height=size;monitorText[pair.Key].FontSize=dense?20:24;monitorGaugeLabels[pair.Key].Width=monitorGaugeLabels[pair.Key].Height=size-32;}AlignEnvironmentCards();
   foreach(string key in new[]{"Cpu","Gpu"})foreach(string suffix in new[]{"Temperature","Clock","Fan"}){var meter=monitorMeters[key+suffix];meter.Height=dense?3:5;meter.Margin=new Thickness(0,dense?2:5,0,suffix=="Fan"?0:dense?5:10);}
   foreach(var leader in monitorLeaderRows.Values)leader.Margin=new Thickness(0,dense?6:10,0,0);
   monitorNetworkNote.Visibility=dense?Visibility.Collapsed:Visibility.Visible;
   for(int i=0;i<2;i++){var block=monitorNetworkRates.Children[i];Grid.SetColumn(block,dense?i:0);Grid.SetRow(block,dense?0:i);}
   monitorText["Download"].FontSize=monitorText["Upload"].FontSize=dense?17:20;
   monitorMiddleGrid.Margin=new Thickness(0,dense?10:14,0,dense?10:14);monitorEnvironment.Margin=new Thickness(-6,dense?8:12,-6,0);
   networkDetailsButton.Margin=new Thickness(0,dense?5:10,0,0);
   foreach(var row in driveRows)row.Meter.Margin=new Thickness(0,dense?5:7,0,dense?6:10);
  }
 }
}
