using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        Border tracePanel;
        MonitorMeter traceMemoryMeter;
        MetricHistoryGraph traceCpu, traceGpu;
        TextBlock traceCpuValue, traceGpuValue, traceInspection, traceUpperAxis;
        StackPanel traceModes, traceScope;
        Grid traceSummaries;
        Grid tracePlot;
        Border traceCpuSummary, traceGpuSummary;
        readonly Dictionary<string, TextBlock> traceSummaryValues = new Dictionary<string, TextBlock>();
        int traceMetric;
        double traceCursor = 1;
        static readonly string[] TraceMetricNames = { "Load", "Temp", "Power" };
        static readonly string[] TraceMetricSuffixes = { "", "Temperature", "Power" };
        static readonly Brush TraceGpuBrush = CreateTraceGpuBrush();

        static Brush CreateTraceGpuBrush()
        {
            var brush = new SolidColorBrush(Color.FromRgb(131, 197, 222));
            brush.Freeze();
            return brush;
        }

        void AddTraceDashboard(Panel parent)
        {
            traceModes = QuickRow();
            traceModes.Margin = new Thickness(12, 0, 0, 0);
            traceModes.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < TraceMetricNames.Length; i++)
            {
                int metric = i;
                var tab = new RadioButton
                {
                    Content = TraceMetricNames[i],
                    GroupName = "TraceMetric", IsChecked = i == 0,
                    Margin = new Thickness(0, 0, 2, 0), Padding = new Thickness(7, 3, 7, 3),
                    FontSize = 11,
                };
                AutomationProperties.SetName(tab, "Trace " + TraceMetricNames[i]);
                tab.Checked += (sender, e) => SetTraceMetric(metric);
                traceModes.Children.Add(tab);
            }
            dashboardHeadingLeft.Children.Add(traceModes);

            Button cpuLegend, gpuLegend;
            traceCpuValue = TraceLegend("Cpu", ThemeBrush("AccentBrush"), out cpuLegend);
            traceGpuValue = TraceLegend("Gpu", TraceGpuBrush, out gpuLegend);
            traceInspection = MonitorLabel("Live", 11);
            traceInspection.Foreground = MonitorMuted;
            traceInspection.VerticalAlignment = VerticalAlignment.Center;
            var header = QuickHeader(QuickRow(cpuLegend, gpuLegend), traceInspection);

            var plot = tracePlot = new Grid { Height = 74, Margin = new Thickness(1, 7, 0, 1) };
            plot.ColumnDefinitions.Add(new ColumnDefinition());
            plot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var chart = new Grid { ClipToBounds = true };
            traceCpu = new MetricHistoryGraph
            {
                Focusable = true, SmoothLine = true, ShowArea = true,
                ShowVerticalGrid = true, ShowHoverTooltip = false,
            };
            AutomationProperties.SetName(traceCpu, "CPU and GPU history. Use the arrow keys to inspect readings.");
            traceGpu = new MetricHistoryGraph
            {
                IsHitTestVisible = false, DrawHitArea = false, ShowGrid = false,
                SmoothLine = true, ShowArea = true, LineBrush = TraceGpuBrush,
            };
            chart.Children.Add(traceCpu);
            chart.Children.Add(traceGpu);
            plot.Children.Add(chart);
            var axis = new Grid { Width = 43, Margin = new Thickness(7, 0, 0, 0) };
            traceUpperAxis = MonitorLabel("", 10);
            traceUpperAxis.Foreground = MonitorMuted;
            traceUpperAxis.VerticalAlignment = VerticalAlignment.Top;
            var zero = MonitorLabel("0", 10);
            zero.Foreground = MonitorMuted;
            zero.VerticalAlignment = VerticalAlignment.Bottom;
            axis.Children.Add(traceUpperAxis);
            axis.Children.Add(zero);
            Grid.SetColumn(axis, 1);
            plot.Children.Add(axis);

            traceCpu.MouseMove += (s, e) => RefreshTraceLegend();
            traceCpu.MouseLeave += (s, e) => RefreshTraceLegend();
            traceCpu.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.Left && e.Key != Key.Right && e.Key != Key.Home && e.Key != Key.End)
                    return;
                traceCursor = e.Key == Key.Home ? 0 : e.Key == Key.End ? 1
                    : Math.Max(0, Math.Min(1, traceCursor + (e.Key == Key.Left ? -.05 : .05)));
                traceCpu.InspectAtFraction(traceCursor, false);
                RefreshTraceLegend();
                e.Handled = true;
            };
            traceCpu.LostKeyboardFocus += (s, e) => ResetTraceInspection();

            var content = new StackPanel();
            var scope = traceScope = new StackPanel { Margin = new Thickness(12, 9, 9, 8) };
            scope.Children.Add(header);
            scope.Children.Add(plot);
            content.Children.Add(scope);

            traceSummaries = new Grid();
            traceSummaries.ColumnDefinitions.Add(new ColumnDefinition());
            traceSummaries.ColumnDefinitions.Add(new ColumnDefinition());
            traceCpuSummary = TraceSummary("Cpu", ThemeBrush("AccentBrush"),
                new[] { "Temperature", "Clock", "EClock", "AverageClock", "Fan" },
                new[] { "Temp", "Core", "E-core", "Average", "Fan" });
            traceGpuSummary = TraceSummary("Gpu", TraceGpuBrush,
                new[] { "Temperature", "Hotspot", "Clock", "MemoryClock", "Fan" },
                new[] { "Temp", "Hotspot", "Core", "Memory", "Fan" });
            traceSummaries.Children.Add(traceCpuSummary);
            traceSummaries.Children.Add(traceGpuSummary);
            content.Children.Add(new Border
            {
                BorderBrush = ThemeBrush("OutlineBrush"), BorderThickness = new Thickness(0, 1, 0, 0),
                Child = traceSummaries,
            });
            tracePanel = new Border
            {
                Child = content, Background = ThemeBrush("SurfaceBrush"), CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 0, 0, 2), Visibility = Visibility.Collapsed,
            };
            parent.Children.Add(tracePanel);
        }

        TextBlock TraceLegend(string key, Brush color, out Button button)
        {
            var reading = MonitorLabel("—", 16);
            reading.FontWeight = FontWeights.SemiBold;
            reading.Margin = new Thickness(5, 0, 0, 0);
            var label = MonitorLabel(key.ToUpperInvariant(), 11);
            label.Foreground = color;
            label.VerticalAlignment = VerticalAlignment.Center;
            button = new Button
            {
                Content = QuickRow(label, reading),
                BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Padding = new Thickness(2, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(button, "Open " + key.ToUpperInvariant() + " details");
            button.Click += (s, e) => OpenMonitoringDetail(key);
            return reading;
        }

        Border TraceSummary(string key, Brush tint, string[] metrics, string[] captions)
        {
            var root = new StackPanel();
            var device = TraceText(key + "Name", 11, MonitorMuted);
            device.Margin = new Thickness(7, 0, 4, 0);
            var type = MonitorLabel(key.ToUpperInvariant(), 12);
            type.Foreground = tint;
            type.FontWeight = FontWeights.SemiBold;
            var name = new DockPanel();
            DockPanel.SetDock(type, Dock.Left);
            name.Children.Add(type);
            name.Children.Add(device);
            var power = TraceText(key + "Power", 11, MonitorMuted);
            root.Children.Add(QuickHeader(name, power));
            var readings = new UniformGrid { Rows = 1, Margin = new Thickness(0, 6, 0, 6) };
            for (int i = 0; i < metrics.Length; i++)
            {
                string id = key + metrics[i];
                var column = new StackPanel { Margin = new Thickness(0, 0, 3, 0) };
                var label = TraceText(id + "Caption", 10, MonitorMuted);
                label.Text = captions[i];
                column.Children.Add(label);
                column.Children.Add(TraceText(id, 12, window.Foreground));
                readings.Children.Add(column);
            }
            root.Children.Add(readings);
            var app = TraceText(key + "LeaderName", 10, MonitorMuted);
            var value = TraceText(key + "LeaderValue", 10, MonitorMuted);
            root.Children.Add(QuickHeader(app, value));
            if (key == "Gpu")
                root.Children.Add(TraceText("GpuVram", 10, MonitorMuted));
            var card = new Border { Child = root, Padding = new Thickness(12, 7, 12, 8) };
            WireMonitorDetails(card, key, false);
            return card;
        }

        TextBlock TraceText(string key, int font, Brush foreground)
        {
            var text = MonitorLabel("", font);
            text.Foreground = foreground;
            traceSummaryValues.Add(key, text);
            return text;
        }

        void LayoutTraceSummaries(bool stacked)
        {
            if (traceSummaries == null)
                return;
            bool gpuFirst = DashboardGpuFirst;
            var first = gpuFirst ? traceGpuSummary : traceCpuSummary;
            var second = gpuFirst ? traceCpuSummary : traceGpuSummary;
            traceSummaries.RowDefinitions.Clear();
            if (stacked)
            {
                traceSummaries.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                traceSummaries.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetColumn(first, 0);
            Grid.SetColumn(second, stacked ? 0 : 1);
            Grid.SetColumnSpan(first, stacked ? 2 : 1);
            Grid.SetColumnSpan(second, stacked ? 2 : 1);
            Grid.SetRow(first, 0);
            Grid.SetRow(second, stacked ? 1 : 0);
        }

        void RenderTraceSummaries()
        {
            if (tracePanel == null || tracePanel.Visibility != Visibility.Visible)
                return;
            foreach (var pair in traceSummaryValues)
            {
                var key = pair.Key;
                var text = pair.Value;
                if (key.EndsWith("Caption", StringComparison.Ordinal))
                {
                    string reading = key.Substring(0, key.Length - "Caption".Length);
                    FrameworkElement source;
                    var column = (StackPanel)text.Parent;
                    column.Visibility = monitorOptionalRows.TryGetValue(reading + "Line", out source)
                        ? source.Visibility : Visibility.Visible;
                    if (reading == "CpuClock")
                        text.Text = monitorCaptions[reading].Text.IndexOf("P-core", StringComparison.Ordinal) >= 0
                            ? "P-core" : "Core";
                    text.ToolTip = monitorCaptions[reading].ToolTip;
                }
                else if (key == "GpuVram")
                {
                    MonitorText(text, monitorVram.Text);
                    text.Visibility = String.IsNullOrEmpty(text.Text) ? Visibility.Collapsed : Visibility.Visible;
                }
                else
                {
                    MonitorText(text, monitorText[key].Text);
                    if (key.EndsWith("LeaderName", StringComparison.Ordinal) || key.EndsWith("LeaderValue", StringComparison.Ordinal)
                        || key.EndsWith("Power", StringComparison.Ordinal))
                        text.Visibility = monitorText[key].Visibility;
                    text.ToolTip = text.Text;
                }
            }
        }

        void SetTraceMetric(int metric)
        {
            traceMetric = metric;
            ResetTraceInspection();
            RefreshTraceDashboard();
            if (window.IsVisible)
                PlayDesignEntrance((FrameworkElement)traceCpu.Parent, 0, 3, 245, startOpacity: .72);
        }

        void ResetTraceInspection()
        {
            traceCursor = 1;
            traceCpu.ClearInspection();
            RefreshTraceLegend();
        }

        string TraceUnit { get { return traceMetric == 1 ? " °C" : traceMetric == 2 ? " W" : "%"; } }

        void RefreshTraceLegend()
        {
            double at = traceCpu.InspectionFraction ?? 1;
            TraceLegendValue(traceCpuValue, traceCpu.History, at);
            TraceLegendValue(traceGpuValue, traceGpu.History, at);
            var inspected = traceCpu.History == null ? null : traceCpu.History.SampleAtFraction(at);
            traceInspection.Text = traceCpu.InspectionFraction.HasValue && inspected != null
                ? inspected.Time.ToLocalTime().ToString("HH:mm:ss") : dashboardReadingsPaused ? "Paused" : "Live";
        }

        void TraceLegendValue(TextBlock label, MetricHistory history, double at)
        {
            var point = history == null ? null : history.SampleAtFraction(at);
            MonitorText(label, point != null && point.Value.HasValue ? point.Value.Value.ToString("0.#") + TraceUnit : "—");
        }

        void RefreshTraceDashboard()
        {
            if (tracePanel == null || tracePanel.Visibility != Visibility.Visible)
                return;
            string suffix = TraceMetricSuffixes[traceMetric];
            MetricHistory cpu, gpu;
            detailHistories.TryGetValue("Cpu" + suffix, out cpu);
            detailHistories.TryGetValue("Gpu" + suffix, out gpu);
            traceCpu.History = cpu;
            traceGpu.History = gpu;
            traceCpu.Comparison = gpu;
            traceCpu.Format = v => v.ToString("0.#") + TraceUnit;
            double ceiling = traceMetric == 1 ? 120 : 100;
            if (traceMetric == 2)
            {
                foreach (var history in new[] { cpu, gpu })
                    if (history != null)
                        foreach (var point in history.Points)
                            if (point.Value.HasValue)
                                ceiling = Math.Max(ceiling, Math.Ceiling(point.Value.Value / 50) * 50);
            }
            traceCpu.Ceiling = traceGpu.Ceiling = ceiling;
            MonitorText(traceUpperAxis, ceiling.ToString("0") + TraceUnit);
            RefreshTraceLegend();
            traceCpu.Refresh();
            traceGpu.Refresh();
        }
    }
}
