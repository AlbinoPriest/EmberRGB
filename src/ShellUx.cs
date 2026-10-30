using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB {
 public sealed partial class App {
  readonly List<TextBlock> navigationLabels=new List<TextBlock>();int shellLayout=-1;
  void ConfigureShell(){
   string[] ids={"MonitoringNav","SpecsNav","LightingNav","AmbientNav","MouseNav","SettingsNav"};string[] icons={"\uE9D9","\uE770","\uE765","\uE7F4","\uE962","\uE713"};
   for(int i=0;i<ids.Length;i++){var button=Find<Button>(ids[i]);button.Style=(Style)window.FindResource("NavigationButton");button.BorderThickness=new Thickness(0);button.Margin=new Thickness(0,0,0,6);string text=button.Content.ToString();var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(i==1?(UIElement)new GraphicsCardIcon{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center}:new TextBlock{Text=icons[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=15,VerticalAlignment=VerticalAlignment.Center});var label=new TextBlock{Text=text,FontSize=12,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};row.Children.Add(label);navigationLabels.Add(label);button.Content=row;button.ToolTip=text;System.Windows.Automation.AutomationProperties.SetName(button,text);}
   Find<Button>("SidebarToggle").Click+=(s,e)=>{settings.SidebarExpanded=!(settings.SidebarExpanded??window.ActualWidth>=1080);shellLayout=-1;UpdateShellLayout(window.ActualWidth,window.ActualHeight);SaveSettings();};
   Find<Button>("WindowMinimize").Click+=(s,e)=>SystemCommands.MinimizeWindow(window);Find<Button>("WindowMaximize").Click+=(s,e)=>ToggleMaximize();Find<Button>("WindowClose").Click+=(s,e)=>window.Close();
   window.StateChanged+=(s,e)=>Find<Button>("WindowMaximize").Content=window.WindowState==WindowState.Maximized?"\uE923":"\uE922";
   window.SizeChanged+=(s,e)=>UpdateShellLayout(window.ActualWidth,window.ActualHeight);UpdateShellLayout(window.Width,window.Height);
  }
  IntPtr ShellHitTest(int message,IntPtr wParam,IntPtr lParam,ref bool handled){
   if(message==0x84){long packed=lParam.ToInt64();var point=window.PointFromScreen(new Point((short)(packed&65535),(short)((packed>>16)&65535)));var button=Find<Button>("WindowMaximize");if(button.ActualWidth>0){var rect=button.TransformToAncestor(window).TransformBounds(new Rect(button.RenderSize));if(rect.Contains(point)){handled=true;return new IntPtr(9);}}}
   if((message==0xA1||message==0xA2)&&wParam.ToInt32()==9){handled=true;if(message==0xA2)ToggleMaximize();return IntPtr.Zero;}return IntPtr.Zero;
  }
  void ToggleMaximize(){if(window.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(window);else SystemCommands.MaximizeWindow(window);}
  internal void UpdateShellLayout(double width,double height){
   bool small=width<1080,tight=height<620,dense=height<740,collapsed=!(settings.SidebarExpanded??width>=1080);double side=collapsed?60:176,content=width-side-(small?32:48);bool processorStack=content<660,middleStack=content<760,lightingStack=content<840;int mode=(small?1:0)|(tight?2:0)|(processorStack?4:0)|(middleStack?8:0)|(lightingStack?16:0)|(dense?32:0)|(collapsed?64:0);
   monitorContentWidth=content;if(mode!=shellLayout){shellLayout=mode;Find<Grid>("ShellBody").ColumnDefinitions[0].Width=new GridLength(side);Find<Border>("Sidebar").Padding=collapsed?new Thickness(7,18,7,14):new Thickness(12,18,12,18);foreach(var label in navigationLabels)label.Visibility=collapsed?Visibility.Collapsed:Visibility.Visible;
    foreach(string name in new[]{"MonitoringNav","SpecsNav","LightingNav","AmbientNav","MouseNav","SettingsNav"}){var button=Find<Button>(name);button.Padding=collapsed?new Thickness(13,12,13,12):new Thickness(14,11,14,11);button.HorizontalContentAlignment=collapsed?HorizontalAlignment.Center:HorizontalAlignment.Left;}
    Find<TextBlock>("SidebarLabel").Visibility=Find<TextBlock>("SidebarFootnote").Visibility=collapsed?Visibility.Collapsed:Visibility.Visible;Find<TextBlock>("HeaderContext").Visibility=Visibility.Visible;Find<TextBlock>("PageTitle").Visibility=tight?Visibility.Collapsed:Visibility.Visible;Find<Grid>("ContentRoot").Margin=small?new Thickness(16,12,16,12):new Thickness(24,18,24,16);
    var toggle=Find<Button>("SidebarToggle");toggle.HorizontalAlignment=collapsed?HorizontalAlignment.Stretch:HorizontalAlignment.Left;toggle.Width=collapsed?Double.NaN:36;toggle.ToolTip=collapsed?"Expand sidebar":"Collapse sidebar";System.Windows.Automation.AutomationProperties.SetName(toggle,(string)toggle.ToolTip);
    foreach(var card in monitorCards)card.Padding=new Thickness(small?12:16);
    if(monitorProcessorGrid!=null){monitorProcessorGrid.RowDefinitions.Clear();monitorProcessorGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});if(processorStack)monitorProcessorGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Grid.SetColumn(monitorGpuCard,processorStack?0:2);Grid.SetRow(monitorGpuCard,processorStack?1:0);Grid.SetColumnSpan(monitorCpuCard,processorStack?3:1);Grid.SetColumnSpan(monitorGpuCard,processorStack?3:1);monitorGpuCard.Margin=processorStack?new Thickness(0,12,0,0):new Thickness(0);
     monitorMiddleGrid.RowDefinitions.Clear();monitorMiddleGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});if(middleStack)monitorMiddleGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});monitorMiddleGrid.ColumnDefinitions[4].Width=middleStack?new GridLength(0):new GridLength(1.2,GridUnitType.Star);monitorMiddleGrid.ColumnDefinitions[3].Width=new GridLength(middleStack?0:14);Grid.SetColumn(monitorStorageCard,middleStack?0:4);Grid.SetRow(monitorStorageCard,middleStack?1:0);Grid.SetColumnSpan(monitorStorageCard,middleStack?3:1);monitorStorageCard.Margin=middleStack?new Thickness(0,12,0,0):new Thickness(0);
     foreach(var pair in monitorGaugeHosts){int size=pair.Key=="Memory"?(small?86:90):(small?94:100);pair.Value.Width=pair.Value.Height=size;monitorMeters[pair.Key].Width=monitorMeters[pair.Key].Height=size;monitorText[pair.Key].FontSize=small?25:29;}foreach(var row in monitorProcessorRows.Values)row.ColumnDefinitions[0].Width=new GridLength(small?104:116);
    }
    ApplyMonitorDensity(dense);var page=Find<Grid>("LightingPage");var devices=Find<Grid>("LightingDevices");var controls=Find<Grid>("LightingControls");page.RowDefinitions.Clear();page.RowDefinitions.Add(new RowDefinition{Height=lightingStack?GridLength.Auto:new GridLength(1,GridUnitType.Star)});if(lightingStack)page.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});page.ColumnDefinitions[0].Width=lightingStack?new GridLength(1,GridUnitType.Star):new GridLength(small?230:260);page.ColumnDefinitions[1].Width=new GridLength(lightingStack?0:20);page.ColumnDefinitions[2].Width=lightingStack?new GridLength(0):new GridLength(1,GridUnitType.Star);Grid.SetColumn(controls,lightingStack?0:2);Grid.SetRow(controls,lightingStack?1:0);devices.Height=lightingStack?230:Double.NaN;controls.Height=Double.NaN;devices.Margin=lightingStack?new Thickness(0,0,0,14):new Thickness(0);Find<ScrollViewer>("DeviceScroll").MaxHeight=lightingStack?180:Double.PositiveInfinity;
   }
   Find<Grid>("LightingPage").Height=Double.NaN;
  }
 }
}
