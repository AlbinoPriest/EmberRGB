using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        HardwareDiagnostics diagnosticView;

        Button HardwareReviewButton(bool fromPreferences)
        {
            var button = new Button
            {
                Content = "Hardware diagnostics  ›",
                ToolTip = "Review detected devices, available readings and sensor sources.",
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 12,
            };
            button.Click += (s, e) => ShowHardwareDiagnostics(fromPreferences);
            return button;
        }

        void AddHardwareWelcome(Panel root)
        {
            var actions = new DockPanel();
            var dismiss = new Button
            {
                Content = "Dismiss",
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(8, 5, 8, 5),
            };
            DockPanel.SetDock(dismiss, Dock.Right);
            actions.Children.Add(dismiss);
            var review = HardwareReviewButton(false);
            DockPanel.SetDock(review, Dock.Right);
            actions.Children.Add(review);
            var intro = MonitorLabel("Welcome to EmberRGB", 15);
            intro.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(intro);
            var items = new StackPanel();
            items.Children.Add(actions);
            var hint = MonitorLabel(
                "Monitoring starts automatically. Check your sensors here, then choose which devices to manage in Device lighting."
            );
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Foreground = MonitorMuted;
            hint.Margin = new Thickness(0, 6, 0, 0);
            items.Children.Add(hint);
            var card = MonitorCard(items);
            card.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(card);
            RoutedEventHandler finish = (s, e) =>
            {
                card.Visibility = Visibility.Collapsed;
                settings.NewProfile = false;
                SaveSettings();
            };
            review.Click += finish;
            dismiss.Click += finish;
        }

        // Reuse the same visibility gates, inventory and sampling lifecycle as the dashboard.
        void ShowHardwareDiagnostics(bool fromPreferences)
        {
            monitoringReturnOffset = monitoringPage.VerticalOffset;
            CloseMonitoringDetails();
            monitoringDetailKey = "Diagnostics";
            diagnosticView = new HardwareDiagnostics(this, fromPreferences);
            monitoringDetailPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = diagnosticView.Body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(monitoringDetailPage, 1);
            Grid.SetRowSpan(monitoringDetailPage, 3);
            Find<Grid>("ContentRoot").Children.Add(monitoringDetailPage);
            monitoringPage.Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("SettingsPage").Visibility = Visibility.Collapsed;
            Find<TextBlock>("PageHeading").Text = "Hardware diagnostics";
            Find<TextBlock>("PageTitle").Text = "Detected devices and sensor availability.";
            MonitoringVisibility();
        }

        sealed class HardwareDiagnostics
        {
            internal readonly bool FromPreferences;
            internal readonly StackPanel Body = new StackPanel();
            readonly TextBlock status,
                processor,
                graphics,
                board,
                power,
                capabilities,
                devices,
                readings;
            SystemSpecInventory renderedInventory;
            readonly Expander catalogue;
            readonly App app;
            readonly StackPanel results = new StackPanel();

            internal HardwareDiagnostics(App owner, bool fromPreferences)
            {
                app = owner;
                FromPreferences = fromPreferences;
                var back = new Button
                {
                    Content = fromPreferences ? "‹  Back to Preferences" : "‹  Back to Monitoring",
                    Foreground = app.ThemeBrush("AccentBrush"),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0, 5, 6, 5),
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                back.Click += (s, e) => app.ReturnFromMonitoringDetails();
                Body.Children.Add(back);
                Body.Children.Add(app.MonitorLabel("Hardware diagnostics", 20));
                status = Description();
                Body.Children.Add(status);
                Body.Children.Add(results);
                processor = Section("Processor");
                graphics = Section("Graphics");
                board = Section("Motherboard & cooling");
                power = Section("Power supply");
                capabilities = Section("Device controls");
                devices = Section("Device inventory");
                readings = Description();
                catalogue = new Expander
                {
                    Header = "Sensor sources",
                    Content = readings,
                    Foreground = app.window.Foreground,
                };
                results.Children.Add(catalogue);
                Clear();
            }

            internal void Clear()
            {
                results.Visibility = Visibility.Collapsed;
                status.Text = "Waiting for a fresh sample…";
            }

            TextBlock Description()
            {
                var text = app.MonitorLabel("");
                text.TextWrapping = TextWrapping.Wrap;
                text.Foreground = app.MonitorMuted;
                text.Margin = new Thickness(0, 5, 0, 8);
                return text;
            }

            TextBlock Section(string title)
            {
                var body = new StackPanel();
                body.Children.Add(app.MonitorLabel(title, 15));
                var text = Description();
                body.Children.Add(text);
                // Detail cards are temporary. Keep them out of the dashboard's persistent layout list.
                results.Children.Add(
                    new Border
                    {
                        Child = body,
                        Background = app.ThemeBrush("SurfaceBrush"),
                        Padding = new Thickness(14, 11, 14, 4),
                        CornerRadius = new CornerRadius(12),
                        Margin = new Thickness(0, 0, 0, 8),
                    }
                );
                return text;
            }

            static string Reading(double? value, string unit, string source, string absent)
            {
                if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                    return absent;
                return value.Value.ToString("0.#")
                    + " "
                    + unit
                    + "  ·  "
                    + (String.IsNullOrWhiteSpace(source) ? "Source unavailable" : source);
            }

            static string Power(MonitorSnapshot sample, SensorMetric metric, double? watts)
            {
                var reading = sample.Sensors.FirstOrDefault(r => r.Metric == metric && r.HasValidValue);
                string source = reading == null ? null : reading.Provider;
                return Reading(watts, "W", source, "No power reading reported for this device.");
            }

            void RenderInventory(SystemSpecInventory inventory)
            {
                if (inventory == renderedInventory && devices.Text.Length > 0)
                    return;
                renderedInventory = inventory;
                MonitorText(
                    capabilities,
                    devices,
                    inventory == null
                        ? "Waiting for Windows inventory…"
                        : String.Join(
                            "\n",
                            inventory
                                .Items.Where(i => !String.IsNullOrWhiteSpace(i.Name))
                                .Select(i => i.Category + "  ·  " + i.Name)
                                .Concat(inventory.Unavailable)
                                .DefaultIfEmpty("Windows returned no devices.")
                        )
                );
            }

            internal void Render(MonitorSnapshot sample, SystemSpecInventory inventory, Settings settings)
            {
                results.Visibility = Visibility.Visible;
                MonitorText(
                    status,
                    DateTime.Now.ToString("HH:mm:ss")
                        + "  ·  "
                        + (sample.SensorStatus ?? "No provider status reported")
                );
                // Reuse the last device discovery. Opening diagnostics must not take ownership.
                MonitorText(
                    capabilities,
                    (
                        app.deviceChecks.Count == 0
                            ? "RGB  ·  No active devices. Refresh in Device lighting."
                            : "RGB  ·  " + app.deviceChecks.Count + " devices listed in Device lighting"
                    )
                        + "\nMouse  ·  "
                        + (
                            app.mouseState == null
                                ? "Windows pointer settings. Open Mouse to check device-specific support."
                                : "DPI and polling settings available."
                        )
                        + "\nCooling  ·  Readings only. Fan and pump control stays with your current controller."
                );
                var cpu = Reading(
                    sample.CpuTemperature,
                    "°C",
                    sample.CpuTemperatureSource,
                    "No CPU temperature reported. Check the sensor helper and driver in hardware setup."
                );
                MonitorText(
                    processor,
                    ((inventory == null ? null : inventory.CpuModel) ?? sample.CpuName)
                        + "\n"
                        + cpu
                        + "\n"
                        + Power(sample, SensorMetric.CpuPower, sample.CpuPower)
                );
                MonitorText(
                    graphics,
                    sample.GpuName
                        + "\n"
                        + Reading(
                            sample.GpuTemperature,
                            "°C",
                            sample.GpuTemperatureSource,
                            "No temperature for the selected adapter. Check the graphics driver."
                        )
                        + "\n"
                        + Power(sample, SensorMetric.GpuPower, sample.GpuPower)
                        + (String.IsNullOrWhiteSpace(sample.GpuDiagnostic) ? "" : "\n" + sample.GpuDiagnostic)
                );

                string model = inventory == null ? null : inventory.BoardModel;
                string fan = Reading(
                    sample.CpuFan,
                    "RPM",
                    sample.CpuFanSource,
                    "No CPU fan reading. Locked controllers and some splitters may not expose RPM."
                );
                string coolant = Reading(
                    sample.CoolantTemperature,
                    "°C",
                    sample.CoolantSource,
                    "No water-in sensor reported. This requires a supported input and probe."
                );
                string help =
                    AsusBoardTelemetry.Supports(model)
                    && !settings.EnableLegacyAsusSensors
                    && (!sample.CpuFan.HasValue || !sample.CoolantTemperature.HasValue)
                        ? "\nIf upgrading, rerun hardware setup for the direct sensor helper. Optional ASUS fallback is in Preferences › Sensor settings."
                        : "";
                MonitorText(board, (model ?? "Board model unavailable") + "\n" + fan + "\n" + coolant + help);
                MonitorText(
                    power,
                    Reading(
                        sample.PsuPowerOut,
                        "W DC",
                        sample.PsuOutputSource,
                        "No DC output reported. A supported digital PSU and an available monitoring connection are required."
                    )
                );
                RenderInventory(inventory);
                if (catalogue.IsExpanded)
                    MonitorText(
                        readings,
                        String.Join(
                            "\n",
                            sample
                                .Sensors.Where(r => r.HasValidValue)
                                .Select(r =>
                                    (r.Provider ?? "Source unavailable")
                                    + "  ·  "
                                    + (r.Device ?? r.Sensor)
                                    + "  ·  "
                                    + r.Label
                                    + "  "
                                    + r.Value.ToString("0.##")
                                    + " "
                                    + r.Unit
                                )
                                .DefaultIfEmpty("No sensor readings in this sample.")
                        )
                    );
                else
                    MonitorText(readings, "Waiting for a fresh sample…");
            }
        }
    }
}
