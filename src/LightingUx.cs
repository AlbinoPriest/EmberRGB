using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        bool uxReady,
            uxSync,
            dirty,
            draftOff;
        string activePreset;
        string lastValidColour = "#F39485";
        readonly List<Button> colourButtons = new List<Button>();

        void ConfigureUx()
        {
            ConfigureLiveLighting();
            ConfigureUpdates();
            Find<Button>("CopyDeviceColour").Click += (s, e) => OpenCopyColourMenu();
            Find<TextBlock>("AppVersion").Text =
                "EmberRGB " + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            Find<Button>("QuitApp").Click += (s, e) => Quit();
            Find<Button>("OffButton").Click += async (s, e) => await ApplyOff();
            Find<Button>("SelectAll").Click += (s, e) => SelectDevices(true);
            Find<Button>("SelectNone").Click += (s, e) => SelectDevices(false);
            Find<Button>("ReleaseButton").Click += (s, e) => ReleaseLighting();
            foreach (string name in new[] { "StaticMode", "BreatheMode", "CycleMode" })
                Find<RadioButton>(name).Checked += (s, e) => DraftChanged();
            window.PreviewKeyDown += async (s, e) =>
            {
                if (
                    Find<ScrollViewer>("LightingScroll").Visibility == Visibility.Visible
                    && Keyboard.Modifiers == ModifierKeys.Control
                    && e.Key == Key.Enter
                    && Find<Button>("ApplyButton").IsEnabled
                )
                {
                    e.Handled = true;
                    await Apply(false);
                }
                else if (
                    Find<ScrollViewer>("LightingScroll").Visibility == Visibility.Visible
                    && Keyboard.Modifiers == ModifierKeys.Control
                    && e.Key == Key.S
                    && Find<Button>("SavePreset").IsEnabled
                )
                {
                    e.Handled = true;
                    SavePreset();
                }
            };
        }

        void AddColours()
        {
            string[] names = { "Coral", "Candlelight", "Sage", "Mist", "Lavender" };
            string[] colours = { "#F39485", "#FFD5A0", "#A6C6AD", "#A7C8DE", "#B7A6D9" };
            for (int i = 0; i < names.Length; i++)
            {
                string colour = colours[i];
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(
                    new System.Windows.Shapes.Ellipse
                    {
                        Width = 10,
                        Height = 10,
                        Fill = (Brush)new BrushConverter().ConvertFromString(colour),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                    }
                );
                content.Children.Add(new TextBlock { Text = names[i], FontSize = 11 });
                var button = new Button
                {
                    Content = content,
                    Padding = new Thickness(9, 7, 9, 7),
                    Margin = new Thickness(0, 0, 6, 6),
                    Background = Brushes.Transparent,
                };
                System.Windows.Automation.AutomationProperties.SetName(button, names[i]);
                button.Click += (s, e) =>
                {
                    Find<TextBox>("Hex").Text = colour;
                    DraftChanged();
                };
                colourButtons.Add(button);
                Find<WrapPanel>("Swatches").Children.Add(button);
            }
        }

        void Page(bool preferences)
        {
            HideMonitoring();
            HideAmbient();
            Find<ScrollViewer>("MousePage").Visibility = Visibility.Collapsed;
            Find<Border>("MouseApplyBar").Visibility = Visibility.Collapsed;
            Find<Border>("LightingStatus").Visibility = preferences
                ? Visibility.Collapsed
                : Visibility.Visible;
            Find<Grid>("LightingPage").Visibility = preferences ? Visibility.Collapsed : Visibility.Visible;
            Find<ScrollViewer>("LightingScroll").Visibility = preferences
                ? Visibility.Collapsed
                : Visibility.Visible;
            Find<ScrollViewer>("SettingsPage").Visibility = preferences
                ? Visibility.Visible
                : Visibility.Collapsed;
            Find<Border>("ApplyBar").Visibility = preferences ? Visibility.Collapsed : Visibility.Visible;
            Navigation(preferences ? "SettingsNav" : "LightingNav");
            if (!preferences && sessionConnected && unavailableChecks >= 4)
            {
                unavailableChecks = 0;
                ScheduleOpenRgbCheck(1);
            }
            Find<TextBlock>("PageTitle").Text = preferences
                ? "Set things up your way."
                : "Your lighting, made simple.";
        }

        bool ValidColour()
        {
            return Regex.IsMatch(Find<TextBox>("Hex").Text.Trim(), "^#[0-9A-Fa-f]{6}$");
        }

        void Preview()
        {
            bool valid = ValidColour();
            Find<TextBlock>("HexError").Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            if (valid)
            {
                lastValidColour = Find<TextBox>("Hex").Text.Trim();
                var colour = (Color)ColorConverter.ConvertFromString(Find<TextBox>("Hex").Text.Trim());
                Find<Border>("Swatch").Background = new SolidColorBrush(colour);
                if (wheel != null)
                    wheel.SetColour(colour);
            }
            DraftChanged();
        }

        void DraftChanged()
        {
            if (!uxReady || uxSync)
                return;
            CancelRestore();
            dirty = true;
            draftOff = false;
            if (activePreset != null)
            {
                activePreset = null;
                RefreshPresets();
            }
            QueueLiveLighting();
            SelectionChanged();
            if (aura == null)
                State("Lighting disconnected", "Refresh devices to connect your lighting.");
            else if (!zones.Any(z => z.Value.IsChecked == true))
                State("Choose devices", "Select the devices you want to change.");
            else if (!ValidColour() && Find<RadioButton>("CycleMode").IsChecked != true)
                State("Finish your colour", "Enter a full hex colour, such as #F39485.");
            else if (liveLightingWriting || liveLightingEdits.HasChanges)
                State("Updating lighting", "Changes apply live to the selected devices.");
        }

        static string FriendlyName(string name)
        {
            if (name == "GMMK Pro ISO")
                return "Keyboard";
            if (name.StartsWith("G.Skill DDR5"))
                return name.EndsWith("0x71") ? "Memory 1"
                    : name.EndsWith("0x73") ? "Memory 2"
                    : "Memory";
            if (name == "ROG Maximus Z690 Hero")
                return "Motherboard";
            return name;
        }

        static string DeviceCaption(string name)
        {
            if (name == "GMMK Pro ISO")
                return "GMMK Pro ISO";
            if (name.StartsWith("G.Skill DDR5"))
                return "G.Skill DDR5";
            return name == "ROG Maximus Z690 Hero"
                ? "Polymo & connected ARGB"
                : "OpenRGB · Static colour and Off";
        }

        static string DiscoveredZoneName(AuraZone zone)
        {
            return zone.Name == "Motherboard lighting"
                ? "Polymo display"
                : zone.Name.Replace("Addressable RGB Header", "ARGB header");
        }

        void EmptyDevices()
        {
            Find<StackPanel>("Devices").Children.Clear();
            Find<StackPanel>("Devices")
                .Children.Add(
                    new TextBlock
                    {
                        Text = "Your devices will appear here after connecting.",
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = ThemeBrush("MutedBrush"),
                        Margin = new Thickness(12),
                        FontSize = 12,
                    }
                );
        }

        void RenderDevices(ICollection<string> selection)
        {
            if (window == null)
                return;
            zones.Clear();
            deviceChecks.Clear();
            ClearDeviceColourReadouts();
            Find<StackPanel>("Devices").Children.Clear();
            foreach (var group in aura.Zones.GroupBy(z => z.DeviceName))
            {
                string deviceName = group.Key;
                var label = new StackPanel();
                label.Children.Add(DeviceColourHeading(deviceName));
                label.Children.Add(
                    new TextBlock
                    {
                        Text = DeviceCaption(deviceName),
                        Foreground = ThemeBrush("MutedBrush"),
                        FontSize = 11,
                        Margin = new Thickness(0, 5, 0, 0),
                        TextWrapping = TextWrapping.Wrap,
                    }
                );
                var header = new CheckBox
                {
                    Content = label,
                    Style = (Style)window.FindResource("DeviceChoice"),
                    ToolTip = deviceName,
                    Margin = new Thickness(0),
                };
                System.Windows.Automation.AutomationProperties.SetName(header, FriendlyName(deviceName));
                deviceChecks[deviceName] = header;
                var stack = new StackPanel();
                stack.Children.Add(header);
                var zonePanel = new StackPanel();
                bool showZonePicker = group.Count() > 1 || group.Any(zone =>
                    (zone.Name ?? "").IndexOf("header", StringComparison.OrdinalIgnoreCase) >= 0);
                foreach (var zone in group)
                {
                    var check = new CheckBox
                    {
                        Content = settings.LightingZoneName(zone.Key, DiscoveredZoneName(zone)),
                        IsChecked = selection == null ? !zone.SelectExplicitly : selection.Contains(zone.Key),
                        FontSize = 11,
                        Margin = new Thickness(8, 5, 0, 3),
                    };
                    zones[zone] = check;
                    if (showZonePicker)
                        zonePanel.Children.Add(LightingZoneRow(zone, check));
                    check.Click += (s, e) => LightingTargetsChanged();
                }
                header.Click += (s, e) =>
                {
                    foreach (var item in zones.Where(z => z.Key.DeviceName == deviceName))
                        item.Value.IsChecked = header.IsChecked == true;
                    LightingTargetsChanged();
                };
                if (showZonePicker)
                    stack.Children.Add(
                        new Expander
                        {
                            Header = "Choose zones",
                            Content = zonePanel,
                            Foreground = ThemeBrush("MutedBrush"),
                            FontSize = 11,
                            Margin = new Thickness(10, 7, 0, 0),
                        }
                    );
                Find<StackPanel>("Devices")
                    .Children.Add(new Border { Child = stack, Margin = new Thickness(0, 0, 0, 11) });
            }
            var hub = aura as LightingHub;
            if (hub != null)
            {
                var panel = Find<StackPanel>("Devices");
                foreach (var device in hub.Devices.Where(d => hub.Unavailable(d) != null))
                    panel.Children.Add(
                        new TextBlock
                        {
                            Text = device.DisplayName + " · " + hub.Unavailable(device),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 4, 0, 6),
                            Foreground = ThemeBrush("MutedBrush"),
                        }
                    );
                if (hub.Zones.Count == 0 && hub.Devices.Count == 0)
                    panel.Children.Add(
                        new TextBlock
                        {
                            Text =
                                hub.OpenRgbStatus != null
                                    ? "OpenRGB discovery is unavailable. A laptop keyboard appears here when a backend exposes its lighting."
                                    : "OpenRGB is connected and reports no controllers. Some laptop keyboards expose their lighting only through their manufacturer.",
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 8),
                        }
                    );
            }
            AddHardwareSetup(hub);
        }

        void SelectDevices(bool selected)
        {
            if (!selected)
                lightingSelection = null;
            foreach (var check in zones.Values)
                check.IsChecked = selected;
            LightingTargetsChanged();
        }

        void SelectionChanged()
        {
            if (window == null)
            {
                UpdateTrayQuick();
                return;
            }
            if (!uxReady)
                return;
            foreach (var header in deviceChecks)
            {
                var children = zones
                    .Where(z => z.Key.DeviceName == header.Key)
                    .Select(z => z.Value.IsChecked == true)
                    .ToArray();
                header.Value.IsChecked =
                    children.All(x => x) ? (bool?)true
                    : children.Any(x => x) ? (bool?)null
                    : false;
                var label = header.Value.Content as StackPanel;
                if (label != null)
                    ((TextBlock)label.Children[1]).Text =
                        children.Any(x => x) && !children.All(x => x)
                            ? children.Count(x => x) + " of " + children.Length + " zones selected"
                            : DeviceCaption(header.Key);
            }
            var chosen = zones.Where(z => z.Value.IsChecked == true).Select(z => z.Key).ToArray();
            RefreshDeviceColours(chosen);
            string[] names = chosen.Select(z => z.DeviceName).Distinct().ToArray();
            int total = deviceChecks.Count;
            string summary =
                names.Length == 0
                    ? (
                        total == 0 && aura is LightingHub
                            ? ((LightingHub)aura).DeviceSummary
                            : "Choose a device to get started"
                    )
                : names.Length == total && total > 1 ? "All " + total + " devices selected"
                : names.Length == 1 ? FriendlyName(names[0])
                : names.Length + " devices selected";
            Find<TextBlock>("SelectionSummary").Text = summary;
            Find<TextBlock>("SelectionSummary").ToolTip = String.Join(
                ", ",
                names.Select(FriendlyName).ToArray()
            );
            Find<TextBlock>("DeviceCount").Text =
                total == 0 ? "Refresh to find your devices." : names.Length + " of " + total + " selected";
            var hub = aura as LightingHub;
            bool breathe = hub != null && hub.Supports(chosen, "Breathing"),
                cycle = hub != null && hub.Supports(chosen, "Spectrum Cycle");
            Find<RadioButton>("BreatheMode").Visibility = breathe ? Visibility.Visible : Visibility.Collapsed;
            Find<RadioButton>("CycleMode").Visibility = cycle ? Visibility.Visible : Visibility.Collapsed;
            if (
                (!breathe && Find<RadioButton>("BreatheMode").IsChecked == true)
                || (!cycle && Find<RadioButton>("CycleMode").IsChecked == true)
            )
            {
                bool old = uxSync;
                uxSync = true;
                Find<RadioButton>("StaticMode").IsChecked = true;
                uxSync = old;
            }
            Find<StackPanel>("EffectsPanel").Visibility =
                breathe || cycle ? Visibility.Visible : Visibility.Collapsed;
            bool cycling = cycle && Find<RadioButton>("CycleMode").IsChecked == true;
            bool needsColour = !cycling && !draftOff;
            Find<TextBlock>("HexError").Visibility =
                ValidColour() || !needsColour ? Visibility.Collapsed : Visibility.Visible;
            Find<ContentControl>("WheelHost").IsEnabled = !cycling;
            Find<TextBox>("Hex").IsEnabled = !cycling;
            Find<Slider>("Brightness").IsEnabled = !cycling;
            foreach (var button in colourButtons)
                button.IsEnabled = !cycling;
            Find<TextBlock>("EffectHint").Text = cycling
                ? "Colour cycle uses the device's own palette and brightness."
                : "Effects run on the selected devices.";
            bool ready = aura != null && chosen.Length > 0 && !busy;
            Find<Button>("ApplyButton").IsEnabled = ready && (ValidColour() || !needsColour);
            Find<Button>("OffButton").IsEnabled = ready;
            Find<Button>("SavePreset").IsEnabled = ready && (ValidColour() || !needsColour);
            Find<Button>("SelectAll").IsEnabled = total > 0 && (!busy || liveLightingWriting);
            Find<Button>("SelectNone").IsEnabled = names.Length > 0 && (!busy || liveLightingWriting);
            Find<StackPanel>("Devices").IsEnabled = !busy || liveLightingWriting;
            Find<Button>("ConnectButton").IsEnabled = !busy;
            Find<Button>("ApplyButton").Content =
                busy ? "Applying…"
                : draftOff ? "Turn off"
                : cycling || Find<RadioButton>("BreatheMode").IsChecked == true ? "Apply effect"
                : "Apply colour";
            Find<TextBlock>("DraftHint").Text =
                names.Length == 0 ? "Select a device on the left."
                : aura == null ? "Refresh devices to connect lighting."
                : !ValidColour() && needsColour ? "Enter a full hex colour, such as #F39485."
                : liveLightingWriting || liveLightingEdits.HasChanges ? "Updating selected devices…"
                : "Changes apply live to the selected devices.";
            UpdateTrayQuick();
        }

        async Task Connect(bool restore, bool automatic = false)
        {
            if (restore)
            {
                await RestoreSavedLighting();
                return;
            }
            if (!automatic)
            {
                CancelRestore();
                unavailableChecks = 0;
            }
            int generation = restoreGeneration;
            if (automatic)
                await operation.WaitAsync();
            else if (!await operation.WaitAsync(0))
                return;
            if (
                lightingSuspended
                || quitting
                || exitDraining
                || (automatic && generation != restoreGeneration)
            )
            {
                operation.Release();
                return;
            }
            CaptureLightingSelection();
            ICollection<string> selection =
                lightingSelection ?? (settings.Last == null ? null : settings.Last.Zones);
            bool wasDirty = dirty;
            try
            {
                busy = true;
                SelectionChanged();
                State("Finding your lighting…", "Your current lighting will stay as it is.");
                Disconnect();
                if (!automatic || settings.Restore && settings.Last != null)
                {
                    await Task.Run((Action)OpenRgbService.TryStartManaged);
                    // A suspend can arrive while Windows is starting the backend.
                    if (
                        lightingSuspended
                        || quitting
                        || exitDraining
                        || (automatic && generation != restoreGeneration)
                    )
                        return;
                }
                sessionConnected = true;
                var backend = new LightingHub(
                    () => settings.Restore && !lightingSuspended && !exitDraining && !quitting
                );
                aura = backend;
                await backend.DiscoverAsync();
                if (aura != backend)
                    return;
                lightingSelection = selection;
                uxSync = true;
                RenderDevices(selection);
                uxSync = false;
                dirty = wasDirty;
                CaptureLightingSelection();
                var hub = (LightingHub)aura;
                UpdateOpenRgbStatus(hub);
                int count = aura.Zones.Select(z => z.DeviceName).Distinct().Count();
                int missing = LightingStateMemory
                    .Saved(settings)
                    .SelectMany(p => p.Zones)
                    .Distinct()
                    .Except(aura.Zones.Select(z => z.Key))
                    .Count();
                if (missing > 0)
                    hub.Notes.Add(
                        missing + " saved lighting zone(s) are unavailable. Their saved colours are retained."
                    );
                string details = String.Join(" ", hub.Notes.Where(note => note != hub.OpenRgbStatus));
                if (details.Length == 0 && count > 0)
                    details = "Select devices, then choose a colour. Changes apply live.";
                if (details.Length == 0 && count == 0 && hub.Devices.Count > 0)
                    details = "See each controller below for its capabilities.";
                State(hub.DeviceSummary, details);
                RenderLightingDiagnostics(hub);
            }
            catch (Exception e)
            {
                uxSync = false;
                Disconnect();
                State("Couldn't connect to lighting", e.GetBaseException().Message);
            }
            finally
            {
                busy = false;
                SelectionChanged();
                operation.Release();
                ScheduleOpenRgbCheck(10);
            }
        }

        void RenderLightingDiagnostics(LightingHub hub)
        {
            if (window == null || hub == null)
                return;
            Find<TextBox>("Diagnostics").Text =
                hub.Firmware
                + "\r\n\r\n"
                + String.Join(
                    "\r\n",
                    hub.Devices.Select(d =>
                        d.DisplayName
                        + " · "
                        + d.Version
                        + " · "
                        + (hub.Unavailable(d) ?? "Colour controls available")
                    )
                )
                + "\r\n"
                + String.Join("\r\n", hub.Notes);
        }

        void Disconnect()
        {
            CaptureLightingSelection();
            CancelLiveLighting();
            if (aura != null)
            {
                aura.Dispose();
                aura = null;
            }
            zones.Clear();
            deviceChecks.Clear();
            ClearDeviceColourReadouts();
            if (window != null)
                EmptyDevices();
            SelectionChanged();
            if (tray != null)
                tray.Text = "EmberRGB · Disconnected";
        }

        void ReleaseLighting()
        {
            if (busy)
                return;
            CancelRestore();
            sessionConnected = false;
            reconnect.Stop();
            openRgbRecoveryTimer.Stop();
            UpdateOpenRgbStatus(null);
            Disconnect();
            State("Lighting access released", "You can open VIA now. Refresh devices to reconnect.");
        }

        LightingPreset ReadPreset()
        {
            if (window == null)
            {
                var targets = SelectedLightingZones().Select(z => z.Key).ToArray();
                if (targets.Length == 0)
                    throw new ArgumentException("Choose at least one device.");
                var copy = LightingStateMemory.Copy(TrayLightingDraft, targets);
                if (draftOff)
                    copy.Mode = 0;
                return copy;
            }
            bool needsColour = !draftOff && Find<RadioButton>("CycleMode").IsChecked != true;
            if (!ValidColour() && needsColour)
                throw new ArgumentException("Enter a hex colour such as #F39485.");
            var selected = zones.Where(z => z.Value.IsChecked == true).Select(z => z.Key.Key).ToList();
            if (selected.Count == 0)
                throw new ArgumentException("Choose at least one device.");
            return new LightingPreset
            {
                Name = Find<TextBox>("PresetName").Text.Trim(),
                Colour = (
                    ValidColour() ? Find<TextBox>("Hex").Text.Trim() : lastValidColour
                ).ToUpperInvariant(),
                Brightness = (int)Find<Slider>("Brightness").Value,
                Mode =
                    draftOff ? 0
                    : Find<RadioButton>("BreatheMode").IsChecked == true ? 2
                    : Find<RadioButton>("CycleMode").IsChecked == true ? 4
                    : 1,
                Zones = selected,
            };
        }

        async Task Apply(bool restore)
        {
            CancelLiveLighting();
            CancelRestore();
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                if (aura == null)
                    throw new ArgumentException("Refresh devices to connect your lighting.");
                var preset = ReadPreset();
                var colour = (Color)ColorConverter.ConvertFromString(preset.Colour);
                double scale = preset.Brightness / 100.0;
                busy = true;
                SelectionChanged();
                await aura.ApplyAsync(
                    SelectedLightingZones(),
                    (byte)Math.Round(colour.R * scale),
                    (byte)Math.Round(colour.G * scale),
                    (byte)Math.Round(colour.B * scale),
                    preset.Mode
                );
                LightingStateMemory.Remember(settings, preset);
                dirty = false;
                try
                {
                    settings.Save();
                    State(
                        restore ? "Lighting restored" : "Lighting applied",
                        "Your selected devices are updated."
                    );
                }
                catch (Exception e)
                {
                    State("Lighting applied; settings weren't saved", e.Message);
                }
            }
            catch (Exception e)
            {
                State("Couldn't apply lighting", e.Message);
                if (e is IOException || e is ObjectDisposedException)
                    HandleLightingWriteFailure();
            }
            finally
            {
                busy = false;
                SelectionChanged();
                operation.Release();
            }
        }

        async Task ApplyOff()
        {
            CancelLiveLighting();
            CancelRestore();
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                if (aura == null)
                    throw new ArgumentException("Refresh devices to connect your lighting.");
                var chosen = SelectedLightingZones().ToArray();
                if (chosen.Length == 0)
                    throw new ArgumentException("Choose at least one device.");
                busy = true;
                SelectionChanged();
                await aura.ApplyAsync(chosen, 0, 0, 0, 0);
                draftOff = true;
                var off = ReadPreset();
                off.Mode = 0;
                LightingStateMemory.Remember(settings, off);
                dirty = false;
                SaveSettings();
                State("Selected lights are off", "Choose a colour to turn them back on.");
            }
            catch (Exception e)
            {
                State("Couldn't turn off lighting", e.Message);
                if (e is IOException || e is ObjectDisposedException)
                    HandleLightingWriteFailure();
            }
            finally
            {
                busy = false;
                SelectionChanged();
                operation.Release();
            }
        }

        void SavePreset()
        {
            if (busy)
                return;
            try
            {
                var preset = ReadPreset();
                var dialog = new Window
                {
                    Title = "Save preset",
                    Owner = window,
                    Icon = window.Icon,
                    Width = 430,
                    Height = 270,
                    ResizeMode = ResizeMode.NoResize,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Background = ThemeBrush("CanvasBrush"),
                    Foreground = ThemeBrush("TextBrush"),
                    FontFamily = new FontFamily("Segoe UI"),
                    ShowInTaskbar = false,
                };
                var panel = new StackPanel { Margin = new Thickness(24) };
                panel.Children.Add(
                    new TextBlock
                    {
                        Text = "Save this lighting",
                        FontSize = 20,
                        FontWeight = FontWeights.SemiBold,
                    }
                );
                panel.Children.Add(
                    new TextBlock
                    {
                        Text = "Keeps this colour, brightness and device selection.",
                        FontSize = 11,
                        Margin = new Thickness(0, 8, 0, 14),
                        Foreground = ThemeBrush("MutedBrush"),
                    }
                );
                var name = new TextBox
                {
                    Text = String.IsNullOrWhiteSpace(preset.Name) ? "My lighting" : preset.Name,
                    MaxLength = 80,
                    Style = (Style)window.FindResource(typeof(TextBox)),
                };
                System.Windows.Automation.AutomationProperties.SetName(name, "Preset name");
                panel.Children.Add(name);
                var hint = new TextBlock
                {
                    FontSize = 10,
                    Foreground = ThemeBrush("AccentBrush"),
                    Margin = new Thickness(0, 7, 0, 12),
                };
                panel.Children.Add(hint);
                var buttons = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                var cancel = new Button
                {
                    Content = "Cancel",
                    IsCancel = true,
                    Style = (Style)window.FindResource(typeof(Button)),
                    Margin = new Thickness(0, 0, 8, 0),
                };
                var save = new Button
                {
                    Content = "Save preset",
                    IsDefault = true,
                    Style = (Style)window.FindResource(typeof(Button)),
                    Background = ThemeBrush("AccentBrush"),
                    Foreground = ThemeBrush("OnAccentBrush"),
                };
                buttons.Children.Add(cancel);
                buttons.Children.Add(save);
                panel.Children.Add(buttons);
                dialog.Content = panel;
                Action validate = () =>
                {
                    bool exists = settings.Presets.Any(p =>
                        String.Equals(p.Name, name.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                    );
                    hint.Text = exists ? "This name already exists. Saving will update that preset." : "";
                    save.Content = exists ? "Update preset" : "Save preset";
                    save.IsEnabled = name.Text.Trim().Length > 0;
                };
                name.TextChanged += (s, e) => validate();
                validate();
                save.Click += (s, e) => dialog.DialogResult = true;
                dialog.SourceInitialized += (s, e) =>
                    NativeChrome.Apply(new WindowInteropHelper(dialog).Handle);
                dialog.Loaded += (s, e) =>
                {
                    name.Focus();
                    name.SelectAll();
                };
                if (dialog.ShowDialog() != true)
                    return;
                preset.Name = name.Text.Trim();
                if (
                    settings.Presets.Count >= 100
                    && !settings.Presets.Any(p =>
                        String.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase)
                    )
                )
                    throw new InvalidOperationException("The 100 preset limit has been reached.");
                settings.Presets.RemoveAll(p =>
                    String.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase)
                );
                settings.Presets.Add(preset);
                settings.Save();
                Find<TextBox>("PresetName").Text = preset.Name;
                activePreset = preset.Name;
                RefreshPresets();
                State(
                    "Preset saved",
                    preset.Name + " is ready for next time. Saving doesn't change your lights."
                );
            }
            catch (Exception e)
            {
                State("Couldn't save the preset", e.Message);
            }
        }

        void LoadPreset(LightingPreset preset)
        {
            if (preset == null)
                return;
            if (window == null)
            {
                trayLightingDraft = LightingStateMemory.Copy(preset, preset.Zones);
                lightingSelection = new List<string>(preset.Zones);
                draftOff = preset.Mode == 0;
                UpdateTrayQuick();
                return;
            }
            uxSync = true;
            Find<TextBox>("Hex").Text = preset.Colour;
            Find<Slider>("Brightness").Value = preset.Brightness;
            Find<TextBox>("PresetName").Text = preset.Name;
            Find<RadioButton>("StaticMode").IsChecked = preset.Mode == 0 || preset.Mode == 1;
            Find<RadioButton>("BreatheMode").IsChecked = preset.Mode == 2;
            Find<RadioButton>("CycleMode").IsChecked = preset.Mode == 4;
            foreach (var zone in zones)
                zone.Value.IsChecked = preset.Zones.Contains(zone.Key.Key);
            draftOff = preset.Mode == 0;
            activePreset = preset.Name;
            uxSync = false;
            dirty = true;
            SelectionChanged();
            RefreshPresets();
        }

        void RefreshPresets()
        {
            var panel = Find<WrapPanel>("Presets");
            panel.Children.Clear();
            Find<TextBlock>("PresetEmpty").Visibility =
                settings.Presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var preset in settings.Presets)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(
                    new System.Windows.Shapes.Ellipse
                    {
                        Width = 10,
                        Height = 10,
                        Fill = (Brush)new BrushConverter().ConvertFromString(preset.Colour),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                    }
                );
                content.Children.Add(new TextBlock { Text = preset.Name, FontSize = 11 });
                var button = new Button
                {
                    Content = content,
                    Padding = new Thickness(11, 7, 11, 7),
                    Margin = new Thickness(0, 0, 8, 5),
                    BorderBrush =
                        activePreset == preset.Name ? ThemeBrush("AccentBrush") : ThemeBrush("TrackBrush"),
                };
                System.Windows.Automation.AutomationProperties.SetName(button, "Load preset " + preset.Name);
                button.Click += (s, e) =>
                {
                    LoadPreset(preset);
                    CancelRestore();
                    QueueLiveLighting();
                    SelectionChanged();
                    State(
                        preset.Name + " selected",
                        liveLightingEdits.HasChanges || liveLightingWriting ? "Updating its saved devices."
                            : aura == null ? "Refresh devices to connect your lighting."
                            : "No saved targets are connected. Refresh devices when they are available."
                    );
                };
                panel.Children.Add(button);
            }
        }
    }
}
