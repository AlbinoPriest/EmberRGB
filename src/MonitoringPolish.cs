using System.Windows;
using System.Windows.Controls;

namespace EmberRGB {
 public sealed partial class App {
  void ApplyMonitorDensity(bool dense){
   monitorDense=dense;if(monitorNetworkRates==null)return;
   foreach(var card in monitorCards)card.Padding=new Thickness(dense?10:window.Width<1080?12:16);
   foreach(var card in new[]{monitorPowerCard,monitorWaterCard})card.Padding=new Thickness(12,7,12,7);
   foreach(var pair in monitorGaugeHosts){if(dense){int size=pair.Key=="Memory"?62:72;pair.Value.Width=pair.Value.Height=size;monitorMeters[pair.Key].Width=monitorMeters[pair.Key].Height=size;monitorText[pair.Key].FontSize=24;}}
   foreach(string key in new[]{"Cpu","Gpu"})foreach(string suffix in new[]{"Temperature","Clock","Fan"}){var meter=monitorMeters[key+suffix];meter.Height=dense?3:5;meter.Margin=new Thickness(0,dense?2:5,0,suffix=="Fan"?0:dense?5:10);}
   foreach(var leader in monitorLeaderRows.Values)leader.Margin=new Thickness(0,dense?6:10,0,0);
   monitorNetworkNote.Visibility=dense?Visibility.Collapsed:Visibility.Visible;
   for(int i=0;i<2;i++){var block=monitorNetworkRates.Children[i];Grid.SetColumn(block,dense?i:0);Grid.SetRow(block,dense?0:i);}
   monitorText["Download"].FontSize=monitorText["Upload"].FontSize=dense?17:20;
   monitorMiddleGrid.Margin=new Thickness(0,dense?10:14,0,dense?10:14);monitorEnvironment.Margin=new Thickness(0,dense?8:12,0,0);
   networkDetailsButton.Margin=new Thickness(0,dense?5:10,0,0);
   foreach(var row in driveRows)row.Meter.Margin=new Thickness(0,dense?5:7,0,dense?6:10);
  }
 }
}
