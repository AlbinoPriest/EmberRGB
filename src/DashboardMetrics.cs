using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        sealed class SlotMetric
        {
            internal string Id,
                Label,
                Unit,
                Page,
                Group;
            internal Func<MonitorSnapshot, double?> Read;

            internal static SlotMetric Create(
                string id,
                string label,
                string unit,
                string page,
                string group,
                Func<MonitorSnapshot, double?> read
            )
            {
                return new SlotMetric
                {
                    Id = id,
                    Label = label,
                    Unit = unit,
                    Page = page,
                    Group = group,
                    Read = read,
                };
            }

            internal string Display(double? value)
            {
                if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value))
                    return "Unavailable";
                if (Unit == "B")
                    return MonitorBytes(value.Value);
                if (Unit == "B/s")
                    return MonitorBytes(value.Value) + "/s";
                if (Unit == "%")
                    return Percent(value.Value, false);
                if (Id == "SystemUptime")
                {
                    var uptime = TimeSpan.FromSeconds(value.Value);
                    if (uptime.TotalDays >= 1)
                        return uptime.Days + " d " + uptime.Hours + " h";
                    if (uptime.TotalHours >= 1)
                        return uptime.Hours + " h " + uptime.Minutes + " min";
                    return uptime.Minutes + " min";
                }
                if (Id == "SystemProcessCount")
                    return value.Value.ToString("0");
                return value.Value.ToString(Unit == "°C" || Unit == "W" ? "0.#" : "0") + " " + Unit;
            }
        }

        static readonly SlotMetric[] SlotMetrics =
        {
            SlotMetric.Create("Cpu", "CPU load", "%", "Cpu", "CPU", s => s.Cpu),
            SlotMetric.Create("CpuTemperature", "CPU temperature", "°C", "Cpu", "CPU", s => s.CpuTemperature),
            SlotMetric.Create("CpuClock", "Fastest core clock", "MHz", "Cpu", "CPU", s => s.CpuClock),
            SlotMetric.Create(
                "WindowsCpuClock",
                "Windows CPU clock",
                "MHz",
                "Cpu",
                "CPU",
                s => s.WindowsCpuClock
            ),
            SlotMetric.Create("CpuEClock", "Fastest E-core clock", "MHz", "Cpu", "CPU", s => s.CpuEClock),
            SlotMetric.Create(
                "CpuAverageClock",
                "Average core clock",
                "MHz",
                "Cpu",
                "CPU",
                s => s.CpuAverageClock
            ),
            SlotMetric.Create(
                "CpuEffectiveClock",
                "Effective core clock",
                "MHz",
                "Cpu",
                "CPU",
                s => s.CpuEffectiveClock
            ),
            SlotMetric.Create("CpuUtility", "CPU utility", "%", "Cpu", "CPU", s => s.CpuUtility),
            SlotMetric.Create("CpuPower", "CPU package power", "W", "Cpu", "CPU", s => s.CpuPower),
            SlotMetric.Create("CpuFan", "CPU fan", "RPM", "Cpu", "CPU", s => s.CpuFan),
            SlotMetric.Create("Gpu", "GPU load", "%", "Gpu", "GPU", s => s.Gpu),
            SlotMetric.Create("GpuTemperature", "GPU temperature", "°C", "Gpu", "GPU", s => s.GpuTemperature),
            SlotMetric.Create("GpuHotspot", "GPU hotspot", "°C", "Gpu", "GPU", s => s.GpuHotspot),
            SlotMetric.Create("GpuClock", "GPU core clock", "MHz", "Gpu", "GPU", s => s.GpuClock),
            SlotMetric.Create(
                "GpuMemoryClock",
                "GPU memory clock",
                "MHz",
                "Gpu",
                "GPU",
                s => s.GpuMemoryClock
            ),
            SlotMetric.Create("GpuPower", "GPU power", "W", "Gpu", "GPU", s => s.GpuPower),
            SlotMetric.Create("GpuFan", "GPU cooling fan", "RPM", "Gpu", "GPU", s => s.GpuFan),
            SlotMetric.Create(
                "GpuMemoryAllocated",
                "Dedicated VRAM used",
                "B",
                "Gpu",
                "GPU",
                s => s.GpuMemoryAllocated
            ),
            SlotMetric.Create(
                "GpuMemoryTotal",
                "Dedicated VRAM total",
                "B",
                "Gpu",
                "GPU",
                s => s.GpuMemoryTotal
            ),
            SlotMetric.Create("Memory", "Memory load", "%", "Memory", "Memory", s => DetailMemory(s)),
            SlotMetric.Create(
                "MemoryUsed",
                "Memory used",
                "B",
                "Memory",
                "Memory",
                s => s.MemoryTotal > 0 ? (double?)(s.MemoryTotal - s.MemoryAvailable) : null
            ),
            SlotMetric.Create(
                "MemoryAvailable",
                "Memory available",
                "B",
                "Memory",
                "Memory",
                s => s.MemoryTotal > 0 ? (double?)s.MemoryAvailable : null
            ),
            SlotMetric.Create(
                "MemoryTotal",
                "Usable memory",
                "B",
                "Memory",
                "Memory",
                s => s.MemoryTotal > 0 ? (double?)s.MemoryTotal : null
            ),
            SlotMetric.Create(
                "MemoryDataRate",
                "RAM transfer rate",
                "MT/s",
                "Memory",
                "Memory",
                s => s.MemoryDataRate
            ),
            SlotMetric.Create("Download", "Network download", "B/s", "Network", "Network", s => s.Download),
            SlotMetric.Create("Upload", "Network upload", "B/s", "Network", "Network", s => s.Upload),
            SlotMetric.Create(
                "PsuOutput",
                "PSU output",
                "W",
                "Power",
                "Power and cooling",
                s => s.PsuPowerOut
            ),
            SlotMetric.Create("PsuInput", "PSU input", "W", "Power", "Power and cooling", s => s.PsuPowerIn),
            SlotMetric.Create("SystemBattery", "System battery", "%", "Specs", "System", s => s.SystemBattery),
            SlotMetric.Create("SystemUptime", "System uptime", "s", "Specs", "System", s => s.SystemUptime),
            SlotMetric.Create("MemoryCommitted", "Memory committed", "B", "Memory", "Memory", s => s.MemoryCommitted),
            SlotMetric.Create("SystemProcessCount", "Running processes", "", "Specs", "System", s => s.SystemProcessCount),
            SlotMetric.Create(
                "Coolant",
                "Coolant · water in",
                "°C",
                "Coolant",
                "Power and cooling",
                s => s.CoolantTemperature
            ),
        };
        static readonly Dictionary<string, SlotMetric> SlotById = SlotMetrics.ToDictionary(
            m => m.Id,
            StringComparer.Ordinal
        );
        readonly Button[] slotPickers = new Button[2];
        readonly MetricHistoryGraph[] slotTrends = new MetricHistoryGraph[2];
        readonly TextBlock[] slotLabels = new TextBlock[2],
            slotValues = new TextBlock[2];
        readonly SlotMetric[] displayedMetrics = new SlotMetric[2],
            savedMetrics = new SlotMetric[2];
        readonly int[] automaticSeenAt = new int[2];
        readonly SlotMetric[] automaticShown = new SlotMetric[2];

        internal static bool WithinSensorGrace(int now, int lastSeen)
        {
            return unchecked((uint)(now - lastSeen)) < 8000;
        }

        static SlotMetric DriveMetric(string id, string volume, bool free)
        {
            return SlotMetric.Create(
                id,
                volume + (free ? " free" : " used"),
                "B",
                "Storage",
                "Storage",
                s =>
                {
                    var drive = s.Disks.FirstOrDefault(d =>
                        String.Equals(d.Name, volume, StringComparison.OrdinalIgnoreCase)
                    );
                    return drive == null ? (double?)null
                        : free ? drive.Free
                        : drive.Total - drive.Free;
                }
            );
        }

        static SlotMetric SavedMetric(MetricSlotSetting setting)
        {
            if (setting == null || String.IsNullOrWhiteSpace(setting.Id))
                return null;
            SlotMetric known;
            if (SlotById.TryGetValue(setting.Id, out known))
                return known;
            string id = setting.Id;
            if (id.StartsWith("Free:", StringComparison.Ordinal))
                return DriveMetric(id, id.Substring(5), true);
            if (id.StartsWith("Used:", StringComparison.Ordinal))
                return DriveMetric(id, id.Substring(5), false);
            if (
                !id.StartsWith("Sensor:", StringComparison.Ordinal)
                || String.IsNullOrWhiteSpace(setting.Label)
            )
                return null;
            string key = id.Substring(7);
            return SlotMetric.Create(
                id,
                setting.Label,
                setting.Unit,
                key.StartsWith(CorsairPsuSource.Provider + ":", StringComparison.Ordinal) ? "Power" : "Specs",
                key.StartsWith("LibreHardwareMonitor:", StringComparison.Ordinal)
                    ? "LibreHardwareMonitor"
                    : "Sensor readings",
                s =>
                {
                    SensorReading matched = null;
                    foreach (var row in s.Sensors)
                        if (
                            row.Unit == setting.Unit
                            && row.HasValidValue
                            && LibreBoardTelemetry.MatchesSavedKey(row, key)
                        )
                        {
                            if (matched != null)
                                return null;
                            matched = row;
                        }
                    return matched == null ? (double?)null : matched.Value;
                }
            );
        }

        // Persist only descriptors in memory. SavedMetric always resolves a live sample.
        readonly Dictionary<string, SlotMetric> psuChoices = new Dictionary<string, SlotMetric>();
        string psuChoiceDevice;

        void RememberPsuChoices(MonitorSnapshot sample)
        {
            foreach (var row in sample.Sensors)
            {
                if (row.Provider != CorsairPsuSource.Provider || !row.HasValidValue)
                    continue;
                if (psuChoiceDevice != row.Device)
                {
                    psuChoiceDevice = row.Device;
                    psuChoices.Clear();
                }
                if (row.Metric == SensorMetric.Unknown && !psuChoices.ContainsKey(row.Key))
                    psuChoices[row.Key] = SavedMetric(new MetricSlotSetting
                    {
                        Id = "Sensor:" + row.Key, Label = row.Label + " · " + row.Sensor, Unit = row.Unit
                    });
            }
        }

        IEnumerable<SlotMetric> MetricChoices(MonitorSnapshot sample)
        {
            foreach (var metric in SlotMetrics)
                yield return metric;
            if (sample == null)
                yield break;
            if (psuChoices.Count > 0 && sample.Sensors.Any(r => r.Device == psuChoiceDevice && r.HasValidValue))
                foreach (var choice in psuChoices.Values)
                    yield return choice;
            foreach (var disk in sample.Disks)
            {
                yield return DriveMetric("Free:" + disk.Name, disk.Name, true);
                yield return DriveMetric("Used:" + disk.Name, disk.Name, false);
            }
            foreach (
                var sensor in sample
                    .Sensors.Where(r => !String.IsNullOrEmpty(r.Key) && r.HasValidValue && !psuChoices.ContainsKey(r.Key))
                    .GroupBy(r => r.Key, StringComparer.Ordinal)
                    .Where(group => group.Count() == 1)
                    .Select(group => group.First())
            )
            {
                yield return SavedMetric(
                    new MetricSlotSetting
                    {
                        Id = "Sensor:" + sensor.Key,
                        Label = settings.FanName(sensor.Key, sensor.Label) + " · " + sensor.Sensor,
                        Unit = sensor.Unit,
                    }
                );
            }
        }

        // Automatic candidates are intentionally separate from the complete manual picker.
        // Common dashboard readings such as CPU package power and chassis RPM remain manual choices.
        static readonly string[][] AutomaticCandidates =
        {
            new[] { "PsuOutput", "PsuInput", "SystemBattery", "SystemUptime", "MemoryCommitted", "SystemProcessCount" },
            new[] { "Coolant", "SystemUptime", "MemoryCommitted", "SystemProcessCount", "SystemBattery" }
        };

        SlotMetric AutomaticSlot(int slot, MonitorSnapshot sample, SlotMetric reserved)
        {
            int now = Environment.TickCount;
            SlotMetric next = null;
            foreach (string id in AutomaticCandidates[slot])
                if ((reserved == null || reserved.Id != id) && SlotById[id].Read(sample).HasValue)
                {
                    next = SlotById[id];
                    break;
                }

            var previous = automaticShown[slot];
            if (previous != null && previous != next && (reserved == null || reserved.Id != previous.Id)
                && !previous.Read(sample).HasValue && WithinSensorGrace(now, automaticSeenAt[slot]))
                return previous;
            if (next != null)
                automaticSeenAt[slot] = now;
            automaticShown[slot] = next;
            return next;
        }

        void RenderDashboardSlots(MonitorSnapshot sample)
        {
            var first = savedMetrics[0] ?? AutomaticSlot(0, sample, savedMetrics[1]);
            var second = savedMetrics[1] ?? AutomaticSlot(1, sample, first);
            RenderMetricSlot(0, sample, first);
            RenderMetricSlot(1, sample, second);
        }

        void SelectSlot(int slot, SlotMetric metric, bool save)
        {
            var setting =
                metric == null
                    ? null
                    : new MetricSlotSetting
                    {
                        Id = metric.Id,
                        Label = metric.Label,
                        Unit = metric.Unit,
                    };
            if (slot == 0)
                settings.FirstMetric = setting;
            else
                settings.SecondMetric = setting;
            savedMetrics[slot] = metric;
            automaticShown[slot] = null;
            if (monitorLast != null)
                RenderDashboardSlots(monitorLast);
            if (save)
                SaveSettings();
        }

        void ShowSlotPicker(int slot)
        {
            var button = slotPickers[slot];
            var popup = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
            };
            var panel = new StackPanel();
            var search = new TextBox
            {
                Margin = new Thickness(8),
                ToolTip = "Filter metrics",
                Style = (Style)window.FindResource(typeof(TextBox)),
            };
            AutomationProperties.SetName(search, "Filter metrics");
            panel.Children.Add(search);
            var list = new StackPanel();
            var scroll = new ScrollViewer
            {
                Content = list,
                MaxHeight = Math.Max(160, Math.Min(400, SystemParameters.WorkArea.Height - 120)),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            panel.Children.Add(scroll);
            var choices = MetricChoices(monitorLast).ToList();
            Action populate = () =>
            {
                list.Children.Clear();
                string filter = search.Text.Trim();
                if (
                    filter.Length == 0
                    || "Automatic".IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                )
                {
                    var auto = new Button
                    {
                        Content = (savedMetrics[slot] == null ? "✓  " : "    ") + "Automatic",
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Background = Brushes.Transparent,
                        Foreground = window.Foreground,
                        Style = (Style)window.FindResource(typeof(Button)),
                        BorderThickness = new Thickness(0),
                        Margin = new Thickness(4, 0, 4, 0),
                    };
                    auto.Click += (sender, args) =>
                    {
                        SelectSlot(slot, null, true);
                        popup.IsOpen = false;
                    };
                    list.Children.Add(auto);
                }
                foreach (
                    var group in choices
                        .Where(m =>
                            filter.Length == 0
                            || (m.Label + " " + m.Group).IndexOf(filter, StringComparison.OrdinalIgnoreCase)
                                >= 0
                        )
                        .GroupBy(m => m.Group)
                )
                {
                    var heading = MonitorLabel(group.Key, 11);
                    heading.Foreground = MonitorMuted;
                    heading.Margin = new Thickness(12, 10, 12, 4);
                    list.Children.Add(heading);
                    foreach (var metric in group)
                    {
                        var choice = metric;
                        var item = new Button
                        {
                            Content =
                                (
                                    savedMetrics[slot] != null && savedMetrics[slot].Id == choice.Id
                                        ? "✓  "
                                        : "    "
                                ) + choice.Label,
                            HorizontalContentAlignment = HorizontalAlignment.Left,
                            Background = Brushes.Transparent,
                            Foreground = window.Foreground,
                            Style = (Style)window.FindResource(typeof(Button)),
                            BorderThickness = new Thickness(0),
                            Margin = new Thickness(4, 0, 4, 0),
                            ToolTip = choice.Label,
                        };
                        item.Click += (sender, args) =>
                        {
                            SelectSlot(slot, choice, true);
                            popup.IsOpen = false;
                        };
                        list.Children.Add(item);
                    }
                }
            };
            search.TextChanged += (sender, args) => populate();
            populate();
            popup.Child = new Border
            {
                Child = panel,
                Width = Math.Max(240, Math.Min(480, SystemParameters.WorkArea.Width - 40)),
                Background = ThemeBrush("SurfaceBrush"),
                BorderBrush = ThemeBrush("OutlineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4),
            };
            ((FrameworkElement)popup.Child).Resources.MergedDictionaries.Add(window.Resources);
            search.PreviewKeyDown += (sender, args) =>
            {
                if (args.Key == System.Windows.Input.Key.Escape)
                {
                    popup.IsOpen = false;
                    button.Focus();
                    args.Handled = true;
                }
            };
            popup.IsOpen = true;
            search.Focus();
        }

        Border MetricSlotCard(int slot, string key)
        {
            savedMetrics[slot] = SavedMetric(slot == 0 ? settings.FirstMetric : settings.SecondMetric);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 183 });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var picker = new Button
            {
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                ToolTip = "Choose a dashboard metric",
            };
            var contents = new DockPanel();
            var arrow = MonitorLabel("⌄", 11);
            arrow.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(arrow, Dock.Right);
            contents.Children.Add(arrow);
            var label = MonitorLabel(slot == 0 ? "PSU output" : "Coolant · water in", 11);
            label.Foreground = MonitorMuted;
            contents.Children.Add(label);
            picker.Content = contents;
            picker.Click += (s, e) => ShowSlotPicker(slot);
            row.Children.Add(picker);
            var trend = new MetricHistoryGraph
            {
                Height = 20,
                MaxWidth = 178,
                Margin = new Thickness(10, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsHitTestVisible = false,
                ShowGrid = false,
                ShowArea = true,
                FitRange = true,
                SmoothLine = true,
                SampleLimit = 36,
                History = new MetricHistory(),
            };
            if (slot == 1)
                trend.LineBrush = TraceGpuBrush;
            slotTrends[slot] = trend;
            Grid.SetColumn(trend, 1);
            row.Children.Add(trend);
            var value = MonitorValue(key, 16);
            value.Margin = new Thickness(8, 0, 0, 0);
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 2);
            row.Children.Add(value);
            slotPickers[slot] = picker;
            slotLabels[slot] = label;
            slotValues[slot] = value;
            AutomationProperties.SetName(picker, "Choose dashboard metric " + (slot + 1));
            var card = MonitorCard(row);
            card.Margin = new Thickness(6, 0, 6, 0);
            card.Padding = new Thickness(12, 7, 12, 7);
            // The menu button handles its own clicks. The rest of the slot opens the related detail view.
            WireMonitorDetails(
                card,
                slot == 0 ? "Power" : "Coolant",
                false,
                () =>
                    displayedMetrics[slot] == null
                        ? (slot == 0 ? "Power" : "Coolant")
                        : displayedMetrics[slot].Page
            );
            return card;
        }

        void RenderMetricSlot(int slot, MonitorSnapshot sample, SlotMetric metric)
        {
            var graph = slotTrends[slot];
            if (!String.Equals(displayedMetrics[slot] == null ? null : displayedMetrics[slot].Id,
                metric == null ? null : metric.Id, StringComparison.Ordinal))
                graph.History.Clear();
            displayedMetrics[slot] = metric;
            double? reading = metric == null ? null : metric.Read(sample);
            graph.History.Add(DateTime.UtcNow, reading);
            graph.Visibility = ShowDashboardTrends && reading.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (graph.Visibility == Visibility.Visible)
            {
                graph.MinimumSpan = metric.Unit == "W" ? 45 : metric.Unit == "°C" ? 5 : metric.Unit == "%" ? 14 : 0;
                graph.Refresh();
            }
            string title =
                metric == null ? "Automatic"
                : metric.Id == "PsuInput" && sample.PsuPowerInEstimated ? "PSU input · est." : metric.Label;
            if (metric != null && metric.Id.StartsWith("Sensor:", StringComparison.Ordinal) && metric.Unit == "RPM")
                title = settings.FanName(metric.Id.Substring(7), title);
            if (metric != null && metric.Id == "MemoryDataRate" && sample.MemoryDataRateSource == "Firmware configuration")
                title = "Configured RAM rate";
            MonitorText(slotLabels[slot], title);
            slotLabels[slot].ToolTip = title;
            MonitorText(slotValues[slot], metric == null ? "—" : metric.Display(reading));
            var card = slot == 0 ? monitorPowerCard : monitorWaterCard;
            string detail = title + " · " + slotValues[slot].Text;
            if (metric != null && metric.Id == "PsuOutput" && !String.IsNullOrEmpty(sample.PsuOutputSource))
                detail += " · " + sample.PsuOutputSource;
            if (!Equals(card.ToolTip, detail))
                card.ToolTip = detail;
            string accessibility = metric == null ? "Automatic metric details" : title + " details";
            if (AutomationProperties.GetName(card) != accessibility)
                AutomationProperties.SetName(card, accessibility);
        }
    }
}
