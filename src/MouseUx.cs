using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        MouseState mouseState;
        Task<PointingInventory> pointingRead;
        PointingInventory pointing;
        int displayedSpeed;
        List<PointerTelemetry> otherPointers = new List<PointerTelemetry>();

        string OtherPointerDetails()
        {
            if (pointing == null)
                return "";
            return String.Join("\n", otherPointers
                .Select(p => p.Name + " · " + p.Description
                    + (p.Percent.HasValue ? " · " + p.Percent + "%" : ""))
                .Concat(pointing.Devices.Where(d => !d.ViperReceiver && !otherPointers.Any(p => p.Device == d))
                    .Select(d => d.Caption)));
        }

        async Task<PointingInventory> ReadPointing(int generation)
        {
            if (pointingRead == null)
                pointingRead = Task.Run((Func<PointingInventory>)WindowsPointingDevices.Read);
            var found = await pointingRead;
            if (generation != mouseGeneration)
                throw new IOException(
                    "Pointing devices changed during discovery. Refresh to read them again."
                );
            pointing = found;
            return found;
        }

        void RenderWindowsPointers(PointingInventory inventory, string status)
        {
            mouseState = null;
            quickMouse = null;
            quickPointer = null;
            quickMouseError = status ?? inventory.Error;
            Find<TextBlock>("MouseModel").Text = inventory.Heading;
            Find<TextBlock>("MouseConnection").Text =
                inventory.Devices.Length == 1
                    ? String.Join(
                        " · ",
                        new[]
                        {
                            inventory.Devices[0].Product != inventory.Devices[0].Name
                                ? inventory.Devices[0].Product
                                : null,
                            inventory.Devices[0].Transport ?? "Windows pointing device",
                            inventory.Devices[0].WindowsBattery.HasValue
                                ? "Windows battery " + inventory.Devices[0].WindowsBattery.Value + "%"
                                : null,
                        }.Where(s => !String.IsNullOrEmpty(s))
                    )
                    : inventory.Details;
            Find<TextBlock>("MouseBattery").Text = "";
            Find<TextBlock>("MouseStatus").Text =
                status
                ?? inventory.Error
                ?? (
                    inventory.Devices.Length == 0
                        ? "Windows reported no connected pointing devices."
                        : "Windows pointer controls are available below. This device has no verified onboard settings adapter."
                );
            if (!inventory.HasReceiver && inventory.Error == null)
                ForgetHeaderBattery();
        }

        void RefreshPointerSpeed()
        {
            try
            {
                displayedSpeed = WindowsPointerSpeed.Read();
                Find<Slider>("PointerSpeed").Value = displayedSpeed;
                Find<TextBlock>("PointerSpeedStatus").Text = "";
            }
            catch (Exception e)
            {
                displayedSpeed = 0;
                Find<TextBlock>("PointerSpeedStatus").Text = e.GetBaseException().Message;
            }
            Find<Slider>("PointerSpeed").IsEnabled = displayedSpeed != 0;
            Find<TextBlock>("PointerSpeedValue").Text = displayedSpeed == 0 ? "—" : displayedSpeed.ToString();
            Find<Button>("ApplyPointerSpeed").IsEnabled = false;
        }

        bool mouseSync;
        readonly System.Windows.Threading.DispatcherTimer mouseReconnect =
            new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        int mouseGeneration;
        readonly Dictionary<int, RadioButton> mouseRates = new Dictionary<int, RadioButton>();

        void ConfigureMouse()
        {
            var speed = Find<Slider>("PointerSpeed");
            var apply = Find<Button>("ApplyPointerSpeed");
            speed.ValueChanged += (s, e) =>
            {
                Find<TextBlock>("PointerSpeedValue").Text = ((int)speed.Value).ToString();
                apply.IsEnabled = displayedSpeed != 0 && (int)speed.Value != displayedSpeed;
            };
            apply.Click += async (s, e) =>
            {
                int target = (int)speed.Value,
                    before = displayedSpeed;
                apply.IsEnabled = false;
                speed.IsEnabled = false;
                string error = null;
                try
                {
                    await Task.Run(
                        () =>
                            WindowsPointerSpeed.Apply(
                                before,
                                target,
                                WindowsPointerSpeed.Read,
                                WindowsPointerSpeed.Write
                            )
                    );
                }
                catch (Exception failure)
                {
                    error = failure.GetBaseException().Message;
                }
                RefreshPointerSpeed();
                if (error != null)
                    Find<TextBlock>("PointerSpeedStatus").Text = error;
            };
            mouseReconnect.Tick += async (s, e) =>
            {
                mouseReconnect.Stop();
                if (quitting || exitDraining || !window.IsVisible || activeNavigation != "MouseNav")
                    return;
                if (busy)
                {
                    mouseReconnect.Start();
                    return;
                }
                await RefreshMouse();
            };
            Find<Button>("MouseNav").Click += async (s, e) =>
            {
                HideMonitoring();
                HideAmbient();
                Find<Grid>("LightingPage").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("LightingScroll").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("SettingsPage").Visibility = Visibility.Collapsed;
                Find<Border>("LightingStatus").Visibility = Visibility.Collapsed;
                Find<Border>("ApplyBar").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("MousePage").Visibility = Visibility.Visible;
                Find<Border>("MouseApplyBar").Visibility = Visibility.Visible;
                Find<TextBlock>("PageTitle").Text = "Your mouse, your way.";
                Navigation("MouseNav");
                RefreshPointerSpeed();
                if (mouseState == null)
                    await RefreshMouse();
                else
                    MouseDraft();
            };
            Find<Button>("MouseRefresh").Click += async (s, e) =>
            {
                pointingRead = null;
                RefreshPointerSpeed();
                await RefreshMouse();
            };
            ConfigureLiveMouse();
            foreach (int hz in RazerProtocol.PollingRates)
            {
                var choice = new RadioButton
                {
                    Content = hz + " Hz",
                    GroupName = "MousePolling",
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 7, 8),
                    Style = (Style)window.FindResource(typeof(RadioButton)),
                };
                choice.Checked += (s, e) =>
                {
                    MouseEdited();
                    CommitMouseFields(false, true, false);
                };
                mouseRates.Add(hz, choice);
                Find<WrapPanel>("MouseRates").Children.Add(choice);
            }
            Find<TextBox>("MouseDpiX").TextChanged += (s, e) =>
            {
                if (!mouseSync && Find<CheckBox>("MouseLinkDpi").IsChecked == true)
                    Find<TextBox>("MouseDpiY").Text = Find<TextBox>("MouseDpiX").Text;
                MouseEdited();
            };
            Find<TextBox>("MouseDpiY").TextChanged += (s, e) => MouseEdited();
            Find<TextBox>("MouseIdle").TextChanged += (s, e) => MouseEdited();
            Find<CheckBox>("MouseLinkDpi").Click += (s, e) =>
            {
                bool linked = Find<CheckBox>("MouseLinkDpi").IsChecked == true;
                Find<TextBox>("MouseDpiY").IsEnabled = !linked;
                if (linked)
                    Find<TextBox>("MouseDpiY").Text = Find<TextBox>("MouseDpiX").Text;
                MouseEdited();
                CommitMouseFields(true, false, false);
            };
        }

        string activeNavigation = "MonitoringNav";

        void Navigation(string active)
        {
            activeNavigation = active;
            UpdateDashboardSceneHeader();
            HideAdditionalPages(active);
            foreach (string name in NavigationIds)
            {
                var button = Find<Button>(name);
                bool selected = name == active;
                button.Background = Brushes.Transparent;
                button.Tag = selected ? "True" : "False";
                System.Windows.Automation.AutomationProperties.SetHelpText(
                    button,
                    selected ? "Current page" : ""
                );
                var row = button.Content as StackPanel;
                if (row != null && row.Children.Count > 0 && row.Children[0] is SidebarIcon)
                    ((SidebarIcon)row.Children[0]).IsActive = selected;
            }
            Find<TextBlock>("PageHeading").Text =
                active == "MonitoringNav" ? "Monitoring"
                : active == "SpecsNav" ? "System specs"
                : active == "DisplaysNav" ? "Displays"
                : active == "HomeAssistantNav" ? "Home Assistant"
                : active == "LightingNav" ? "Device lighting"
                : active == "AmbientNav" ? "Ambient lighting"
                : active == "MouseNav" ? "Mouse"
                : active == "ScenesNav" ? "Scenes"
                : "Preferences";
        }

        bool MouseValues(out int x, out int y, out int hz, out int idle)
        {
            x = y = hz = idle = 0;
            decimal minutes;
            if (
                !Int32.TryParse(Find<TextBox>("MouseDpiX").Text, out x)
                || x < 100
                || x > 35000
                || !Int32.TryParse(Find<TextBox>("MouseDpiY").Text, out y)
                || y < 100
                || y > 35000
            )
                return false;
            hz = mouseRates.Where(p => p.Value.IsChecked == true).Select(p => p.Key).FirstOrDefault();
            if (
                !Decimal.TryParse(
                    Find<TextBox>("MouseIdle").Text,
                    NumberStyles.AllowDecimalPoint,
                    CultureInfo.CurrentCulture,
                    out minutes
                )
                || minutes < 1
                || minutes > 15
            )
                return false;
            idle = (int)Math.Round(minutes * 60, MidpointRounding.AwayFromZero);
            return hz != 0;
        }

        void MouseDraft()
        {
            if (window == null)
            {
                UpdateTrayQuick();
                return;
            }
            if (mouseSync)
                return;
            int x,
                y,
                hz,
                idle;
            bool valid = MouseValues(out x, out y, out hz, out idle);
            bool changed =
                mouseState != null
                && (
                    x != mouseState.DpiX
                    || y != mouseState.DpiY
                    || hz != mouseState.Polling
                    || idle != mouseState.IdleSeconds
                );
            if (activeNavigation == "MouseNav")
                Find<Border>("MouseApplyBar").Visibility =
                    mouseState == null ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("MouseApply").IsEnabled = !busy && mouseState != null && valid && changed;
            Find<Button>("MouseRefresh").IsEnabled = !busy;
            var availability = mouseState == null ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("MouseControls").Visibility = availability;
            Find<Expander>("MouseOnboard").Visibility = availability;
            Find<TextBlock>("MouseInstructions").Visibility = availability;
            Find<StackPanel>("MouseInputs").IsEnabled = (!busy || mouseWriteActive) && mouseState != null;
            Find<TextBlock>("MouseSummary").Text =
                mouseState == null ? "Refresh to read your mouse settings."
                : !valid ? "Check your settings"
                : mouseWriteActive || mousePending != null ? "Saving your mouse settings…"
                : changed ? "Finish editing to save"
                : "Your mouse is up to date";
            Find<TextBlock>("MouseHint").Text =
                mouseState == null ? "Your existing settings stay as they are."
                : !valid ? "DPI: 100–35,000. Sleep: 1–15 minutes."
                : "Polling saves immediately. Press Enter or leave a DPI/sleep field to save it.";
            UpdateTrayQuick();
        }

        void RenderMouse(MouseState state, bool preserveDraft = false)
        {
            mouseState = state;
            quickPointer = null;
            mouseSync = true;
            PublishHeaderBattery(state.BatteryRaw, state.ChargeKnown && state.Charging);
            quickMouse = new QuickMouseState
            {
                Polling = state.Polling,
                BatteryRaw = state.BatteryRaw,
                Charging = state.Charging,
                ChargeKnown = state.ChargeKnown,
            };
            quickMouseError = null;
            if (window == null)
            {
                mouseSync = false;
                UpdateTrayQuick();
                return;
            }
            Find<TextBlock>("MouseModel").Text = MouseAdapterModel.WirelessName;
            if (!preserveDraft)
            {
                Find<TextBox>("MouseDpiX").Text = state.DpiX.ToString();
                Find<TextBox>("MouseDpiY").Text = state.DpiY.ToString();
                Find<CheckBox>("MouseLinkDpi").IsChecked = state.DpiX == state.DpiY;
                Find<TextBox>("MouseDpiY").IsEnabled = state.DpiX != state.DpiY;
                Find<TextBox>("MouseIdle").Text = (state.IdleSeconds / 60m).ToString(
                    "0.##",
                    CultureInfo.CurrentCulture
                );
                mouseRates[state.Polling].IsChecked = true;
            }
            Find<TextBlock>("MouseBattery").Text = state.BatteryRaw < 0 ? "—" : state.BatteryPercent + "%";
            Find<TextBlock>("MouseConnection").Text =
                "Wireless · Firmware "
                + state.Firmware
                + " · "
                + (
                    !state.ChargeKnown ? "Charging status unavailable"
                    : state.Charging ? "Charging"
                    : "On battery"
                );
            string others = OtherPointerDetails();
            if (others.Length != 0)
                Find<TextBlock>("MouseConnection").Text += "\n\nAlso connected\n" + others;
            Find<TextBlock>("MouseStatus").Text =
                state.Notes.Count == 0
                    ? "Read from your mouse at "
                        + DateTime.Now.ToString("t")
                        + ". Refresh for a new battery reading."
                    : "Settings ready. " + String.Join(" ", state.Notes);
            Find<TextBlock>("MouseDetails").Text =
                "Reported active stage: "
                + (state.ActiveStage == 0 ? "unavailable" : state.ActiveStage.ToString())
                + ". Low-battery threshold: "
                + (
                    state.LowBatteryRaw < 0
                        ? "unavailable"
                        : Math.Round(state.LowBatteryRaw * 100.0 / 255) + "% (read-only)"
                )
                + ".\nDPI, polling and sleep settings retained after closing the control connection in testing. Power-cycle persistence is not yet verified. Button remapping, macros and calibration are not included.";
            var stages = Find<WrapPanel>("MouseStages");
            stages.Children.Clear();
            if (state.StageX.Length == 0)
                stages.Children.Add(
                    new TextBlock { Text = "Stage table unavailable. Refresh to try again.", FontSize = 12 }
                );
            for (int i = 0; i < state.StageX.Length; i++)
                stages.Children.Add(
                    new Border
                    {
                        CornerRadius = new CornerRadius(9),
                        Background = ThemeBrush("RaisedBrush"),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 8, 8),
                        Child = new TextBlock
                        {
                            Text =
                                (i + 1)
                                + " · "
                                + state.StageX[i]
                                + (
                                    state.StageX[i] == state.StageY[i]
                                        ? " DPI"
                                        : " / " + state.StageY[i] + " DPI"
                                ),
                            FontSize = 12,
                        },
                    }
                );
            mouseSync = false;
            MouseDraft();
        }

        void InvalidateMouse(bool rediscover = false)
        {
            pointingRead = null;
            pointing = null;
            otherPointers.Clear();
            mouseReconnect.Stop();
            if (rediscover && window != null && window.IsVisible && !quitting && !exitDraining)
                headerBatteryTimer.Start();
            if (
                rediscover
                && !quitting
                && !exitDraining
                && window != null && window.IsVisible
                && activeNavigation == "MouseNav"
            )
                mouseReconnect.Start();
            CancelPendingMouseChange();
            mouseGeneration++;
            mouseState = null;
            if (window != null)
                Find<TextBlock>("MouseModel").Text = "Pointing devices";
            ForgetHeaderBattery();
            quickMouse = null;
            quickPointer = null;
            quickMouseError = "Devices changed. Refresh the mouse.";
            if (window != null)
            {
                Find<TextBlock>("MouseBattery").Text = "—";
                Find<TextBlock>("MouseStatus").Text = "Devices changed or Windows resumed. Refresh before changing mouse settings.";
            }
            MouseDraft();
        }

        async Task RefreshMouse()
        {
            if (!await operation.WaitAsync(0))
                return;
            CancelPendingMouseChange();
            int generation = mouseGeneration;
            try
            {
                busy = true;
                SelectionChanged();
                MouseDraft();
                Find<TextBlock>("MouseStatus").Text = "Reading your mouse…";
                if (pointingRead != null && pointingRead.IsCompleted)
                    pointingRead = null;
                var inventory = await ReadPointing(generation);
                var telemetry = await Task.Run(() => PointerTelemetry.ReadAll(inventory, true));
                if (generation != mouseGeneration || quitting)
                    return;
                otherPointers = telemetry;
                if (!inventory.HasReceiver && inventory.Error == null)
                {
                    RenderWindowsPointers(inventory, null);
                    var batteries = telemetry.Where(p => p.Percent.HasValue).Take(2).ToArray();
                    quickPointer = batteries.Length == 1 ? batteries[0] : null;
                    PublishPointerBattery(quickPointer);
                    if (telemetry.Count > 0)
                    {
                        if (telemetry.Count == 1 && inventory.Devices.Count(d => !d.Touchpad) == 1)
                        {
                            Find<TextBlock>("MouseModel").Text = telemetry[0].Name;
                            Find<TextBlock>("MouseBattery").Text = telemetry[0].Percent.HasValue
                                ? telemetry[0].Percent + "%" : "";
                        }
                        Find<TextBlock>("MouseConnection").Text = OtherPointerDetails();
                        Find<TextBlock>("MouseStatus").Text = "Device readings are read-only. Adjust Windows pointer speed below.";
                    }
                    return;
                }
                var state = await Task.Run(() =>
                {
                    using (var mouse = new RazerMouse(true))
                        return mouse.ReadState();
                });
                if (generation != mouseGeneration)
                    return;
                RenderMouse(state);
            }
            catch (Exception e)
            {
                if (generation == mouseGeneration)
                {
                    RenderWindowsPointers(
                        pointing ?? new PointingInventory(new PointingDevice[0]),
                        e.GetBaseException().Message
                    );
                    if (otherPointers.Count != 0)
                        Find<TextBlock>("MouseConnection").Text = OtherPointerDetails();
                    MarkHeaderBatteryUnavailable();
                }
            }
            finally
            {
                busy = false;
                SelectionChanged();
                MouseDraft();
                operation.Release();
            }
        }

        async Task ApplyMouse()
        {
            CommitMouseFields(true, true, true);
            mouseLiveTimer.Stop();
            await FlushMouseChange();
        }
    }
}
