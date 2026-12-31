using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        const string EditorialMonitoring = "Editorial";
        const string HaloDesign = "Halo";
        const string FolioDesign = "Folio";
        const string TraceDesign = "Trace";

        static string DashboardDesign(string saved)
        {
            if (saved == EditorialMonitoring || saved == FolioDesign)
                return FolioDesign;
            return saved == TraceDesign ? TraceDesign : HaloDesign;
        }

        string QuickPanelDesign
        {
            get
            {
                return settings.QuickPanelLayout == FolioDesign || settings.QuickPanelLayout == TraceDesign
                    ? settings.QuickPanelLayout : HaloDesign;
            }
        }

        bool IsTraceMonitoring { get { return DashboardDesign(settings.MonitoringLayout) == TraceDesign; } }
        static readonly FontFamily monitoringSerif = new FontFamily("Georgia");
        TextBlock editorialMonitoringHeading;
        Grid monitoringHeadingRow;
        StackPanel dashboardHeadingLeft;
        bool dashboardReadingsPaused;
        Border processorPanel,
            secondaryPanel,
            monitorAppsCard;
        Grid editorialVramRow;
        TextBlock editorialVram;
        bool IsEditorialMonitoring
        {
            get { return DashboardDesign(settings.MonitoringLayout) == FolioDesign; }
        }
        readonly Dictionary<string, Grid> processorHeadings = new Dictionary<string, Grid>();
        readonly List<TextBlock> loadCaptions = new List<TextBlock>();
        readonly List<TextBlock> memoryRowCaptions = new List<TextBlock>();
        readonly Dictionary<Grid, Border> groupRowRules = new Dictionary<Grid, Border>();
        readonly List<Border> leaderRules = new List<Border>();

        Border WrapMonitoringGroup(Grid contents)
        {
            return new Border { Child = contents };
        }

        Border MonitorRule(int columns, VerticalAlignment edge = VerticalAlignment.Bottom)
        {
            var rule = new Border
            {
                Background = ThemeBrush("OutlineBrush"),
                Height = 1,
                VerticalAlignment = edge,
                IsHitTestVisible = false,
                Visibility = IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed,
            };
            Grid.SetColumnSpan(rule, columns);
            return rule;
        }

        Grid ReadingRow(string caption, TextBlock value, out TextBlock label)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label = MonitorLabel(caption, 11);
            label.Foreground = MonitorMuted;
            row.Children.Add(label);
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            return row;
        }

        Grid MemoryReadingRow(string caption, TextBlock value)
        {
            TextBlock label;
            var row = ReadingRow(caption, value, out label);
            memoryRowCaptions.Add(label);
            label.Visibility = Visibility.Collapsed;
            Grid.SetColumn(value, 0);
            Grid.SetColumnSpan(value, 2);
            return row;
        }

        void AddEditorialVram(Panel readings)
        {
            TextBlock label;
            editorialVram = MonitorLabel("", 12);
            editorialVramRow = ReadingRow("VRAM", editorialVram, out label);
            editorialVramRow.Visibility = Visibility.Collapsed;
            readings.Children.Add(editorialVramRow);
        }

        void StyleMonitoringGroup(Border panel, bool editorial, params int[] dividerColumns)
        {
            var group = (Grid)panel.Child;
            panel.Background = editorial ? ThemeBrush("SurfaceBrush") : null;
            panel.BorderBrush = editorial ? ThemeBrush("OutlineBrush") : null;
            panel.BorderThickness = new Thickness(editorial ? 1 : 0);
            panel.CornerRadius = new CornerRadius(editorial ? 10 : 0);
            bool stacked = group.RowDefinitions.Count > 1;
            groupRowRules[group].Visibility =
                editorial && stacked ? Visibility.Visible : Visibility.Collapsed;
            var stackedCard = group == monitorProcessorGrid ? monitorGpuCard : monitorStorageCard;
            if (editorial)
                stackedCard.Margin = stacked ? new Thickness(0, 1, 0, 0) : new Thickness(0);
            else if (group == monitorMiddleGrid)
                stackedCard.Margin = stacked ? new Thickness(0, monitorDense ? 7 : 12, 0, 0) : new Thickness(0);
            foreach (int column in dividerColumns)
            {
                var vertical = group.ColumnDefinitions[column];
                // The storage gutter is zero when Storage moves onto its own row.
                if (vertical.Width.Value == 0 && column == 3)
                    continue;
                vertical.Width = new GridLength(editorial ? 1 : 14);
            }
        }

        void AddMonitoringDividers(Grid group, int verticalCount)
        {
            for (int i = 0; i < verticalCount; i++)
            {
                var rule = new Border { Background = ThemeBrush("OutlineBrush"), IsHitTestVisible = false };
                rule.SetResourceReference(Border.VisibilityProperty, "MonitoringDividerVisibility");
                Grid.SetColumn(rule, i * 2 + 1);
                group.Children.Add(rule);
            }
            var nextRow = MonitorRule(group.ColumnDefinitions.Count, VerticalAlignment.Top);
            groupRowRules.Add(group, nextRow);
            Grid.SetRow(nextRow, 1);
            group.Children.Add(nextRow);
        }

        readonly Dictionary<string, MetricHistoryGraph> editorialLoadGraphs =
            new Dictionary<string, MetricHistoryGraph>();

        void AddMonitoringLayoutSetting(Panel parent)
        {
            AddDesignPicker(parent, "Dashboard design", DashboardDesign(settings.MonitoringLayout), name =>
            {
                CloseDashboardEditor(false);
                settings.MonitoringLayout = name;
                shellLayout = -1;
                UpdateShellLayout(
                    window.ActualWidth > 0 ? window.ActualWidth : window.Width,
                    window.ActualHeight > 0 ? window.ActualHeight : window.Height
                );
                if (monitorLast != null)
                {
                    RenderMonitoringRefinements(monitorLast);
                    UpdateOptionalMonitorRows();
                }
            });
            AddDesignPicker(parent, "Quick Panel design", QuickPanelDesign, name =>
            {
                settings.QuickPanelLayout = name;
                if (quickBuilt)
                    ApplyQuickPanelDesign();
            });
        }

        void AddDesignPicker(Panel parent, string label, string selected, Action<string> change)
        {
            var section = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            section.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Medium });
            var options = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            foreach (string name in new[] { HaloDesign, FolioDesign, TraceDesign })
            {
                var option = new RadioButton
                {
                    Content = name,
                    GroupName = label,
                    IsChecked = selected == name,
                };
                AutomationProperties.SetName(option, name + " " + label.ToLowerInvariant());
                option.Checked += (sender, args) =>
                {
                    change(name);
                    SaveSettings();
                };
                options.Children.Add(option);
            }
            section.Children.Add(options);
            parent.Children.Add(section);
        }

        void AddEditorialMonitoringHeading(Panel parent)
        {
            editorialMonitoringHeading = MonitorLabel("Monitoring", 34);
            editorialMonitoringHeading.FontFamily = monitoringSerif;
            editorialMonitoringHeading.Margin = new Thickness(0, 0, 0, 8);
            editorialMonitoringHeading.Visibility = Visibility.Collapsed;
            var pause = new Button
            {
                Content = "Ⅱ  Pause",
                FontSize = 12,
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
            };
            pause.Click += (sender, args) =>
            {
                dashboardReadingsPaused = !dashboardReadingsPaused;
                pause.Content = dashboardReadingsPaused ? "▷  Resume" : "Ⅱ  Pause";
                UpdateDashboardLiveBadge();
                MonitoringVisibility();
            };
            dashboardHeadingLeft = QuickRow(editorialMonitoringHeading, DashboardLiveBadge());
            var edit = dashboardEditButton = new Button
            {
                Content = "☷  Edit layout", FontSize = 12, Padding = new Thickness(8, 3, 8, 3),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center,
            };
            edit.Click += (sender, args) => OpenDashboardOptions(edit);
            monitoringHeadingRow = QuickHeader(dashboardHeadingLeft, QuickRow(pause, edit));
            monitoringHeadingRow.Margin = new Thickness(0, 0, 0, 7);
            monitoringHeadingRow.Visibility = Visibility.Collapsed;
            parent.Children.Add(monitoringHeadingRow);
        }

        void StyleMonitoringCards(bool editorial)
        {
            var visibility = editorial ? Visibility.Visible : Visibility.Collapsed;
            if (!Equals(window.Resources["MonitoringDividerVisibility"], visibility))
                window.Resources["MonitoringDividerVisibility"] = visibility;
            StyleMonitoringGroup(processorPanel, editorial, 1);
            StyleMonitoringGroup(secondaryPanel, editorial, 1, 3);
            editorialMonitoringHeading.Visibility = Visibility.Visible;
            monitoringHeadingRow.Visibility = Visibility.Visible;
            monitoringHeadingRow.Margin = new Thickness(0, 0, 0, monitorDense ? 4 : 10);
            editorialMonitoringHeading.FontFamily = editorial ? monitoringSerif : window.FontFamily;
            editorialMonitoringHeading.FontSize = editorial ? 32 : monitorDense ? 20 : 23;
            editorialMonitoringHeading.FontWeight = editorial ? FontWeights.Normal : FontWeights.SemiBold;
            editorialMonitoringHeading.Margin = new Thickness(0);
            LayoutDashboardProcessors();
            RefreshDashboardTrends();
            var traceVisibility = IsTraceMonitoring ? Visibility.Visible : Visibility.Collapsed;
            tracePanel.Visibility = traceModes.Visibility = traceVisibility;
            secondaryPanel.Visibility = monitorEnvironment.Visibility = Visibility.Visible;
            dashboardHeadingLeft.Children[1].Visibility = IsTraceMonitoring ? Visibility.Collapsed : Visibility.Visible;
            processorPanel.Visibility = IsTraceMonitoring ? Visibility.Collapsed : Visibility.Visible;
            RefreshTraceDashboard();
            RenderTraceSummaries();
            foreach (var card in monitorCards)
            {
                if (card == monitorSensorSettingsCard)
                    continue;
                card.Background = editorial ? Brushes.Transparent : ThemeBrush("SurfaceBrush");
                card.CornerRadius = new CornerRadius(editorial ? 0 : 14);
            }
            foreach (var pair in processorHeadings)
            {
                var name = monitorText[pair.Key + "Name"];
                Grid.SetRow(name, editorial ? 1 : 0);
                Grid.SetColumn(name, editorial ? 0 : 1);
                Grid.SetColumnSpan(name, editorial ? 3 : 1);
                name.Margin = editorial ? new Thickness(0, 2, 0, 0) : new Thickness(10, 0, 0, 0);
                monitorText[pair.Key + "Power"].HorizontalAlignment = editorial
                    ? HorizontalAlignment.Right
                    : HorizontalAlignment.Stretch;
            }
            for (int i = 0; i < memoryRowCaptions.Count; i++)
            {
                var label = memoryRowCaptions[i];
                var value = i == 0 ? monitorText["MemoryDetail"] : monitorRamSpeed;
                Grid.SetColumn(value, editorial ? 1 : 0);
                Grid.SetColumnSpan(value, editorial ? 1 : 2);
                value.HorizontalAlignment = editorial
                    ? HorizontalAlignment.Right
                    : HorizontalAlignment.Center;
                value.Foreground = editorial ? window.Foreground : MonitorMuted;
                label.Visibility =
                    editorial && value.Visibility == Visibility.Visible
                        ? Visibility.Visible
                        : Visibility.Collapsed;
            }
            foreach (var caption in loadCaptions)
                caption.Visibility = visibility;
            foreach (var rule in leaderRules)
            {
                rule.Visibility = visibility;
                rule.Margin = new Thickness(0, 2, 0, 0);
            }
            foreach (var row in processRows)
                ((Border)row.Root.Children[0]).Visibility = visibility;
            foreach (var title in monitorSectionTitles)
            {
                title.FontFamily = editorial ? monitoringSerif : window.FontFamily;
                title.FontSize = editorial ? 19 : 15;
                title.FontWeight = editorial ? FontWeights.Normal : FontWeights.SemiBold;
            }
            monitorTopAppsHeading.FontFamily = editorial ? monitoringSerif : window.FontFamily;
            monitorTopAppsHeading.FontSize = editorial ? 19 : 16;
            foreach (var key in new[] { "Cpu", "Gpu", "Memory" })
                monitorText[key].FontFamily = editorial ? monitoringSerif : window.FontFamily;
            foreach (var pair in editorialLoadGraphs)
                pair.Value.Visibility = editorial ? Visibility.Visible : Visibility.Collapsed;
            foreach (var key in new[] { "Cpu", "Gpu", "Memory", "StorageUsed" })
                {
                    var meter = monitorMeters[key];
                    meter.ShowTicks = !editorial && !IsTraceMonitoring;
                    meter.Visibility = editorial || (IsTraceMonitoring && (key == "Cpu" || key == "Gpu"))
                        ? Visibility.Collapsed : Visibility.Visible;
                    meter.InvalidateVisual();
                }
            monitorText["StorageUsed"].FontFamily = editorial ? monitoringSerif : window.FontFamily;
            foreach (var key in new[] { "Cpu", "Gpu", "Memory" })
            {
                monitorGaugeHosts[key].HorizontalAlignment = editorial
                    ? HorizontalAlignment.Left
                    : HorizontalAlignment.Stretch;
                monitorText[key].HorizontalAlignment = editorial
                    ? HorizontalAlignment.Left
                    : HorizontalAlignment.Center;
            }
        }

        static readonly string[][] ProcessorMetricChoices =
        {
            new[]
            {
                "Cpu",
                "CPU",
                "CpuLoad",
                "Load",
                "CpuTemperature",
                "Temperature",
                "CpuClock",
                "Fastest core",
                "CpuEClock",
                "Fastest E-core",
                "CpuAverageClock",
                "Average core clock",
                "CpuFan",
                "Fan",
                "CpuPower",
                "Wattage",
                "CpuLeader",
                "Top app",
            },
            new[]
            {
                "Gpu",
                "GPU",
                "GpuLoad",
                "Load",
                "GpuTemperature",
                "Temperature",
                "GpuHotspot",
                "Hotspot",
                "GpuClock",
                "Core clock",
                "GpuMemoryClock",
                "Memory clock",
                "GpuFan",
                "Fan",
                "GpuPower",
                "Wattage",
                "GpuVram",
                "VRAM",
                "GpuLeader",
                "Top app",
            },
        };

        bool ShowProcessorMetric(string key)
        {
            return settings.HiddenProcessorMetrics == null || !settings.HiddenProcessorMetrics.Contains(key);
        }

        void AddProcessorMetricSettings(Panel parent)
        {
            var section = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            section.Children.Add(
                new TextBlock
                {
                    Text = "CPU and GPU card readings",
                    FontSize = 14,
                    Foreground = window.Foreground,
                }
            );
            foreach (var group in ProcessorMetricChoices)
            {
                section.Children.Add(
                    new TextBlock
                    {
                        Text = group[1],
                        Foreground = MonitorMuted,
                        Margin = new Thickness(0, 10, 0, 2),
                    }
                );
                var choices = new WrapPanel();
                section.Children.Add(choices);
                for (int i = 2; i < group.Length; i += 2)
                {
                    string key = group[i];
                    var choice = new CheckBox
                    {
                        Content = group[i + 1],
                        IsChecked = ShowProcessorMetric(key),
                        Margin = new Thickness(0, 5, 20, 5),
                    };
                    AutomationProperties.SetName(choice, group[1] + " " + group[i + 1]);
                    choice.Click += (sender, args) =>
                    {
                        if (settings.HiddenProcessorMetrics == null)
                            settings.HiddenProcessorMetrics = new List<string>();
                        settings.HiddenProcessorMetrics.Remove(key);
                        if (choice.IsChecked != true)
                            settings.HiddenProcessorMetrics.Add(key);
                        if (monitorLast != null)
                            RenderMonitoring(monitorLast);
                        else
                            UpdateOptionalMonitorRows();
                        SaveSettings();
                    };
                    choices.Children.Add(choice);
                }
            }
            parent.Children.Add(section);
        }

        void OptionalReading(string key, bool show)
        {
            bool visible = show && ShowProcessorMetric(key);
            monitorOptionalRows[key + "Line"].Visibility = visible
                ? Visibility.Visible
                : Visibility.Collapsed;
            monitorOptionalRows[key + "Bar"].Visibility =
                visible && !IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
        }

        readonly Dictionary<string, int> processorReadingSeenAt = new Dictionary<string, int>();

        void ShowAvailableReading(string key, double? value, bool pinned = false)
        {
            int now = Environment.TickCount;
            if (value.HasValue)
                processorReadingSeenAt[key] = now;
            int lastSeen;
            OptionalReading(key, pinned || value.HasValue
                || (processorReadingSeenAt.TryGetValue(key, out lastSeen) && WithinSensorGrace(now, lastSeen)));
        }

        void UpdateOptionalMonitorRows()
        {
            var sample = monitorLast;
            ShowAvailableReading("CpuTemperature", sample == null ? null : sample.CpuTemperature);
            ShowAvailableReading("CpuClock", sample == null ? null : sample.CpuClock ?? sample.WindowsCpuClock);
            ShowAvailableReading("CpuEClock", sample == null ? null : sample.CpuEClock);
            int lastEfficiencyReading;
            bool efficiencyMeasured = sample != null && sample.CpuEClock.HasValue
                || (processorReadingSeenAt.TryGetValue("CpuEClock", out lastEfficiencyReading)
                    && WithinSensorGrace(Environment.TickCount, lastEfficiencyReading));
            if (efficiencyMeasured)
            {
                processorReadingSeenAt.Remove("CpuAverageClock");
                OptionalReading("CpuAverageClock", false);
            }
            else
                ShowAvailableReading("CpuAverageClock", sample != null && sample.CpuCoreClocks.Count > 1
                    ? sample.CpuAverageClock : null);
            ShowAvailableReading("CpuFan", sample == null ? null : sample.CpuFan, !String.IsNullOrEmpty(settings.CpuFanSensor));
            ShowAvailableReading("GpuTemperature", sample == null ? null : sample.GpuTemperature);
            ShowAvailableReading("GpuClock", sample == null ? null : sample.GpuClock);
            ShowAvailableReading("GpuMemoryClock", sample == null ? null : sample.GpuMemoryClock);
            ShowAvailableReading("GpuFan", sample == null ? null : sample.GpuFan, !String.IsNullOrEmpty(settings.GpuFanSensor));
            ShowAvailableReading("GpuHotspot", sample == null ? null : sample.GpuHotspot);
            foreach (string device in new[] { "Cpu", "Gpu" })
            {
                bool load = ShowProcessorMetric(device + "Load");
                monitorGaugeHosts[device].Visibility = load ? Visibility.Visible : Visibility.Collapsed;
                if (editorialLoadGraphs.ContainsKey(device))
                    editorialLoadGraphs[device].Visibility =
                        load && IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
                bool vram = device == "Gpu" && monitorVramRow.Visibility == Visibility.Visible;
                var row = monitorProcessorRows[device];
                row.Children[0].Visibility = load || vram ? Visibility.Visible : Visibility.Collapsed;
                if (!load && !vram)
                    row.ColumnDefinitions[0].Width = new GridLength(0);
                else if (row.ColumnDefinitions[0].Width.Value == 0)
                    row.ColumnDefinitions[0].Width = new GridLength(
                        (window.ActualWidth > 0 ? window.ActualWidth : window.Width) < 1080 ? 104 : 116
                    );
                bool leader = ShowProcessorMetric(device + "Leader");
                monitorLeaderRows[device].Visibility = leader ? Visibility.Visible : Visibility.Collapsed;
                var leaderContainer = monitorLeaderRows[device].Parent as Grid;
                if (leaderContainer != null && leaderContainer.Children.Count > 2)
                    leaderContainer.Children[2].Visibility =
                        leader && IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void ApplyEditorialDensity()
        {
            foreach (var card in monitorCards)
                if (card != monitorSensorSettingsCard)
                    card.Padding = new Thickness(13, monitorDense ? 7 : 12, 13, monitorDense ? 7 : 12);

            foreach (string key in new[] { "Cpu", "Gpu", "Memory", "StorageUsed" })
            {
                bool memory = key == "Memory" || key == "StorageUsed";
                var gauge = monitorGaugeHosts[key];
                gauge.Height = memory ? 36 : 66;
                monitorGaugeLabels[key].Width = gauge.Width;
                monitorGaugeLabels[key].Height = 37;
                monitorGaugeLabels[key].VerticalAlignment = VerticalAlignment.Top;
                monitorText[key].FontSize = 28;
            }

            // The numerical readings share two aligned columns. Load history replaces
            // the gauge arcs and small per-sensor bars in this layout.
            foreach (var row in monitorProcessorRows.Values)
            {
                row.ColumnDefinitions[0].Width = new GridLength(116);
                var readings = (StackPanel)row.Children[1];
                readings.Margin = new Thickness(8, 0, 0, 0);
                foreach (FrameworkElement item in readings.Children)
                {
                    if (item is MonitorMeter)
                        continue;
                    item.Margin = new Thickness(0, 2, 0, 2);
                }
            }
            secondaryPanel.Margin = new Thickness(0, 7, 0, 9);
            monitorAppsCard.Padding = new Thickness(0);
            foreach (var card in new[] { monitorPowerCard, monitorWaterCard })
                card.Padding = new Thickness(0, 2, 0, 0);
            monitorText["Download"].FontSize = monitorText["Upload"].FontSize = 12;
            monitorNetworkRates.Margin = new Thickness(0, 4, 0, 0);
            foreach (FrameworkElement rate in monitorNetworkRates.Children)
                rate.Margin = new Thickness(0, 0, 0, 4);
            foreach (var leader in monitorLeaderRows.Values)
                leader.Margin = new Thickness(0, 6, 0, 0);
        }

        void AddEditorialLoadGraph(string key, Grid gauge)
        {
            var graph = new MetricHistoryGraph
            {
                Height = 18,
                Margin = new Thickness(0, 0, 5, 1),
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                ShowGrid = false,
            };
            AutomationProperties.SetName(graph, key == "Cpu" ? "Recent CPU load" : "Recent GPU load");
            editorialLoadGraphs.Add(key, graph);
            var caption = MonitorLabel("Load", 11);
            caption.VerticalAlignment = VerticalAlignment.Top;
            caption.Foreground = MonitorMuted;
            caption.Margin = new Thickness(0, 32, 0, 0);
            caption.Visibility = Visibility.Collapsed;
            loadCaptions.Add(caption);
            gauge.Children.Add(caption);
            gauge.Children.Add(graph);
        }

        void RefreshEditorialLoadGraphs()
        {
            if (!IsEditorialMonitoring)
                return;
            foreach (var pair in editorialLoadGraphs)
            {
                MetricHistory history;
                if (detailHistories.TryGetValue(pair.Key, out history))
                {
                    pair.Value.History = history;
                    pair.Value.Refresh();
                }
            }
        }
    }
}
