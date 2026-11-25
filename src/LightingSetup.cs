using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB {
 public sealed partial class App {
  void AddHardwareSetup(LightingHub hub) {
   if (hub == null) return;
   var devices = Find<StackPanel>("Devices");
   if (hub.CanStartService) {
    var start = new Button { Content = "Start installed OpenRGB service…", Margin = new Thickness(0,4,0,4),
     ToolTip = "Windows may ask for permission to start the existing service." };
    start.Click += async (sender,args) => await StartInstalledOpenRgb(hub);
    devices.Children.Add(start);
   }
   if (hub.OpenRgbStatus != null && !hub.CanStartService) {
    var help = new Button { Content = "OpenRGB setup", ToolTip = "Open the official release and prerequisite information." };
    help.Click += (sender,args) => {
     try { Process.Start(new ProcessStartInfo("https://openrgb.org/") { UseShellExecute = true }); }
     catch (Exception e) { State("OpenRGB setup", "Visit openrgb.org. " + e.Message); }
    };
    devices.Children.Add(help);
   }
   foreach (var device in hub.Devices) {
    if (hub.Devices.Count(other => other.Key == device.Key) != 1) continue;
    for (int i = 0; i < device.Zones.Count; i++) {
     if (!device.IsAddressableHeader(i) || device.Zones[i].Count != 0) continue;
     int index = i;
     var zone = device.Zones[index];
     int saved = hub.SavedSize(device,index);
     var row = new WrapPanel();
     var count = new TextBox { Width = 52, MaxLength = 3, Margin = new Thickness(0,2,6,2),
      ToolTip = "Number of LEDs physically attached to " + zone.Name };
     System.Windows.Automation.AutomationProperties.SetName(count, zone.Name + " LED count");
     if (saved == 0) row.Children.Add(count);
     var apply = new Button { Content = saved == 0 ? "Set LED count" : "Use saved count (" + saved + ")",
      Padding = new Thickness(8,4,8,4) };
     apply.Click += async (sender,args) => {
      int size = saved;
      if ((saved == 0 && !Int32.TryParse(count.Text, out size)) || size < 1 || size > zone.Maximum) {
       State(zone.Name, "Enter a physical LED count from 1 to " + zone.Maximum + ".");
       return;
      }
      if (!await operation.WaitAsync(0)) return;
      try {
       if (aura != hub) return;
       busy = true;
       SelectionChanged();
       await hub.SizeHeader(device,index,size);
      } catch (Exception e) {
       State("Header size needs attention", e.GetBaseException().Message);
       return;
      } finally {
       busy = false;
       operation.Release();
       SelectionChanged();
      }
      if (aura == hub) await Connect(settings.Restore && settings.Last != null,true);
     };
     row.Children.Add(apply);
     var setup = new StackPanel();
     setup.Children.Add(new TextBlock { Text = "Use this if a strip is connected to this header.", TextWrapping = TextWrapping.Wrap });
     setup.Children.Add(row);
     devices.Children.Add(new Expander { Header = zone.Name + " setup", Content = setup,
      ToolTip = device.DisplayName, Margin = new Thickness(0,2,0,2) });
    }
   }
  }

  async Task StartInstalledOpenRgb(LightingHub hub) {
   if (aura != hub || !await operation.WaitAsync(0)) return;
   try {
    busy = true;
    SelectionChanged();
    await Task.Run(() => {
     LightingOwnership.CheckOpenRgb();
     using (var service = new ServiceController("OpenRGB")) {
      if (!LightingOwnership.MayStartService(service.Status == ServiceControllerStatus.Stopped, LightingOwnership.ProcessCount("OpenRGB")))
       throw new IOException("OpenRGB is already running or starting. Refresh devices to connect to the existing SDK server.");
     }
     string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
     using (var process = Process.Start(new ProcessStartInfo(sc, "start OpenRGB") { UseShellExecute = true, Verb = "runas" })) {
      if (!process.WaitForExit(15000) || process.ExitCode != 0)
       throw new IOException("Windows could not confirm the service start. Check its status and refresh devices.");
     }
    });
   } catch (Win32Exception e) {
    State("OpenRGB service", e.NativeErrorCode == 1223 ? "Service start cancelled. Basic Monitoring stays available." : e.Message);
    return;
   } catch (Exception e) {
    State("OpenRGB service", e.GetBaseException().Message);
    return;
   } finally {
    busy = false;
    operation.Release();
    SelectionChanged();
   }
   if (aura == hub) await Connect(settings.Restore && settings.Last != null,true);
  }
 }
}
