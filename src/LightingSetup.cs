using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB
{
    public sealed partial class App
    {
        void AddHardwareSetup(LightingHub hub)
        {
            if (hub == null)
                return;
            var devices = Find<StackPanel>("Devices");
            if (hub.CanStartService)
            {
                var start = new Button
                {
                    Content = "Start installed OpenRGB service…",
                    Margin = new Thickness(0, 4, 0, 4),
                    ToolTip = "Windows may ask for permission to start the existing service.",
                };
                start.Click += async (sender, args) => await StartInstalledOpenRgb(hub);
                devices.Children.Add(start);
            }
            AddPackageActions(devices, hub);
            foreach (var device in hub.Devices)
            {
                if (hub.Devices.Count(other => other.Key == device.Key) != 1)
                    continue;
                for (int i = 0; i < device.Zones.Count; i++)
                {
                    if (!device.IsAddressableHeader(i) || device.Zones[i].Count != 0)
                        continue;
                    int index = i;
                    var zone = device.Zones[index];
                    int saved = hub.SavedSize(device, index);
                    var row = new WrapPanel();
                    var count = new TextBox
                    {
                        Width = 52,
                        MaxLength = 3,
                        Margin = new Thickness(0, 2, 6, 2),
                        ToolTip = "Number of LEDs physically attached to " + zone.Name,
                    };
                    System.Windows.Automation.AutomationProperties.SetName(count, zone.Name + " LED count");
                    if (saved == 0)
                        row.Children.Add(count);
                    var apply = new Button
                    {
                        Content = saved == 0 ? "Set LED count" : "Use saved count (" + saved + ")",
                        Padding = new Thickness(8, 4, 8, 4),
                    };
                    apply.Click += async (sender, args) =>
                    {
                        int size = saved;
                        if (
                            (saved == 0 && !Int32.TryParse(count.Text, out size))
                            || size < 1
                            || size > zone.Maximum
                        )
                        {
                            State(zone.Name, "Enter a physical LED count from 1 to " + zone.Maximum + ".");
                            return;
                        }
                        if (!await operation.WaitAsync(0))
                            return;
                        try
                        {
                            if (aura != hub)
                                return;
                            busy = true;
                            SelectionChanged();
                            await hub.SizeHeader(device, index, size);
                        }
                        catch (Exception e)
                        {
                            State("Header size needs attention", e.GetBaseException().Message);
                            return;
                        }
                        finally
                        {
                            busy = false;
                            operation.Release();
                            SelectionChanged();
                        }
                        if (aura == hub)
                            await Connect(settings.Restore && settings.Last != null, true);
                    };
                    row.Children.Add(apply);
                    var setup = new StackPanel();
                    setup.Children.Add(
                        new TextBlock
                        {
                            Text = "Use this if a strip is connected to this header.",
                            TextWrapping = TextWrapping.Wrap,
                        }
                    );
                    setup.Children.Add(row);
                    devices.Children.Add(
                        new Expander
                        {
                            Header = zone.Name + " setup",
                            Content = setup,
                            ToolTip = device.DisplayName,
                            Margin = new Thickness(0, 2, 0, 2),
                        }
                    );
                }
            }
        }

        bool hardwareInstalling;

        void AddPackageActions(StackPanel devices, LightingHub hub)
        {
            var actions = new StackPanel();
            if (hub.CanInstallOpenRgb)
                PackageButton(
                    actions,
                    HardwarePackages.OpenRgb,
                    "Install OpenRGB 1.1…",
                    "Downloads the official x64 installer. Choose the SDK service in setup for automatic connection. Windows may ask for administrator approval."
                );
            if (
                hub.OpenRgbStatus == null
                && !HardwarePackages.HasPawnIo()
                && !hub.Devices.Any(d => d.Type == 1 && d.Allowed)
            )
                PackageButton(
                    actions,
                    HardwarePackages.PawnIo,
                    "Install signed PawnIO for RGB memory…",
                    "For supported SMBus memory lighting. Downloads the official signed driver setup. Windows asks for administrator approval."
                );
            if (actions.Children.Count > 0)
                devices.Children.Add(
                    new Expander
                    {
                        Header = "Advanced lighting setup",
                        Content = actions,
                        Margin = new Thickness(0, 4, 0, 4),
                    }
                );
        }

        void PackageButton(StackPanel actions, HardwarePackage package, string title, string description)
        {
            var info = new TextBlock
            {
                Text = description,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(0, 5, 0, 5),
            };
            var install = new Button
            {
                Content = title,
                ToolTip = package.Url,
                IsEnabled = !hardwareInstalling,
            };
            actions.Children.Add(info);
            actions.Children.Add(install);
            install.Click += async (sender, args) =>
            {
                if (hardwareInstalling)
                    return;
                hardwareInstalling = true;
                install.IsEnabled = false;
                var cancel = new CancellationTokenSource();
                EventHandler closed = (s, e) => cancel.Cancel();
                window.Closed += closed;
                try
                {
                    bool runtime = package == HardwarePackages.OpenRgb && !HardwarePackages.HasVisualCpp();
                    if (runtime)
                    {
                        string note =
                            "OpenRGB also needs the Microsoft Visual C++ x64 runtime. Install the runtime and then open OpenRGB setup?";
                        if (
                            MessageBox.Show(
                                window,
                                note,
                                "OpenRGB setup",
                                MessageBoxButton.OKCancel,
                                MessageBoxImage.Information
                            ) != MessageBoxResult.OK
                        )
                            return;
                        info.Text = "Checking and installing the Microsoft Visual C++ runtime…";
                        int runtimeResult = await Task.Run(
                            () => HardwarePackages.Install(HardwarePackages.VisualCpp, cancel.Token)
                        );
                        if (runtimeResult == 3010)
                        {
                            info.Text = "Restart Windows, then run OpenRGB setup again.";
                            return;
                        }
                    }
                    info.Text = "Downloading and checking " + package.Name + "…";
                    int result = await Task.Run(() => HardwarePackages.Install(package, cancel.Token));
                    if (quitting || exitDraining)
                        return;
                    info.Text =
                        result == 3010
                            ? "Restart Windows to finish setup."
                            : "Setup finished. Refresh devices to reconnect.";
                    if (result == 0 && !lightingSuspended)
                        await Connect(settings.Restore && settings.Last != null, true);
                }
                catch (Win32Exception e)
                {
                    info.Text =
                        e.NativeErrorCode == 1223
                            ? "Setup cancelled. Monitoring remains available."
                            : e.Message;
                }
                catch (Exception e)
                {
                    info.Text = "Setup did not finish. " + e.GetBaseException().Message;
                }
                finally
                {
                    window.Closed -= closed;
                    cancel.Dispose();
                    hardwareInstalling = false;
                    install.IsEnabled = true;
                    if (aura != null && !quitting && !exitDraining && !busy && !restoringLighting)
                    {
                        State(package.Name, info.Text);
                        CaptureLightingSelection();
                        RenderDevices(lightingSelection);
                        SelectionChanged();
                    }
                }
            };
        }

        async Task StartInstalledOpenRgb(LightingHub hub)
        {
            if (aura != hub || !await operation.WaitAsync(0))
                return;
            try
            {
                busy = true;
                SelectionChanged();
                await Task.Run(() =>
                {
                    LightingOwnership.CheckOpenRgb();
                    using (var service = new ServiceController("OpenRGB"))
                    {
                        if (
                            !OpenRgbService.Verified()
                            || !LightingOwnership.MayStartService(
                                service.Status == ServiceControllerStatus.Stopped,
                                LightingOwnership.ProcessCount("OpenRGB")
                            )
                        )
                            throw new IOException(
                                "OpenRGB is already running or starting. Refresh devices to connect to the existing SDK server."
                            );
                        try
                        {
                            service.Start();
                            return;
                        }
                        catch (InvalidOperationException error)
                        {
                            var native = error.GetBaseException() as Win32Exception;
                            if (native == null || native.NativeErrorCode != 5)
                                throw;
                        }
                        catch (Win32Exception error)
                        {
                            if (error.NativeErrorCode != 5)
                                throw;
                        }
                    }
                    if (!OpenRgbService.Verified() || LightingOwnership.ProcessCount("OpenRGB") != 0)
                        throw new IOException(
                            "The service configuration changed. Refresh devices before retrying."
                        );
                    string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
                    using (
                        var process = Process.Start(
                            new ProcessStartInfo(sc, "start OpenRGB")
                            {
                                UseShellExecute = true,
                                Verb = "runas",
                            }
                        )
                    )
                    {
                        if (!process.WaitForExit(15000) || process.ExitCode != 0)
                            throw new IOException(
                                "Windows could not confirm the service start. Check its status and refresh devices."
                            );
                    }
                });
            }
            catch (Win32Exception e)
            {
                State(
                    "OpenRGB service",
                    e.NativeErrorCode == 1223
                        ? "Service start cancelled. Basic Monitoring stays available."
                        : e.Message
                );
                return;
            }
            catch (Exception e)
            {
                State("OpenRGB service", e.GetBaseException().Message);
                return;
            }
            finally
            {
                busy = false;
                operation.Release();
                SelectionChanged();
            }
            if (aura == hub)
                await Connect(settings.Restore && settings.Last != null, true);
        }
    }
}
