using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB {
 public sealed class MonitorLink {public string Name,Type;public long BitsPerSecond;}
 // Firmware configuration is static during a Windows session. Query once on the
 // existing sampling worker, never from render or from a separate polling loop.
 internal static class MonitorMemoryConfiguration {
  internal sealed class Configuration {public bool Ddr;public double? DataRate;}
  static readonly Lazy<Configuration> cached=new Lazy<Configuration>(Read,true);
  internal static Configuration Current {get{return cached.Value;}}
  static Configuration Read(){var result=new Configuration();try{var rates=new List<double>();bool allDdr=true;int count=0;var options=new EnumerationOptions{ReturnImmediately=false,Timeout=TimeSpan.FromSeconds(3)};using(var search=new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"),new ObjectQuery("SELECT ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory"),options))using(var rows=search.Get())foreach(ManagementBaseObject row in rows)using(row){count++;int type=Convert.ToInt32(row["SMBIOSMemoryType"]??0,CultureInfo.InvariantCulture);allDdr&=type==20||type==21||type==24||type==26||type==34;double rate=Convert.ToDouble(row["ConfiguredClockSpeed"]??0,CultureInfo.InvariantCulture);if(rate>0)rates.Add(rate);}result.Ddr=count>0&&allDdr;if(result.Ddr&&rates.Count==count&&rates.Distinct().Count()==1)result.DataRate=rates[0];}catch{}return result;}
 }
 public sealed partial class App {
  NetworkLinkIcon monitorLinkIcon;TextBlock monitorRamSpeed,monitorVram;FrameworkElement monitorVramRow;
  void AddMemorySpeed(Panel parent){monitorRamSpeed=MonitorLabel("",11);monitorRamSpeed.Foreground=MonitorMuted;monitorRamSpeed.HorizontalAlignment=HorizontalAlignment.Center;monitorRamSpeed.Margin=new Thickness(0,5,0,0);monitorRamSpeed.Visibility=Visibility.Collapsed;parent.Children.Add(MemoryReadingRow("Speed", monitorRamSpeed));}
  UIElement ProcessorGauge(string key){var gauge=MonitorGauge(key,100);if(key!="Gpu")return gauge;var panel=new StackPanel{VerticalAlignment=VerticalAlignment.Top};panel.Children.Add(gauge);monitorVram=MonitorLabel("",11);monitorVram.Foreground=MonitorMuted;monitorVram.HorizontalAlignment=HorizontalAlignment.Center;monitorVram.Margin=new Thickness(0,0,0,0);monitorVram.Visibility=Visibility.Collapsed;panel.Children.Add(monitorVram);monitorVramRow=monitorVram;return panel;}
  internal static string LinkSpeed(long bits){return bits>=1000000000?(bits/1000000000.0).ToString("0.#")+" Gbps":bits>=1000000?(bits/1000000.0).ToString("0.#")+" Mbps":bits>0?(bits/1000.0).ToString("0.#")+" Kbps":"Speed unavailable";}
  internal static string LinkCaption(IList<MonitorLink> links){if(links==null||links.Count==0)return "No active Ethernet / Wi-Fi link";if(links.Count>1)return links.Count+" active links · combined traffic";return links[0].Type+" · "+LinkSpeed(links[0].BitsPerSecond)+" link";}
  void RenderMonitoringRefinements(MonitorSnapshot sample){
   monitorRamSpeed.Visibility=sample.MemoryDataRate.HasValue?Visibility.Visible:Visibility.Collapsed;memoryRowCaptions[1].Visibility=sample.MemoryDataRate.HasValue&&IsEditorialMonitoring?Visibility.Visible:Visibility.Collapsed;MonitorText(monitorRamSpeed,sample.MemoryDataRate.HasValue?(IsEditorialMonitoring?"":"Speed  ")+sample.MemoryDataRate.Value.ToString("0")+" MT/s":"");monitorRamSpeed.ToolTip=sample.MemoryDataRateSource+". DDR transfers data twice per memory clock cycle. This is the active rate, not the module's advertised rating.";
   bool vram=sample.GpuMemoryAllocated.HasValue&&sample.GpuMemoryTotal.HasValue&&sample.GpuMemoryTotal>0;monitorVramRow.Visibility=vram&&!IsEditorialMonitoring?Visibility.Visible:Visibility.Collapsed;editorialVramRow.Visibility=vram&&IsEditorialMonitoring?Visibility.Visible:Visibility.Collapsed;MonitorText(editorialVram,vram?(sample.GpuMemoryAllocated.Value/1073741824).ToString("0.#")+" / "+(sample.GpuMemoryTotal.Value/1073741824).ToString("0.#")+" GiB":"");MonitorText(monitorVram,vram?"VRAM  "+editorialVram.Text:"");monitorVram.ToolTip="Dedicated VRAM allocated / usable total, reported by HWiNFO for this GPU. Includes driver allocations; differs from D3D process memory. Shared system memory is excluded.";
   monitorLinkIcon.Kind=sample.Links.Count==0?NetworkLinkKind.Offline:sample.Links.Select(l=>l.Type).Distinct().Count()>1?NetworkLinkKind.Mixed:sample.Links[0].Type=="Wi-Fi"?NetworkLinkKind.Wifi:NetworkLinkKind.Ethernet;monitorLinkIcon.Opacity=sample.Links.Count==0?0.5:1;MonitorText(monitorNetworkNote,LinkCaption(sample.Links));monitorNetworkNote.ToolTip=sample.Links.Count==0?"Only active physical Ethernet and Wi-Fi adapters contribute to these totals.":String.Join("\n",sample.Links.Select(l=>l.Name+" · "+l.Type+" · "+LinkSpeed(l.BitsPerSecond)))+"\nNegotiated link speed is not your internet plan or current transfer rate. Traffic below is combined across these links.";
  }
  static string SensorExplanation(string key){switch(key){case "CpuClock":return "Fastest regular P-core clock in this sample; not an average or effective clock.";case "CpuEClock":return "Fastest regular E-core clock in this sample; separate from P-core frequency.";case "GpuHotspot":return "Hottest measured point on the GPU die, normally warmer than the main GPU temperature.";case "GpuMemoryClock":return "GPU memory clock reported in MHz. This is not the effective memory data rate.";case "CpuTemperature":return "CPU package temperature reported by HWiNFO.";case "GpuTemperature":return "GPU temperature reported by HWiNFO; hotspot is shown separately.";default:return null;}}
 }
}
