using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed class MetricHistory
    {
        public sealed class Point
        {
            public DateTime Time;
            public double? Value;
        }

        readonly Queue<Point> points = new Queue<Point>();
        Point latest;
        public const int Capacity = 120;
        internal int Revision { get; private set; }
        internal int Count { get { return points.Count; } }
        public IEnumerable<Point> Points
        {
            get { return points; }
        }

        public void Add(DateTime time, double? value)
        {
            if (value.HasValue && (Double.IsNaN(value.Value) || Double.IsInfinity(value.Value)))
                value = null;
            latest = new Point { Time = time, Value = value };
            points.Enqueue(latest);
            Revision++;
            while (points.Count > Capacity)
                points.Dequeue();
        }

        public void Clear()
        {
            points.Clear();
            latest = null;
            Revision++;
        }

        public Point SampleAtFraction(double fraction)
        {
            if (points.Count == 0)
                return null;
            var first = points.Peek();
            double span = (latest.Time - first.Time).TotalSeconds;
            if (span <= 0)
                return latest;
            fraction = Math.Max(
                0,
                Math.Min(1, Double.IsNaN(fraction) || Double.IsInfinity(fraction) ? 0 : fraction)
            );
            DateTime target = first.Time.AddSeconds(span * fraction);
            Point nearest = first,
                previous = null;
            double distance = Double.MaxValue;
            foreach (var point in points)
            {
                if (
                    previous != null
                    && (point.Time - previous.Time).TotalSeconds > 15
                    && target > previous.Time
                    && target < point.Time
                )
                    return new Point { Time = target, Value = null };
                double delta = Math.Abs((point.Time - target).TotalSeconds);
                if (delta < distance)
                {
                    distance = delta;
                    nearest = point;
                }
                previous = point;
            }
            return nearest;
        }
    }

    public sealed partial class App
    {
        sealed class DetailMetric
        {
            public Border Root;
            public TextBlock Value,
                Range;
            public MetricHistoryGraph Graph;
            public Func<MonitorSnapshot, double?> Read;
            public Func<double, string> Format;
            public bool Optional;
        }

        readonly Dictionary<string, MetricHistory> detailHistories = new Dictionary<string, MetricHistory>();
        readonly List<DetailMetric> detailMetrics = new List<DetailMetric>();
        ScrollViewer monitoringDetailPage;
        double monitoringReturnOffset;
        TextBlock monitoringDetailSummary,
            monitoringDetailStatus,
            monitoringDetailNotes,
            detailBoardReadings;
        StackPanel detailExtra;
        string monitoringDetailKey;
        AppUsage detailProcess;
        MetricHistory processCpuHistory,
            processGpuHistory,
            processRamHistory,
            processDownHistory,
            processUpHistory;
        DateTime lastDetailSample;
        readonly HashSet<int> detailRetiredPids = new HashSet<int>();
        List<DiskUsage> detailRenderedDisks;

        void ConfigureMonitoringDetails()
        {
            window.PreviewKeyDown += (sender, args) =>
            {
                var key = args.Key == Key.System ? args.SystemKey : args.Key;
                if (
                    monitoringDetailPage != null
                    && (key == Key.Escape || key == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0)
                )
                {
                    ReturnFromMonitoringDetails();
                    args.Handled = true;
                }
            };
            foreach (
                string key in new[]
                {
                    "Cpu",
                    "CpuTemperature",
                    "CpuClock",
                    "WindowsCpuClock",
                    "CpuEClock",
                    "CpuFan",
                    "CpuPower",
                    "Gpu",
                    "GpuTemperature",
                    "GpuClock",
                    "GpuHotspot",
                    "GpuMemoryClock",
                    "GpuFan",
                    "GpuPower",
                    "GpuMemoryAllocated",
                    "GpuMemoryTotal",
                    "Memory",
                    "Download",
                    "Upload",
                    "PsuPowerOut",
                    "PsuPowerIn",
                    "CoolantTemperature",
                }
            )
                detailHistories[key] = new MetricHistory();
        }

        static double? DetailMemory(MonitorSnapshot s)
        {
            return s.MemoryTotal > 0
                ? (double?)(100.0 * (s.MemoryTotal - s.MemoryAvailable) / s.MemoryTotal)
                : null;
        }

        double? DetailReading(string key, MonitorSnapshot s)
        {
            switch (key)
            {
                case "Cpu":
                    return s.Cpu;
                case "CpuTemperature":
                    return s.CpuTemperature;
                case "CpuClock":
                    return s.CpuClock;
                case "WindowsCpuClock":
                    return s.WindowsCpuClock;
                case "CpuEClock":
                    return s.CpuEClock;
                case "CpuFan":
                    return s.CpuFan;
                case "CpuPower":
                    return s.CpuPower;
                case "Gpu":
                    return s.Gpu;
                case "GpuTemperature":
                    return s.GpuTemperature;
                case "GpuClock":
                    return s.GpuClock;
                case "GpuHotspot":
                    return s.GpuHotspot;
                case "GpuMemoryClock":
                    return s.GpuMemoryClock;
                case "GpuFan":
                    return s.GpuFan;
                case "GpuPower":
                    return s.GpuPower;
                case "GpuMemoryAllocated":
                    return s.GpuMemoryAllocated;
                case "GpuMemoryTotal":
                    return s.GpuMemoryTotal;
                case "Memory":
                    return DetailMemory(s);
                case "Download":
                    return s.Download;
                case "Upload":
                    return s.Upload;
                case "PsuPowerOut":
                    return s.PsuPowerOut;
                case "PsuPowerIn":
                    return s.PsuPowerIn;
                case "CoolantTemperature":
                    return s.CoolantTemperature;
                default:
                    return null;
            }
        }

        void PublishMonitoringDetails(MonitorSnapshot sample)
        {
            DateTime now = DateTime.UtcNow;
            lastDetailSample = now;
            foreach (var pair in detailHistories)
                pair.Value.Add(now, DetailReading(pair.Key, sample));
            if (monitoringDetailPage == null)
                return;
            if (detailProcess != null)
            {
                var current = DetailProcessSample(sample, detailProcess);
                processCpuHistory.Add(now, current == null ? null : current.Cpu);
                processGpuHistory.Add(now, current == null ? null : current.Gpu);
                processRamHistory.Add(now, current == null ? (double?)null : current.Memory);
                processDownHistory.Add(
                    now,
                    current == null || !monitorNetwork.Ready ? null : current.Download
                );
                processUpHistory.Add(now, current == null || !monitorNetwork.Ready ? null : current.Upload);
            }
            RenderMonitoringDetails(sample);
        }

        AppUsage DetailProcessSample(MonitorSnapshot sample, AppUsage selected)
        {
            var matching = sample
                .Processes.Where(p =>
                    !detailRetiredPids.Contains(p.Id)
                    && selected.ProcessIds.Contains(p.Id)
                    && (
                        String.Equals(
                            AppUsageGroups.Name(p.Name),
                            selected.Name,
                            StringComparison.OrdinalIgnoreCase
                        ) || String.Equals(p.Name, selected.Name, StringComparison.OrdinalIgnoreCase)
                    )
                )
                .ToArray();
            foreach (int id in selected.ProcessIds)
                if (!matching.Any(p => p.Id == id))
                    detailRetiredPids.Add(id);
            if (matching.Length == 0)
                return null;
            var grouped = AppUsageGroups.Group(matching);
            return new AppUsage
            {
                Name = selected.Name,
                ProcessIds = matching.Select(p => p.Id).ToArray(),
                Cpu = matching.Any(p => p.CpuKnown)
                    ? matching.Where(p => p.CpuKnown).Sum(p => p.Cpu)
                    : (double?)null,
                Gpu =
                    grouped.Count == 1
                        ? grouped[0].Gpu
                        : matching.Where(p => p.Gpu.HasValue).Select(p => p.Gpu).DefaultIfEmpty(null).Max(),
                Memory = matching.Sum(p => p.Memory),
                Download = matching.Any(p => p.Download.HasValue)
                    ? matching.Sum(p => p.Download ?? 0)
                    : (double?)null,
                Upload = matching.Any(p => p.Upload.HasValue)
                    ? matching.Sum(p => p.Upload ?? 0)
                    : (double?)null,
            };
        }

        void OpenMonitoringDetail(string key)
        {
            if (key == "Specs")
                SystemSpecsPage();
            else
                OpenDetailPage(key, null);
        }

        void PauseMonitoringDetails()
        {
            if (diagnosticView != null)
                diagnosticView.Clear();
            if (lastDetailSample == DateTime.MinValue)
                return;
            foreach (var pair in detailHistories)
                pair.Value.Add(DateTime.UtcNow, null);
            lastDetailSample = DateTime.MinValue;
        }

        SystemSpecInventory detailNetworkInventory;

        void AddNetworkDetailInventory(Panel parent)
        {
            parent.Children.Clear();
            detailNetworkInventory = systemSpecsInventory;
            if (detailNetworkInventory == null)
                return;
            foreach (var item in detailNetworkInventory.Items.Where(i => i.Category == "Network"))
            {
                var name = MonitorLabel(item.Name, 14);
                name.TextWrapping = TextWrapping.Wrap;
                parent.Children.Add(name);
                var info = MonitorLabel(String.Join(" · ", item.Fields.Select(p => p.Value)), 11);
                info.TextWrapping = TextWrapping.Wrap;
                info.Foreground = MonitorMuted;
                info.Margin = new Thickness(0, 4, 0, 14);
                parent.Children.Add(info);
            }
        }

        void OpenProcessDetail(AppUsage selected)
        {
            if (selected != null)
                OpenDetailPage("Process", selected);
        }

        void OpenDetailPage(string key, AppUsage selected)
        {
            if (monitoringDetailPage == null)
                monitoringReturnOffset = monitoringPage.VerticalOffset;
            CloseMonitoringDetails();
            if (detailHistories.Count == 0)
                ConfigureMonitoringDetails();
            monitoringDetailKey = key;
            detailProcess = selected;
            detailMetrics.Clear();
            detailRetiredPids.Clear();
            detailRenderedDisks = null;
            var body = new StackPanel();
            var back = new Button
            {
                Content = "‹  Back to Monitoring",
                Foreground = ThemeBrush("AccentBrush"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0, 5, 6, 5),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 10),
            };
            System.Windows.Automation.AutomationProperties.SetName(back, "Back to Monitoring");
            back.Click += (sender, args) => ReturnFromMonitoringDetails();
            body.Children.Add(back);
            var title = MonitorLabel(
                selected == null
                    ? (
                        key == "Memory" ? "Memory"
                        : key == "Cpu" ? "CPU"
                        : key == "Gpu" ? "GPU"
                        : key == "Coolant" ? "Cooling"
                        : key
                    ) + " details"
                    : selected.Name,
                20
            );
            title.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(title);
            monitoringDetailSummary = MonitorLabel("Reading your PC…", 12);
            monitoringDetailSummary.Foreground = MonitorMuted;
            monitoringDetailSummary.TextWrapping = TextWrapping.Wrap;
            monitoringDetailSummary.Margin = new Thickness(0, 8, 0, 18);
            body.Children.Add(monitoringDetailSummary);
            var metricPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            body.Children.Add(metricPanel);
            metricPanel.SizeChanged += (s, e) =>
            {
                double available = Math.Max(1, metricPanel.ActualWidth);
                int columns = available >= 600 ? 2 : 1;
                foreach (var metric in detailMetrics)
                    metric.Root.Width = Math.Max(1, available / columns - 12);
            };
            Func<
                string,
                string,
                Func<MonitorSnapshot, double?>,
                Func<double, string>,
                double?,
                bool,
                MetricHistory,
                DetailMetric
            > add = (id, label, read, format, ceiling, optional, history) =>
            {
                var panel = new StackPanel();
                var heading = MonitorLabel(label, 13);
                panel.Children.Add(heading);
                var value = MonitorLabel("—", 25);
                value.Margin = new Thickness(0, 8, 0, 14);
                panel.Children.Add(value);
                var graph = new MetricHistoryGraph
                {
                    History = history ?? detailHistories[id],
                    Format = format,
                    Ceiling = ceiling,
                    Height = 80,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                panel.Children.Add(graph);
                var range = MonitorLabel("Waiting for history…", 10);
                range.Foreground = MonitorMuted;
                range.Margin = new Thickness(0, 7, 0, 0);
                panel.Children.Add(range);
                var card = new Border
                {
                    Child = panel,
                    Background = ThemeBrush("SurfaceBrush"),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(16),
                    Margin = new Thickness(0, 0, 12, 12),
                };
                metricPanel.Children.Add(card);
                var metric = new DetailMetric
                {
                    Root = card,
                    Value = value,
                    Range = range,
                    Graph = graph,
                    Read = read,
                    Format = format,
                    Optional = optional,
                };
                detailMetrics.Add(metric);
                return metric;
            };
            Func<double, string> percent = v => Percent(v, false),
                temperature = v => v.ToString("0.0") + " °C",
                mhz = v => v.ToString("0") + " MHz",
                rpm = v => v.ToString("0") + " RPM",
                watts = v => v.ToString("0.0") + " W",
                bytes = v => MonitorBytes(v),
                rate = v => MonitorBytes(v) + "/s";
            if (key == "Cpu")
            {
                add("Cpu", "CPU busy time", s => s.Cpu, percent, 100, false, null);
                add(
                    "CpuTemperature",
                    "Package temperature",
                    s => s.CpuTemperature,
                    temperature,
                    null,
                    false,
                    null
                );
                add("CpuClock", "Fastest measured core clock", s => s.CpuClock, mhz, null, true, null);
                add(
                    "WindowsCpuClock",
                    "Windows-reported CPU clock",
                    s => s.WindowsCpuClock,
                    mhz,
                    null,
                    true,
                    null
                );
                add("CpuEClock", "Fastest E-core clock", s => s.CpuEClock, mhz, null, true, null);
                add("CpuPower", "CPU package power", s => s.CpuPower, watts, null, true, null);
                add("CpuFan", "CPU cooling fan", s => s.CpuFan, rpm, null, true, null);
            }
            else if (key == "Gpu")
            {
                add("Gpu", "GPU load", s => s.Gpu, percent, 100, false, null);
                add(
                    "GpuTemperature",
                    "GPU temperature",
                    s => s.GpuTemperature,
                    temperature,
                    null,
                    false,
                    null
                );
                add(
                    "GpuHotspot",
                    "GPU hotspot temperature",
                    s => s.GpuHotspot,
                    temperature,
                    null,
                    true,
                    null
                );
                add("GpuClock", "GPU core clock", s => s.GpuClock, mhz, null, false, null);
                add(
                    "GpuMemoryClock",
                    "GPU memory clock · reported MHz",
                    s => s.GpuMemoryClock,
                    mhz,
                    null,
                    true,
                    null
                );
                add("GpuPower", "GPU power", s => s.GpuPower, watts, null, true, null);
                add(
                    "GpuMemoryAllocated",
                    "Dedicated VRAM used",
                    s => s.GpuMemoryAllocated,
                    bytes,
                    null,
                    true,
                    null
                );
                add("GpuMemoryTotal", "Dedicated VRAM total", s => s.GpuMemoryTotal, bytes, null, true, null);
                add("GpuFan", "GPU cooling fan", s => s.GpuFan, rpm, null, true, null);
            }
            else if (key == "Memory")
                add("Memory", "Physical memory in use", DetailMemory, percent, 100, false, null);
            else if (key == "Network")
            {
                add("Download", "Adapter download", s => s.Download, rate, null, false, null);
                add("Upload", "Adapter upload", s => s.Upload, rate, null, false, null);
            }
            else if (key == "Power")
            {
                add("PsuPowerOut", "PSU DC output power", s => s.PsuPowerOut, watts, null, true, null);
                add(
                    "PsuPowerIn",
                    monitorLast != null && monitorLast.PsuPowerInEstimated
                        ? "PSU AC input · estimated"
                        : "PSU AC input",
                    s => s.PsuPowerIn,
                    watts,
                    null,
                    true,
                    null
                );
            }
            else if (key == "Coolant")
                add(
                    "CoolantTemperature",
                    "Water inlet temperature",
                    s => s.CoolantTemperature,
                    temperature,
                    null,
                    true,
                    null
                );
            else if (key == "Process")
            {
                processCpuHistory = new MetricHistory();
                processGpuHistory = new MetricHistory();
                processRamHistory = new MetricHistory();
                processDownHistory = new MetricHistory();
                processUpHistory = new MetricHistory();
                Func<MonitorSnapshot, AppUsage> process = s => DetailProcessSample(s, detailProcess);
                add(
                    "",
                    "CPU busy time",
                    s =>
                    {
                        var p = process(s);
                        return p == null ? null : p.Cpu;
                    },
                    percent,
                    100,
                    false,
                    processCpuHistory
                );
                add(
                    "",
                    "Busiest GPU engine",
                    s =>
                    {
                        var p = process(s);
                        return p == null ? null : p.Gpu;
                    },
                    percent,
                    100,
                    false,
                    processGpuHistory
                );
                add(
                    "",
                    "Private resident RAM",
                    s =>
                    {
                        var p = process(s);
                        return p == null ? (double?)null : p.Memory;
                    },
                    bytes,
                    null,
                    false,
                    processRamHistory
                );
                add(
                    "",
                    "Download",
                    s =>
                    {
                        var p = process(s);
                        return p == null || !monitorNetwork.Ready ? null : p.Download;
                    },
                    rate,
                    null,
                    false,
                    processDownHistory
                );
                add(
                    "",
                    "Upload",
                    s =>
                    {
                        var p = process(s);
                        return p == null || !monitorNetwork.Ready ? null : p.Upload;
                    },
                    rate,
                    null,
                    false,
                    processUpHistory
                );
            }
            if (key == "Cpu")
            {
                var cooling = new Button
                {
                    Content = "Cooling details",
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 12),
                    Padding = new Thickness(8, 4, 8, 4),
                };
                cooling.Click += (sender, args) => OpenDetailPage("Coolant", null);
                body.Children.Add(cooling);
            }
            detailExtra = new StackPanel();
            body.Children.Add(detailExtra);
            detailBoardReadings = null;
            detailLibreReadings = null;
            detailLibreSection = null;
            if (key == "Cpu" || key == "Gpu")
            {
                detailLibreReadings = MonitorLabel("", 12);
                detailLibreReadings.TextWrapping = TextWrapping.Wrap;
                detailLibreSection = new Expander
                {
                    Header = "Additional LibreHardwareMonitor readings",
                    Foreground = window.Foreground,
                    Content = detailLibreReadings,
                    Margin = new Thickness(0, 3, 0, 6),
                    Visibility = Visibility.Collapsed
                };
                detailExtra.Children.Add(detailLibreSection);
            }
            if (key == "Coolant")
            {
                detailBoardReadings = MonitorLabel("", 13);
                detailBoardReadings.TextWrapping = TextWrapping.Wrap;
                detailExtra.Children.Add(detailBoardReadings);
            }
            if (key == "Network")
                AddNetworkDetailInventory(detailExtra);
            monitoringDetailNotes = MonitorLabel("", 11);
            monitoringDetailNotes.Foreground = MonitorMuted;
            monitoringDetailNotes.TextWrapping = TextWrapping.Wrap;
            monitoringDetailNotes.Margin = new Thickness(0, 9, 0, 9);
            body.Children.Add(
                new Expander
                {
                    Header = "About these readings",
                    Content = monitoringDetailNotes,
                    Foreground = window.Foreground,
                    Margin = new Thickness(0, 4, 0, 8),
                }
            );
            monitoringDetailStatus = MonitorLabel("Recent history · up to 120 samples", 11);
            monitoringDetailStatus.Foreground = MonitorMuted;
            monitoringDetailStatus.TextWrapping = TextWrapping.Wrap;
            monitoringDetailStatus.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(monitoringDetailStatus);
            monitoringDetailPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(monitoringDetailPage, 1);
            Grid.SetRowSpan(monitoringDetailPage, 3);
            Find<Grid>("ContentRoot").Children.Add(monitoringDetailPage);
            monitoringPage.Visibility = Visibility.Collapsed;
            if (window.IsVisible)
                PlayDesignEntrance(monitoringDetailPage, 0, 8, 310, startOpacity: .66);
            Navigation("MonitoringNav");
            Find<TextBlock>("PageHeading").Text = title.Text;
            Find<TextBlock>("PageTitle").Text = "Recent readings and hardware details.";
            if (monitorLast != null)
                RenderMonitoringDetails(monitorLast);
            MonitoringVisibility();
        }

        Expander detailLibreSection;
        TextBlock detailLibreReadings;

        void RenderAdditionalLibreReadings(MonitorSnapshot sample, bool gpu)
        {
            if (detailLibreSection == null)
                return;
            var rows = sample.Sensors.Where(r => r.Provider == LibreHardwareSensorMapper.Provider
                && (r.Metric == SensorMetric.Unknown || gpu && r.Metric == SensorMetric.Fan)
                && r.HasValidValue
                && (gpu ? r.IsLuidBound
                    : r.Device != null && (r.Device.StartsWith("/intelcpu/", StringComparison.Ordinal)
                        || r.Device.StartsWith("/amdcpu/", StringComparison.Ordinal))));
            detailLibreSection.Visibility = rows.Any() ? Visibility.Visible : Visibility.Collapsed;
            if (detailLibreSection.IsExpanded)
                MonitorText(detailLibreReadings, String.Join("\n", rows.OrderBy(r => r.Unit).ThenBy(r => r.Label)
                    .Select(r => r.Label + "   " + r.Value.ToString("0.##") + " " + r.Unit)));
        }

        void ReturnFromMonitoringDetails()
        {
            if (diagnosticView != null && diagnosticView.FromPreferences)
            {
                Page(true);
                return;
            }
            double offset = monitoringReturnOffset;
            MonitoringPage();
            if (window.IsVisible)
                PlayDesignEntrance(monitoringPage, 0, 3, 245, startOpacity: .82);
            window.Dispatcher.BeginInvoke(
                new Action(() => monitoringPage.ScrollToVerticalOffset(offset)),
                System.Windows.Threading.DispatcherPriority.Loaded
            );
        }

        void CloseMonitoringDetails()
        {
            var page = monitoringDetailPage;
            monitoringDetailPage = null;
            diagnosticView = null;
            detailProcess = null;
            detailMetrics.Clear();
            if (page != null)
                Find<Grid>("ContentRoot").Children.Remove(page);
        }

        static bool IsCoolingDetailReading(SensorReading row)
        {
            return (
                    row.Provider == AsusBoardTelemetry.Provider
                    || row.Provider == AsusNotebookTelemetry.Source
                    || row.Provider == WindowsCoolingSensors.Source
                    || (
                        row.Provider == LibreHardwareSensorMapper.Provider
                        && LibreBoardTelemetry.Validate(row, row.Device)
                    )
                )
                && row.HasValidValue
                && row.Metric != SensorMetric.WaterIn;
        }

        void RenderMonitoringDetails(MonitorSnapshot sample)
        {
            if (monitoringDetailPage == null)
                return;
            if (diagnosticView != null)
            {
                diagnosticView.Render(sample, systemSpecsInventory, settings);
                return;
            }
            foreach (var metric in detailMetrics)
            {
                double? value = metric.Read(sample);
                metric.Root.Visibility =
                    metric.Optional && !value.HasValue ? Visibility.Collapsed : Visibility.Visible;
                MonitorText(metric.Value, value.HasValue ? metric.Format(value.Value) : "Unavailable");
                var historical = metric
                    .Graph.History.Points.Where(p => p.Value.HasValue)
                    .Select(p => p.Value.Value)
                    .ToArray();
                MonitorText(
                    metric.Range,
                    historical.Length < 2
                        ? "History begins with the next samples"
                        : "Recent samples · 0 – "
                            + metric.Format(metric.Graph.Ceiling ?? Math.Max(1, historical.Max() * 1.12))
                );
                metric.Graph.Refresh();
            }
            string summary = "";
            if (monitoringDetailKey == "Cpu")
                summary =
                    sample.CpuName
                    + "\n"
                    + sample.CpuClockLabel
                    + " clock; average physical-core clock "
                    + (
                        sample.CpuAverageClock.HasValue
                            ? sample.CpuAverageClock.Value.ToString("0") + " MHz"
                            : "unavailable"
                    )
                    + ". Busy time measures scheduled activity; frequency-weighted utility can differ. "
                    + (
                        sample.CpuEffectiveClock.HasValue
                            ? "Effective all-core clock "
                                + sample.CpuEffectiveClock.Value.ToString("0")
                                + " MHz accounts for idle/sleep time."
                            : "Effective all-core clock is unavailable."
                    );
            else if (monitoringDetailKey == "Gpu")
                summary =
                    sample.GpuName
                    + "\nLoad source · "
                    + (sample.GpuLoadSource ?? "Unavailable")
                    + ". The process table shows each app's busiest Windows GPU engine.";
            else if (monitoringDetailKey == "Memory")
                summary =
                    sample.MemoryTotal == 0
                        ? "Windows memory capacity unavailable"
                        : MonitorBytes(sample.MemoryTotal - sample.MemoryAvailable)
                            + " in use · "
                            + MonitorBytes(sample.MemoryAvailable)
                            + " available · "
                            + MonitorBytes(sample.MemoryTotal)
                            + " usable\nSystem usage includes the kernel, caches and shared pages. App RAM counts private resident pages only.";
            else if (monitoringDetailKey == "Network")
                summary =
                    "Active Ethernet / Wi-Fi adapter byte deltas. Local/VPN app traffic and physical adapter totals can differ; app details are optional.";
            else if (monitoringDetailKey == "Storage")
                summary =
                    "Ready fixed volumes · used space and filesystem capacity. Volume data refreshes every 30 seconds. Physical models appear beside verified volume mappings.";
            else if (monitoringDetailKey == "Power")
                summary =
                    (
                        !sample.PsuPowerOut.HasValue && !sample.PsuPowerIn.HasValue
                            ? "Power supply telemetry unavailable"
                            : sample.PsuName ?? "Power supply"
                    )
                    + "\nPSU DC output measures power delivered to PC components. "
                    + (
                        sample.PsuPowerIn.HasValue
                            ? "AC input "
                                + (sample.PsuPowerInEstimated ? "estimate " : "")
                                + sample.PsuPowerIn.Value.ToString("0.0")
                                + " W."
                            : "AC input is unavailable."
                    )
                    + " This is not a wall-meter measurement."
                    + String.Concat(sample.Sensors.Where(r => r.Provider == CorsairPsuSource.Provider
                        && r.Metric == SensorMetric.Unknown && r.HasValidValue)
                        .Select(r => "\n" + r.Label + "   " + r.Value.ToString("0.##") + " " + r.Unit));
            else if (monitoringDetailKey == "Coolant")
            {
                bool coolingAvailable = sample.Sensors.Any(IsCoolingDetailReading);
                summary =
                    sample.CoolantTemperature.HasValue ? "Water inlet temperature · " + sample.CoolantSource
                    : coolingAvailable ? "Live cooling telemetry"
                    : "Cooling telemetry unavailable";
            }
            else if (monitoringDetailKey == "Process")
            {
                var current = DetailProcessSample(sample, detailProcess);
                summary =
                    (
                        current == null
                            ? "The selected processes have exited or are unavailable."
                            : current.ProcessIds.Length
                                + " selected process(es) still present · PID "
                                + String.Join(", ", current.ProcessIds)
                    )
                    + "\nCPU is whole-machine busy time. RAM is private resident memory. Traffic requires app network details. This view follows the selected PIDs; exited PIDs are retired and newly launched processes are not added. PID reuse by the same executable between samples remains a sampling limitation.";
            }
            RenderAdditionalLibreReadings(sample, monitoringDetailKey == "Gpu");
            if (detailBoardReadings != null && monitoringDetailKey == "Coolant")
            {
                var board = sample.Sensors.Where(IsCoolingDetailReading).ToArray();
                detailBoardReadings.Visibility =
                    board.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                MonitorText(
                    detailBoardReadings,
                    String.Join(
                        "\n",
                        board.Select(r =>
                            settings.FanName(r.Key, r.Label)
                            + "   "
                            + r.Value.ToString(r.Unit == "RPM" ? "0" : "0.#")
                            + " "
                            + r.Unit
                            + " · "
                            + r.Provider
                        )
                    )
                );
            }
            if (
                monitoringDetailKey == "Network"
                && !Object.ReferenceEquals(detailNetworkInventory, systemSpecsInventory)
            )
                AddNetworkDetailInventory(detailExtra);
            if (monitoringDetailKey == "Cpu")
            {
                if (sample.WindowsCpuClock.HasValue)
                    summary +=
                        "\nWindows clock · highest reported logical processor frequency: "
                        + sample.WindowsCpuClock.Value.ToString("0")
                        + " MHz.";
                if (sample.CpuTemperatureSource != null)
                    summary += "\nTemperature · " + sample.CpuTemperatureSource;
                if (sample.CpuFanSource != null)
                    summary += "\nFan · " + sample.CpuFanSource;
            }
            if (monitoringDetailKey == "Gpu" && sample.GpuFanSource != null)
                summary += "\nFan · " + sample.GpuFanSource;
            if (monitoringDetailKey == "Gpu" && sample.LibreGpuSampleAt.HasValue)
                summary += "\nLibreHardwareMonitor · sampled "
                    + sample.LibreGpuSampleAt.Value.ToLocalTime().ToString("HH:mm:ss")
                    + " · " + LibreCpuSource.GpuIntervalSeconds + " second refresh";
            if (monitoringDetailKey == "Cpu" || monitoringDetailKey == "Gpu")
                summary += "\n" + sample.SensorStatus;
            if (monitoringDetailKey == "Gpu" && !String.IsNullOrEmpty(sample.GpuDiagnostic))
                summary += "\n" + sample.GpuDiagnostic;
            if (
                monitoringDetailKey == "Gpu"
                && (
                    sample.GpuTemperature.HasValue
                    || sample.GpuClock.HasValue
                    || sample.GpuPower.HasValue
                    || sample.GpuMemoryClock.HasValue
                    || sample.GpuHotspot.HasValue
                )
            )
            {
                var sources = sample
                    .Sensors.Where(r =>
                        r.IsGpuMetric
                        && r.HasValidValue
                        && String.Equals(
                            r.GpuModel ?? r.Sensor,
                            sample.GpuName,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    .GroupBy(r => r.Provider ?? "HWiNFO");
                foreach (var provider in sources)
                    summary +=
                        "\n"
                        + provider.Key
                        + " · "
                        + String.Join(
                            ", ",
                            provider
                                .Where(r =>
                                    r.Metric != SensorMetric.GpuLoad
                                    || sample.GpuLoadSource != null
                                        && sample.GpuLoadSource.StartsWith(
                                            provider.Key,
                                            StringComparison.OrdinalIgnoreCase
                                        )
                                )
                                .Select(r => r.Label + " (" + r.Unit + ")")
                                .Distinct()
                        );
            }
            if (systemSpecsInventory != null)
            {
                if (monitoringDetailKey == "Cpu" && systemSpecsInventory.ProcessorCount > 1)
                    summary +=
                        "\nCPU busy time includes all processor packages. Sensor readings refer to the reporting package.";
                if (monitoringDetailKey == "Cpu" && !String.IsNullOrEmpty(systemSpecsInventory.BoardModel))
                    summary += "\nMotherboard · " + systemSpecsInventory.BoardModel;
                if (monitoringDetailKey == "Memory")
                    summary +=
                        "\n"
                        + systemSpecsInventory.MemoryModel
                        + " · "
                        + (
                            systemSpecsInventory.ConfiguredRateCaption
                            ?? "See per-module configuration in System specs"
                        );
                if (monitoringDetailKey == "Gpu" && systemSpecsInventory.DashboardAdapter != null)
                {
                    var adapter = systemSpecsInventory.DashboardAdapter;
                    summary +=
                        "\nDXGI · "
                        + MonitorBytes(adapter.DedicatedVideoBytes)
                        + " dedicated video memory · "
                        + MonitorBytes(adapter.SharedSystemBytes)
                        + " shared system memory limit";
                }
            }
            MonitorText(monitoringDetailNotes, summary);
            string overview = summary.Split('\n')[0];
            if (monitoringDetailKey == "Cpu")
                overview = sample.CpuName + " · " + OverviewClockCaption(sample);
            else if (monitoringDetailKey == "Network")
                overview = sample.Links.Count == 0 ? "Ethernet & Wi-Fi · Live adapter traffic"
                    : String.Join("\n", sample.Links.Select(l => DescribeLink(l, true)));
            else if (monitoringDetailKey == "Storage")
                overview = "Capacity and used space across your fixed drives.";
            else if (monitoringDetailKey == "Process")
            {
                var live = DetailProcessSample(sample, detailProcess);
                overview =
                    live == null
                        ? "Selected processes have exited or are unavailable."
                        : live.ProcessIds.Length + " selected process(es) · Live usage";
            }
            MonitorText(monitoringDetailSummary, overview);
            if (
                monitoringDetailKey == "Storage"
                && !Object.ReferenceEquals(detailRenderedDisks, sample.Disks)
            )
            {
                detailRenderedDisks = sample.Disks;
                detailExtra.Children.Clear();
                foreach (var drive in sample.Disks)
                {
                    var panel = new StackPanel();
                    var identity = MonitorLabel(VolumeCaption(drive.Name), 15);
                    identity.TextWrapping = TextWrapping.Wrap;
                    panel.Children.Add(identity);
                    panel.Children.Add(
                        MonitorLabel(
                            MonitorBytes(drive.Total - drive.Free)
                                + " used / "
                                + MonitorBytes(drive.Total)
                                + " total",
                            12
                        )
                    );
                    var meter = new MonitorMeter
                    {
                        Height = 5,
                        Value =
                            drive.Total > 0
                                ? (double?)(100.0 * (drive.Total - drive.Free) / drive.Total)
                                : null,
                        Margin = new Thickness(0, 12, 0, 0),
                    };
                    panel.Children.Add(meter);
                    detailExtra.Children.Add(
                        new Border
                        {
                            Child = panel,
                            Background = ThemeBrush("SurfaceBrush"),
                            CornerRadius = new CornerRadius(14),
                            Padding = new Thickness(16),
                            Margin = new Thickness(0, 0, 0, 12),
                        }
                    );
                }
            }
        }
    }
}
