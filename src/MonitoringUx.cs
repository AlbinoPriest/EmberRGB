using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace EmberRGB
{
    public sealed class MonitorMeter : FrameworkElement
    {
        double? value;
        readonly ScaleTransform barScale = new ScaleTransform(0, 1);
        static readonly System.Windows.Media.Animation.SineEase MeterEase = CreateMeterEase();
        DrawingGroup dialFace;
        Brush dialTrack, dialTicks, dialFill;
        DrawingGroup dialIndicator;
        ArcSegment dialSweep;
        EllipseGeometry dialDot;
        Point dialCenter;
        double dialRadius, dialDotRadius;
        Size dialSize;
        bool dialHasTicks;
        public bool Ring;
        public bool ShowTicks;
        static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
            "DisplayValue", typeof(double), typeof(MonitorMeter),
            new FrameworkPropertyMetadata(0.0, OnDialValueChanged)
        );
        public double? Value
        {
            get { return value; }
            set
            {
                if (this.value != value)
                {
                    bool animate = this.value.HasValue && value.HasValue && IsVisible && App.DesignMotionEnabled;
                    this.value = value;
                    double target = value.HasValue ? MonitoringSampler.Clamp(value.Value) : 0;
                    if (!Ring)
                    {
                        double current = barScale.ScaleX;
                        barScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        barScale.ScaleX = target / 100;
                        if (animate && Math.Abs(target / 100 - current) >= .008)
                            barScale.BeginAnimation(ScaleTransform.ScaleXProperty, MeterAnimation(current, target / 100, 320, false));
                        return;
                    }
                    double previous = (double)GetValue(DisplayValueProperty);
                    BeginAnimation(DisplayValueProperty, null);
                    SetValue(DisplayValueProperty, target);
                    if (animate && Math.Abs(previous - target) >= .8)
                        BeginAnimation(DisplayValueProperty, MeterAnimation(previous, target, 360, true));
                }
            }
        }

        static System.Windows.Media.Animation.SineEase CreateMeterEase()
        {
            var ease = new System.Windows.Media.Animation.SineEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut,
            };
            ease.Freeze();
            return ease;
        }

        static System.Windows.Media.Animation.DoubleAnimation MeterAnimation(double from, double to, int milliseconds, bool ring)
        {
            var animation = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
            {
                FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
                EasingFunction = MeterEase,
            };
            if (ring)
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(animation, 30);
            return animation;
        }

        static void OnDialValueChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            ((MonitorMeter)sender).UpdateDialIndicator((double)args.NewValue);
        }

        void UpdateDialIndicator(double displayed)
        {
            if (dialSweep == null)
                return;
            double sweep = 270 * displayed / 100;
            var endpoint = dialCenter + DialDirection(135 + sweep) * dialRadius;
            dialSweep.Point = endpoint;
            dialSweep.IsLargeArc = sweep > 180;
            if (dialDot != null)
            {
                dialDot.Center = endpoint;
                double dot = displayed > 0 ? dialDotRadius : 0;
                if (dialDot.RadiusX != dot)
                    dialDot.RadiusX = dialDot.RadiusY = dot;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var background = AppearancePalette.DrawingBrush(this, "MeterTrackBrush");
            var accent = AppearancePalette.DrawingBrush(this, "AccentBrush");
            if (!Ring)
            {
                var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
                dc.DrawRoundedRectangle(background, null, bounds, 3, 3);
                var fill = new DrawingGroup { Transform = barScale };
                fill.Children.Add(new GeometryDrawing(accent, null, new RectangleGeometry(bounds, 3, 3)));
                dc.DrawDrawing(fill);
                return;
            }
            double size = Math.Min(ActualWidth, ActualHeight);
            double radius = size * .37;
            double thickness = size * .055;
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            var tickBrush = ShowTicks ? AppearancePalette.DrawingBrush(this, "MutedBrush") : null;
            if (dialFace == null || RenderSize != dialSize || !ReferenceEquals(dialTrack, background)
                || !ReferenceEquals(dialTicks, tickBrush) || dialHasTicks != ShowTicks)
            {
                dialSize = RenderSize;
                dialTrack = background;
                dialTicks = tickBrush;
                dialHasTicks = ShowTicks;
                dialFace = new DrawingGroup();
                using (var face = dialFace.Open())
                {
                    if (ShowTicks && radius > 5)
                        DrawTicks(face, center, size, radius);
                    DrawArc(face, center, radius, 270, DialPen(background, thickness));
                }
                if (dialFace.CanFreeze)
                    dialFace.Freeze();
                dialIndicator = null;
            }
            dc.DrawDrawing(dialFace);
            if (dialIndicator == null || !ReferenceEquals(dialFill, accent))
            {
                dialFill = accent;
                dialCenter = center;
                dialRadius = radius;
                dialDotRadius = thickness * .22;
                dialSweep = new ArcSegment { Size = new Size(radius, radius), SweepDirection = SweepDirection.Clockwise };
                var path = new PathFigure { StartPoint = center + DialDirection(135) * radius };
                path.Segments.Add(dialSweep);
                var geometry = new PathGeometry();
                geometry.Figures.Add(path);
                dialIndicator = new DrawingGroup();
                dialIndicator.Children.Add(new GeometryDrawing(null, DialPen(accent, thickness), geometry));
                dialDot = ShowTicks ? new EllipseGeometry() : null;
                if (dialDot != null)
                    dialIndicator.Children.Add(new GeometryDrawing(
                        AppearancePalette.DrawingBrush(this, "TextBrush"), null, dialDot));
                UpdateDialIndicator((double)GetValue(DisplayValueProperty));
            }
            dc.DrawDrawing(dialIndicator);
        }

        Size tickSize;
        StreamGeometry ticks, majorTicks;
        static Vector DialDirection(double degrees)
        {
            double radians = degrees * Math.PI / 180;
            return new Vector(Math.Cos(radians), Math.Sin(radians));
        }

        void DrawTicks(DrawingContext dc, Point center, double size, double radius)
        {
            var bounds = RenderSize;
            if (ticks == null || tickSize != bounds)
            {
                tickSize = bounds;
                ticks = new StreamGeometry();
                majorTicks = new StreamGeometry();
                using (var minor = ticks.Open())
                using (var major = majorTicks.Open())
                    for (int i = 0; i <= 40; i++)
                    {
                        var direction = DialDirection(135 + i * 6.75);
                        bool longTick = i % 5 == 0;
                        var path = longTick ? major : minor;
                        path.BeginFigure(center + direction * (radius + size * (longTick ? .04 : .06)), false, false);
                        path.LineTo(center + direction * (radius + size * .086), true, false);
                    }
                ticks.Freeze();
                majorTicks.Freeze();
            }
            var brush = AppearancePalette.DrawingBrush(this, "MutedBrush");
            dc.PushOpacity(.42);
            dc.DrawGeometry(null, new Pen(brush, .8), ticks);
            dc.Pop();
            dc.PushOpacity(.70);
            dc.DrawGeometry(null, new Pen(brush, 1), majorTicks);
            dc.Pop();
        }

        static Pen DialPen(Brush brush, double thickness)
        {
            return new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        }

        static void DrawArc(DrawingContext dc, Point center, double radius, double angle, Pen pen)
        {
            if (radius <= 0)
                return;
            double start = 135 * Math.PI / 180,
                end = (135 + angle) * Math.PI / 180;
            var geometry = new StreamGeometry();
            using (var c = geometry.Open())
            {
                c.BeginFigure(
                    new Point(center.X + radius * Math.Cos(start), center.Y + radius * Math.Sin(start)),
                    false,
                    false
                );
                c.ArcTo(
                    new Point(center.X + radius * Math.Cos(end), center.Y + radius * Math.Sin(end)),
                    new Size(radius, radius),
                    0,
                    angle > 180,
                    SweepDirection.Clockwise,
                    true,
                    false
                );
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
    }

    public sealed partial class App
    {
        readonly List<TextBlock> monitorSectionTitles = new List<TextBlock>();
        Border monitorSensorSettingsCard;
        Expander sensorExpander;
        Button monitorTopAppsHeading,
            monitorTrafficAction;
        TextBlock monitorTrafficStatus,
            monitorProcessEmpty;
        List<AppUsage> renderedProcessGroups;
        ScrollViewer monitoringPage;
        readonly Dictionary<string, TextBlock> monitorText = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, MonitorMeter> monitorMeters = new Dictionary<string, MonitorMeter>();

        sealed class MonitorProcessRow
        {
            public Grid Root;
            public TextBlock Name,
                Cpu,
                Gpu,
                Memory,
                Download,
                Upload;
        }

        sealed class MonitorDriveRow
        {
            public StackPanel Root;
            public TextBlock Name,
                Usage,
                Free;
            public MonitorMeter Meter;
        }

        readonly List<MonitorProcessRow> processRows = new List<MonitorProcessRow>();
        readonly List<MonitorDriveRow> driveRows = new List<MonitorDriveRow>();
        readonly Dictionary<string, TextBlock> monitorCaptions = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, FrameworkElement> monitorOptionalRows =
            new Dictionary<string, FrameworkElement>();
        UniformGrid monitorEnvironment;
        Border monitorPowerCard,
            monitorWaterCard;
        readonly Dictionary<string, Border> monitorGaugeLabels = new Dictionary<string, Border>();
        readonly List<Border> monitorCards = new List<Border>();
        readonly Dictionary<string, Grid> monitorGaugeHosts = new Dictionary<string, Grid>(),
            monitorProcessorRows = new Dictionary<string, Grid>(),
            monitorLeaderRows = new Dictionary<string, Grid>();
        readonly Dictionary<string, Button> monitorSortButtons = new Dictionary<string, Button>();
        Grid monitorProcessorGrid,
            monitorMiddleGrid;
        Border monitorCpuCard,
            monitorGpuCard,
            monitorStorageCard;
        ProcessNetworkClient monitorNetwork = new ProcessNetworkClient();
        Button networkDetailsButton,
            networkStopButton;
        bool networkStarting,
            monitorMoreRows;
        string monitorSort = "CPU",
            renderedSort;
        bool renderedMoreRows,
            renderedNetworkReady,
            monitorAscending,
            renderedAscending;
        List<ProcessUsage> renderedProcesses;
        List<DiskUsage> renderedDisks;
        StackPanel monitorSingleDrive;
        TextBlock monitorSingleDriveName, monitorSingleDriveCapacity, monitorSingleDriveFree, monitorNoDrives;
        bool renderedMemorySort;

        static void MonitorText(TextBlock text, string value)
        {
            if (text.Text != value)
                text.Text = value;
        }

        TextBlock networkStatus;
        string networkError;
        TextBlock monitorNetworkNote;
        Grid monitorNetworkRates;
        bool monitorDense;
        StackPanel monitorDrives,
            monitorProcesses;
        TextBlock monitorStatus;
        ComboBox monitorScreen,
            cpuFanChoice,
            gpuFanChoice;
        CheckBox monitorBoot;
        readonly DispatcherTimer monitorTimer = new DispatcherTimer();
        readonly DispatcherTimer placementTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        MonitoringSampler monitorSampler = new MonitoringSampler();
        bool monitorReading,
            monitorSync;
        int monitorGeneration;
        string monitorFanInventory;
        Expander fanNamesPanel;
        StackPanel fanNameRows;

        void RenderFanNames(MonitorSnapshot sample)
        {
            if (fanNamesPanel == null || fanNameRows.IsKeyboardFocusWithin)
                return;
            fanNameRows.Children.Clear();
            foreach (var sensor in sample.Sensors.Where(r => r.Unit == "RPM" && IsCoolingDetailReading(r)))
            {
                string key = sensor.Key;
                if (String.IsNullOrEmpty(key))
                    continue;
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var label = new TextBlock { Text = sensor.Label, ToolTip = sensor.Sensor + " · " + sensor.Provider,
                    Width = 145, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center, Foreground = window.Foreground };
                var box = new TextBox { MaxLength = 32, Text = settings.FanName(key, ""),
                    ToolTip = "Leave blank to use the detected name" };
                AutomationProperties.SetName(box, "Display name for " + sensor.Label);
                box.LostKeyboardFocus += (sender, args) =>
                {
                    string name = box.Text.Trim();
                    if (name == settings.FanName(key, ""))
                        return;
                    if (settings.FanNames == null)
                        settings.FanNames = new Dictionary<string, string>();
                    if (name.Length == 0)
                        settings.FanNames.Remove(key);
                    else
                        settings.FanNames[key] = name;
                    monitorFanInventory = null;
                    SaveSettings();
                };
                box.KeyDown += (sender, args) =>
                {
                    if (args.Key == Key.Enter)
                        box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                };
                row.Children.Add(label);
                row.Children.Add(box);
                fanNameRows.Children.Add(row);
            }
            fanNamesPanel.Visibility = fanNameRows.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        MonitorSnapshot monitorLast;
        bool monitorSortMemory;
        Brush MonitorMuted
        {
            get { return (Brush)window.FindResource("MutedBrush"); }
        }

        TextBlock MonitorLabel(string text, int size = 12)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = window.Foreground,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        TextBlock MonitorSectionTitle(string label)
        {
            var title = MonitorLabel(label, 15);
            monitorSectionTitles.Add(title);
            return title;
        }

        TextBlock MonitorValue(string key, int size = 14)
        {
            var text = MonitorLabel("—", size);
            monitorText[key] = text;
            text.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            return text;
        }

        MonitorMeter Meter(string key, bool ring = false, int size = 130)
        {
            var meter = new MonitorMeter
            {
                Ring = ring,
                Height = ring ? size : 5,
                Width = ring ? size : Double.NaN,
                HorizontalAlignment = ring ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            };
            monitorMeters[key] = meter;
            return meter;
        }

        Border MonitorCard(UIElement content)
        {
            var card = new Border
            {
                Background = ThemeBrush("SurfaceBrush"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Child = content,
            };
            monitorCards.Add(card);
            return card;
        }

        Grid MonitorColumns(params double[] widths)
        {
            var grid = new Grid();
            foreach (double width in widths)
                grid.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = width == 0 ? new GridLength(14) : new GridLength(width, GridUnitType.Star),
                    }
                );
            return grid;
        }

        UIElement MonitorGauge(string key, int size)
        {
            var gauge = new Grid
            {
                Width = size,
                Height = size,
                VerticalAlignment = VerticalAlignment.Top,
            };
            monitorGaugeHosts[key] = gauge;
            gauge.Children.Add(Meter(key, true, size));
            var text = MonitorValue(key, 29);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            var label = new Border
            {
                Child = text,
                Width = size - 28,
                Height = size - 28,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            monitorGaugeLabels[key] = label;
            gauge.Children.Add(label);
            if (key == "Cpu" || key == "Gpu")
                AddEditorialLoadGraph(key, gauge);
            return gauge;
        }

        Border ProcessorCard(string key, string title)
        {
            var body = new StackPanel();
            var heading = new Grid { Margin = new Thickness(0, 0, 18, 8) };
            processorHeadings.Add(key, heading);
            heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heading.ColumnDefinitions.Add(new ColumnDefinition());
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var captionTitle = MonitorSectionTitle(title);
            captionTitle.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(captionTitle);
            var hardware = MonitorValue(key + "Name", 11);
            hardware.Foreground = MonitorMuted;
            hardware.Margin = new Thickness(10, 0, 0, 0);
            hardware.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hardware, 1);
            heading.Children.Add(hardware);
            var power = MonitorValue(key + "Power", 11);
            power.Foreground = MonitorMuted;
            power.Margin = new Thickness(8, 0, 0, 0);
            power.VerticalAlignment = VerticalAlignment.Center;
            power.ToolTip = key == "Cpu" ? "CPU package power" : "GPU power";
            Grid.SetColumn(power, 2);
            heading.Children.Add(power);
            body.Children.Add(heading);
            var row = new Grid();
            monitorProcessorRows[key] = row;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(ProcessorGauge(key));
            var stats = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 6, 0, 0),
            };
            string[] labels =
                key == "Cpu"
                    ? new[] { "Temperature", "Fastest P-core", "Fastest E-core", "Average core clock", "CPU header fan" }
                    : new[] { "Temperature", "Hotspot", "Core clock", "Memory clock", "Cooling fan" };
            string[] suffix =
                key == "Cpu"
                    ? new[] { "Temperature", "Clock", "EClock", "AverageClock", "Fan" }
                    : new[] { "Temperature", "Hotspot", "Clock", "MemoryClock", "Fan" };
            for (int i = 0; i < suffix.Length; i++)
            {
                var line = new Grid();
                line.ColumnDefinitions.Add(new ColumnDefinition());
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                monitorOptionalRows[key + suffix[i] + "Line"] = line;
                var caption = MonitorLabel(labels[i], 11);
                caption.ToolTip = SensorExplanation(key + suffix[i]);
                line.ToolTip = caption.ToolTip;
                monitorCaptions[key + suffix[i]] = caption;
                caption.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(caption);
                var value = MonitorValue(key + suffix[i], 12);
                value.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(value, 1);
                line.Children.Add(value);
                stats.Children.Add(line);
                var bar = Meter(key + suffix[i]);
                monitorOptionalRows[key + suffix[i] + "Bar"] = bar;
                bar.Margin = new Thickness(0, 5, 0, suffix[i] == "Fan" ? 0 : 10);
                stats.Children.Add(bar);
            }
            if (key == "Gpu")
                AddEditorialVram(stats);
            Grid.SetColumn(stats, 1);
            row.Children.Add(stats);
            body.Children.Add(row);
            AddMonitorLeader(body, key);
            var card = MonitorCardWithLeader(body, key);
            WireMonitorDetails(card, key);
            return card;
        }

        void ConfigureMonitoring()
        {
            if (!String.IsNullOrEmpty(settings.WindowScreen))
                window.WindowStartupLocation = WindowStartupLocation.Manual;
            var root = new StackPanel();
            AddEditorialMonitoringHeading(root);
            if (settings.NewProfile)
                AddHardwareWelcome(root);
            AddTraceDashboard(root);
            AddProcessorAndMetricCards(root);
            var middle = MonitorColumns(1, 0, 1, 0, 1.2);
            monitorMiddleGrid = middle;
            AddMemoryCard(middle);
            AddNetworkCard(middle);
            AddStorageCard(middle);
            AddMonitoringDividers(middle, 2);
            root.Children.Add(secondaryPanel = WrapMonitoringGroup(middle));
            AddProcessCard(root);
            ConfigureDashboardCards(root);
            ConfigureSensorPreferences();
            monitoringPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = root,
                Visibility = Visibility.Collapsed,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(monitoringPage, 1);
            Grid.SetRowSpan(monitoringPage, 3);
            Find<Grid>("ContentRoot").Children.Add(monitoringPage);
            Find<Button>("MonitoringNav").Click += (s, e) => MonitoringPage();
            ConnectMonitoringEvents();
        }

        void AddProcessorAndMetricCards(StackPanel root)
        {
            var processors = MonitorColumns(1, 0, 1);
            monitorProcessorGrid = processors;
            monitorCpuCard = ProcessorCard("Cpu", "CPU");
            monitorGpuCard = ProcessorCard("Gpu", "GPU");
            processors.Children.Add(monitorCpuCard);
            Grid.SetColumn(monitorGpuCard, 2);
            processors.Children.Add(monitorGpuCard);
            AddMonitoringDividers(processors, 1);
            root.Children.Add(processorPanel = WrapMonitoringGroup(processors));
            monitorEnvironment = new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0) };
            monitorPowerCard = MetricSlotCard(0, "SystemPower");
            monitorWaterCard = MetricSlotCard(1, "Coolant");
            foreach (var item in new[] { monitorPowerCard, monitorWaterCard })
                monitorEnvironment.Children.Add(item);
            root.Children.Add(monitorEnvironment);
        }

        void AddMemoryCard(Grid middle)
        {
            var ram = new StackPanel();
            var ramHeading = new DockPanel { Margin = new Thickness(0, 0, 18, 0) };
            var ramTitle = MonitorSectionTitle("Memory");
            DockPanel.SetDock(ramTitle, Dock.Left);
            ramHeading.Children.Add(ramTitle);
            var ramModel = MonitorValue("MemoryModel", 11);
            ramModel.Foreground = MonitorMuted;
            ramModel.VerticalAlignment = VerticalAlignment.Center;
            ramModel.Margin = new Thickness(8, 0, 0, 0);
            ramModel.Text = "";
            ramHeading.Children.Add(ramModel);
            ram.Children.Add(ramHeading);
            ram.Children.Add(MonitorGauge("Memory", 90));
            traceMemoryMeter = new MonitorMeter
            {
                Height = 4, Margin = new Thickness(0, 3, 0, 6), Visibility = Visibility.Collapsed
            };
            ram.Children.Add(traceMemoryMeter);
            var ramDetail = MonitorValue("MemoryDetail", 11);
            ramDetail.Foreground = MonitorMuted;
            ramDetail.HorizontalAlignment = HorizontalAlignment.Center;
            ram.Children.Add(MemoryReadingRow("Used / total", ramDetail));
            AddMemorySpeed(ram);
            AddMonitorLeader(ram, "Memory");
            var ramCard = monitorMemoryCard = MonitorCardWithLeader(ram, "Memory");
            WireMonitorDetails(ramCard, "Memory");
            middle.Children.Add(ramCard);
        }

        void AddNetworkCard(Grid middle)
        {
            var net = new StackPanel();
            net.Children.Add(MonitorSectionTitle("Network"));
            monitorNetworkNote = new TextBlock
            {
                Text = "Ethernet & Wi-Fi",
                Foreground = MonitorMuted,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 6),
            };
            var linkRow = new Grid();
            linkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            linkRow.ColumnDefinitions.Add(new ColumnDefinition());
            monitorLinkIcon = new NetworkLinkIcon
            {
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center,
            };
            linkRow.Children.Add(monitorLinkIcon);
            Grid.SetColumn(monitorNetworkNote, 1);
            linkRow.Children.Add(monitorNetworkNote);
            net.Children.Add(linkRow);
            monitorNetworkRates = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            monitorNetworkRates.ColumnDefinitions.Add(new ColumnDefinition());
            monitorNetworkRates.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            monitorNetworkRates.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int rateIndex = 0;
            foreach (string rateKey in new[] { "Download", "Upload" })
            {
                var block = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                block.ColumnDefinitions.Add(new ColumnDefinition());
                block.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = MonitorLabel("", 11);
                label.Inlines.Add(new System.Windows.Documents.Run(rateKey == "Download" ? "↓  " : "↑  ")
                {
                    Foreground = ThemeBrush("AccentBrush"),
                });
                label.Inlines.Add(new System.Windows.Documents.Run(rateKey));
                label.Foreground = MonitorMuted;
                label.VerticalAlignment = VerticalAlignment.Center;
                block.Children.Add(label);
                var rate = MonitorValue(rateKey, 20);
                Grid.SetColumn(rate, 1);
                block.Children.Add(rate);
                Grid.SetRow(block, rateIndex++);
                monitorNetworkRates.Children.Add(block);
            }
            net.Children.Add(monitorNetworkRates);
            AddMonitorLeader(net, "Network");
            networkDetailsButton = new Button
            {
                Content = "Enable automatic app traffic",
                FontSize = 11,
                Padding = new Thickness(8, 4, 8, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 10, 0, 0),
                ToolTip =
                    "One-time Windows permission installs a protected, demand-start helper. Future launches need no prompt; no service or driver is installed.",
            };
            networkDetailsButton.Click += async (s, e) => await EnableNetworkDetails();
            var networkCard = monitorNetworkCard = MonitorCardWithLeader(net, "Network");
            WireMonitorDetails(networkCard, "Network");
            Grid.SetColumn(networkCard, 2);
            middle.Children.Add(networkCard);
        }

        void AddStorageCard(Grid middle)
        {
            var storage = new StackPanel();
            storage.Children.Add(MonitorSectionTitle("Storage"));
            monitorSingleDrive = new StackPanel { Visibility = Visibility.Collapsed };
            monitorSingleDrive.Children.Add(MonitorGauge("StorageUsed", 90));
            monitorSingleDriveCapacity = StorageGaugeCaption();
            monitorSingleDriveFree = StorageGaugeCaption();
            monitorSingleDriveName = StorageGaugeCaption();
            monitorSingleDriveName.Foreground = window.Foreground;
            monitorSingleDriveName.Margin = new Thickness(0, 5, 0, 0);
            monitorSingleDrive.Children.Add(monitorSingleDriveCapacity);
            monitorSingleDrive.Children.Add(monitorSingleDriveFree);
            monitorSingleDrive.Children.Add(monitorSingleDriveName);
            storage.Children.Add(monitorSingleDrive);
            monitorNoDrives = StorageGaugeCaption();
            monitorNoDrives.Text = "No volumes reported";
            monitorNoDrives.Margin = new Thickness(0, 10, 0, 0);
            monitorNoDrives.Visibility = Visibility.Collapsed;
            storage.Children.Add(monitorNoDrives);
            monitorDrives = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            storage.Children.Add(monitorDrives);
            var storageCard = MonitorCard(storage);
            monitorStorageCard = storageCard;
            WireMonitorDetails(storageCard, "Storage");
            Grid.SetColumn(storageCard, 4);
            middle.Children.Add(storageCard);
        }

        TextBlock StorageGaugeCaption()
        {
            var text = MonitorLabel("", 11);
            text.Foreground = MonitorMuted;
            text.TextAlignment = TextAlignment.Center;
            return text;
        }

        void AddProcessCard(StackPanel root)
        {
            var processes = new StackPanel();
            var header = new Grid();
            var topApps = new Button
            {
                Content = "Top apps  ›",
                FontSize = 16,
                FontWeight = FontWeights.Medium,
                Padding = new Thickness(0, 2, 4, 2),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                ToolTip = "Show more apps",
            };
            monitorTopAppsHeading = topApps;
            window.RegisterName("TopAppsHeading", topApps);
            System.Windows.Automation.AutomationProperties.SetName(topApps, "Expand top apps");
            topApps.Click += (sender, args) =>
            {
                monitorMoreRows = !monitorMoreRows;
                topApps.Content = monitorMoreRows ? "Top apps  ⌄" : "Top apps  ›";
                topApps.ToolTip = monitorMoreRows ? "Show fewer apps" : "Show more apps";
                System.Windows.Automation.AutomationProperties.SetName(
                    topApps,
                    monitorMoreRows ? "Collapse top apps" : "Expand top apps"
                );
                if (monitorLast != null)
                    RenderMonitorProcesses(monitorLast);
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(topApps);
            monitorTrafficStatus = MonitorLabel("", 11);
            monitorTrafficStatus.Foreground = MonitorMuted;
            monitorTrafficStatus.Margin = new Thickness(8, 0, 6, 0);
            monitorTrafficStatus.VerticalAlignment = VerticalAlignment.Center;
            monitorTrafficStatus.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(monitorTrafficStatus, 1);
            header.Children.Add(monitorTrafficStatus);
            monitorTrafficAction = new Button
            {
                Content = "Enable app traffic",
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 11,
                ToolTip =
                    "Enable Down and Up per app. First-time setup asks for Windows administrator approval.",
            };
            AutomationProperties.SetName(monitorTrafficAction, "Enable per-app download and upload");
            monitorTrafficAction.Click += async (s, e) => await StartNetworkDetails(true);
            Grid.SetColumn(monitorTrafficAction, 2);
            header.Children.Add(monitorTrafficAction);
            processes.Children.Add(header);
            var table = new StackPanel();
            var headings = ProcessColumns();
            headings.Children.Add(MonitorRule(6));
            headings.Margin = new Thickness(0, 6, 0, 5);
            headings.Children.Add(
                new TextBlock
                {
                    Text = "App",
                    Foreground = MonitorMuted,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            );
            string[] labels = { "CPU", "GPU", "RAM", "Down", "Up" };
            for (int i = 0; i < labels.Length; i++)
            {
                string sort = labels[i];
                var button = new Button
                {
                    Content = sort,
                    Background = Brushes.Transparent,
                    FontSize = 11,
                    Padding = new Thickness(3, 4, 3, 4),
                    BorderThickness = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    ToolTip =
                        sort == "RAM" ? "Private resident memory"
                        : sort == "GPU" ? "Busiest GPU engine"
                        : sort == "Down" || sort == "Up" ? "TCP/UDP traffic, including local connections"
                        : "Percent of the whole CPU",
                };
                button.Click += (s, e) =>
                {
                    monitorAscending = monitorSort == sort ? !monitorAscending : false;
                    monitorSort = sort;
                    monitorSortMemory = false;
                    if (monitorLast != null)
                        RenderMonitorProcesses(monitorLast);
                };
                monitorSortButtons[sort] = button;
                Grid.SetColumn(button, i + 1);
                headings.Children.Add(button);
            }
            table.Children.Add(headings);
            monitorProcesses = new StackPanel();
            table.Children.Add(monitorProcesses);
            monitorProcessEmpty = MonitorLabel("Reading app counters…", 11);
            monitorProcessEmpty.Foreground = MonitorMuted;
            table.Children.Add(monitorProcessEmpty);
            monitorProcessScroller = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = table,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            processes.Children.Add(monitorProcessScroller);
            var processesCard = MonitorCard(processes);
            monitorAppsCard = processesCard;
            processesCard.PreviewMouseWheel += ProcessCardMouseWheel;
            root.Children.Add(processesCard);
        }

        void ConfigureSensorPreferences()
        {
            monitorStatus = new TextBlock
            {
                Text = "Reading sensor status…",
                Foreground = MonitorMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 12),
            };
            var setup = new StackPanel();
            setup.Children.Add(
                new TextBlock
                {
                    Text =
                        "Windows supplies basic metrics. Available sensor providers can add temperatures, clocks, power and fan speeds. Missing or stale readings appear as unavailable.",
                    Foreground = MonitorMuted,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                }
            );
            var libreCatalog = new CheckBox
            {
                Content = "Show additional LibreHardwareMonitor sensors in the metric picker",
                IsChecked = settings.LibreSensorCatalog,
            };
            libreCatalog.Checked += (s, e) =>
            {
                settings.LibreSensorCatalog = true;
                SaveSettings();
            };
            libreCatalog.Unchecked += (s, e) =>
            {
                settings.LibreSensorCatalog = false;
                SaveSettings();
            };
            setup.Children.Add(libreCatalog);
            var legacyAsus = new CheckBox
            {
                Content = "Allow ASUS Com Service fallback on Z690 Hero",
                IsChecked = settings.EnableLegacyAsusSensors,
                ToolTip =
                    "If direct readings are missing, use the existing ASUS service for supported fan, pump and water-in readings. Locked controllers may not expose RPM. This does not control fan speeds.",
            };
            legacyAsus.Click += (s, e) =>
            {
                settings.EnableLegacyAsusSensors = legacyAsus.IsChecked == true;
                SaveSettings();
            };
            setup.Children.Add(legacyAsus);
            var sharePsu = new CheckBox
            {
                Content = "Allow shared USB readings for supported Corsair PSUs",
                IsChecked = settings.AllowSharedCorsairPsu,
                ToolTip =
                    "Use when exclusive USB access fails. Close other utilities that read the Corsair PSU first.",
            };
            sharePsu.Click += (s, e) =>
            {
                settings.AllowSharedCorsairPsu = sharePsu.IsChecked == true;
                SaveSettings();
            };
            setup.Children.Add(sharePsu);
            setup.Children.Add(
                new TextBlock
                {
                    Text = "Cooling sensor labels",
                    FontSize = 14,
                    Margin = new Thickness(0, 16, 0, 8),
                    Foreground = window.Foreground,
                }
            );
            cpuFanChoice = FanChoice("CPU header", setup, true);
            gpuFanChoice = FanChoice("GPU / waterblock", setup, false);
            fanNameRows = new StackPanel();
            fanNamesPanel = new Expander { Header = "Rename cooling sensors", Content = fanNameRows,
                Visibility = Visibility.Collapsed, Foreground = window.Foreground, Margin = new Thickness(0, 8, 0, 0) };
            setup.Children.Add(fanNamesPanel);
            var note = new TextBlock
            {
                Text =
                    "CPU clock is the fastest regular P-core clock; effective and average clocks are separate in CPU details. Select a motherboard RPM sensor for your waterblock if wanted. App data refreshes every 3 seconds. RAM is private resident memory; GPU is the busiest engine. App traffic includes TCP/UDP on local, VPN and physical connections, so it can exceed the adapter total. App traffic uses a one-time Windows setup, then starts automatically while enabled. Its collector pauses when Monitoring is hidden.",
                Foreground = MonitorMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0),
            };
            setup.Children.Add(note);
            setup.Children.Add(networkDetailsButton);
            networkStatus = MonitorLabel("App traffic off", 11);
            networkStatus.TextWrapping = TextWrapping.Wrap;
            networkStatus.Foreground = MonitorMuted;
            networkStatus.Margin = new Thickness(0, 8, 0, 0);
            setup.Children.Add(networkStatus);
            var disableNetwork = new Button
            {
                Content = "Stop app network details",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 0),
            };
            disableNetwork.Click += (s, e) =>
            {
                settings.AppNetworkEnabled = false;
                networkError = null;
                SaveSettings();
                monitorNetwork.Dispose();
                if (monitorSampler != null)
                    monitorSampler.Network = null;
                networkDetailsButton.Visibility = Visibility.Visible;
                networkDetailsButton.Content = "Enable automatic app traffic";
                RenderNetworkStatus();
            };
            networkStopButton = disableNetwork;
            setup.Children.Add(disableNetwork);
            monitorBoot = new CheckBox
            {
                Content = "Show Monitoring when Windows starts",
                IsChecked = settings.ShowDashboardOnStartup,
            };
            monitorBoot.Click += (s, e) =>
            {
                settings.ShowDashboardOnStartup = monitorBoot.IsChecked == true;
                SaveSettings();
            };
            setup.Children.Add(monitorBoot);
            setup.Children.Add(
                new TextBlock
                {
                    Text = "Open on screen",
                    Foreground = window.Foreground,
                    Margin = new Thickness(0, 12, 0, 6),
                }
            );
            monitorScreen = new ComboBox { MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var item = new ComboBoxItem
                {
                    Content =
                        screen.DeviceName.Replace(@"\\.\", "")
                        + " · "
                        + screen.Bounds.Width
                        + " × "
                        + screen.Bounds.Height
                        + (screen.Primary ? " · Main" : ""),
                    Tag = screen.DeviceName,
                };
                monitorScreen.Items.Add(item);
                if (screen.DeviceName == settings.WindowScreen)
                    monitorScreen.SelectedItem = item;
            }
            if (monitorScreen.SelectedIndex < 0)
                monitorScreen.SelectedIndex = 0;
            setup.Children.Add(monitorScreen);
            var move = new Button
            {
                Content = "Use this screen",
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 9, 0, 0),
            };
            move.Click += (s, e) =>
            {
                settings.WindowScreen = (string)((ComboBoxItem)monitorScreen.SelectedItem).Tag;
                settings.WindowLeft = 0.5;
                settings.WindowTop = 0.5;
                ApplyMonitoringPlacement();
                SaveSettings();
            };
            setup.Children.Add(move);
            var refreshRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 14, 0, 0),
            };
            refreshRow.Children.Add(
                new TextBlock
                {
                    Text = "Refresh every",
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = window.Foreground,
                    Margin = new Thickness(0, 0, 12, 0),
                }
            );
            var interval = new ComboBox { Width = 90 };
            foreach (int seconds in new[] { 1, 2, 5 })
            {
                var option = new ComboBoxItem { Content = seconds + " sec", Tag = seconds };
                interval.Items.Add(option);
                if (seconds == settings.MonitorSeconds)
                    interval.SelectedItem = option;
            }
            if (interval.SelectedIndex < 0)
                interval.SelectedIndex = 0;
            interval.SelectionChanged += (s, e) =>
            {
                settings.MonitorSeconds = (int)((ComboBoxItem)interval.SelectedItem).Tag;
                monitorTimer.Interval = TimeSpan.FromSeconds(settings.MonitorSeconds);
                SaveSettings();
            };
            refreshRow.Children.Add(interval);
            setup.Children.Add(refreshRow);
            var sensorSection = new StackPanel();
            var heading = new DockPanel();
            var diagnostics = HardwareReviewButton(true);
            DockPanel.SetDock(diagnostics, Dock.Right);
            heading.Children.Add(diagnostics);
            var label = MonitorLabel("Monitoring & sensors", 16);
            label.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(label);
            sensorSection.Children.Add(heading);
            setup.Children.Insert(0, monitorStatus);
            sensorExpander = new Expander
            {
                Header = "Sensor settings",
                Content = setup,
                Foreground = window.Foreground,
            };
            sensorExpander.Expanded += (s, e) => MonitoringVisibility();
            sensorExpander.Collapsed += (s, e) => MonitoringVisibility();
            sensorSection.Children.Add(sensorExpander);
            AddProcessorMetricSettings(sensorSection);
            var settingsCard = MonitorCard(sensorSection);
            monitorSensorSettingsCard = settingsCard;
            settingsCard.Margin = new Thickness(0, 14, 0, 0);
            ((Panel)Find<ScrollViewer>("SettingsPage").Content).Children.Insert(1, settingsCard);
        }

        void ConnectMonitoringEvents()
        {
            monitorTimer.Interval = TimeSpan.FromSeconds(
                settings.MonitorSeconds >= 1 && settings.MonitorSeconds <= 5 ? settings.MonitorSeconds : 1
            );
            monitorTimer.Tick += async (s, e) => await RefreshMonitoring();
            Find<ScrollViewer>("SettingsPage").IsVisibleChanged += (s, e) => MonitoringVisibility();
            window.IsVisibleChanged += (s, e) => MonitoringVisibility();
            window.StateChanged += (s, e) =>
            {
                MonitoringVisibility();
                placementTimer.Stop();
                placementTimer.Start();
            };
            window.LocationChanged += (s, e) =>
            {
                placementTimer.Stop();
                placementTimer.Start();
            };
            window.SizeChanged += (s, e) =>
            {
                placementTimer.Stop();
                placementTimer.Start();
            };
            placementTimer.Tick += (s, e) =>
            {
                placementTimer.Stop();
                SaveMonitoringPlacement();
            };
            window.SourceInitialized += (s, e) => ApplyMonitoringPlacement();
        }

        ComboBox FanChoice(string label, Panel parent, bool cpu)
        {
            var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(125) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(
                new TextBlock
                {
                    Text = label,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = window.Foreground,
                }
            );
            var combo = new ComboBox
            {
                MaxWidth = 500,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MaxDropDownHeight = 260,
            };
            combo.SelectionChanged += (s, e) =>
            {
                if (monitorSync || combo.SelectedItem == null)
                    return;
                string key = (string)((ComboBoxItem)combo.SelectedItem).Tag;
                if (cpu)
                    settings.CpuFanSensor = key;
                else
                    settings.GpuFanSensor = key;
                SaveSettings();
            };
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            parent.Children.Add(row);
            return combo;
        }

        void MonitoringPage()
        {
            CloseMonitoringDetails();
            HideSystemSpecs();
            HideAmbient();
            Find<Grid>("LightingPage").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("LightingScroll").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("MousePage").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("SettingsPage").Visibility = Visibility.Collapsed;
            foreach (string id in new[] { "LightingStatus", "ApplyBar", "MouseApplyBar" })
                Find<Border>(id).Visibility = Visibility.Collapsed;
            monitoringPage.Visibility = Visibility.Visible;
            Navigation("MonitoringNav");
            if (IsTraceMonitoring)
                RefreshTraceDashboard();
            Find<TextBlock>("PageTitle").Text = "Your PC, at a glance.";
            EnsureVisibleInventory();
            MonitoringVisibility();
        }

        void HideMonitoring()
        {
            HideSystemSpecs();
            CloseMonitoringDetails();
            if (monitoringPage != null)
            {
                monitoringPage.Visibility = Visibility.Collapsed;
                MonitoringVisibility();
            }
        }

        bool MonitoringActive
        {
            get
            {
                return MonitoringVisible && (!dashboardReadingsPaused || monitoringDetailPage != null)
                    || !monitoringSuspended
                        && sensorExpander != null
                        && sensorExpander.IsExpanded
                        && Find<ScrollViewer>("SettingsPage").Visibility == Visibility.Visible
                        && window.Opacity > 0
                        && window.IsVisible
                        && window.WindowState != WindowState.Minimized
                        && !quitting;
            }
        }

        static MonitorSnapshot MonitoringRead(
            MonitoringSampler sampler,
            string cpu,
            string gpu,
            bool dashboard,
            SystemSpecInventory inventory,
            int intervalMs,
            bool windowsClock
        )
        {
            var adapter = inventory == null ? null : inventory.DashboardAdapter;
            bool ambiguous =
                adapter != null
                && !GraphicsAdapterInfo.MatchesSensor(inventory.Adapters, adapter, adapter.Name);
            if (!dashboard)
                return sampler.ReadSensors(
                    cpu,
                    gpu,
                    inventory,
                    adapter == null ? null : adapter.Name,
                    ambiguous,
                    intervalMs
                );
            return sampler.Read(
                cpu,
                gpu,
                adapter == null ? null : adapter.Name,
                ambiguous,
                inventory,
                intervalMs,
                windowsClock
            );
        }

        bool MonitoringVisible
        {
            get
            {
                return (
                        monitoringPage != null && monitoringPage.Visibility == Visibility.Visible
                        || monitoringDetailPage != null
                            && monitoringDetailPage.Visibility == Visibility.Visible
                    )
                    && !monitoringSuspended
                    && window.Opacity > 0
                    && window.IsVisible
                    && window.WindowState != WindowState.Minimized
                    && !quitting;
            }
        }

        async void MonitoringVisibility()
        {
            if (!MonitoringVisible)
                PauseMonitoringDetails();
            if (MonitoringActive)
            {
                EnsureVisibleInventory();
                monitorNetwork.SetActive(MonitoringVisible);
                if (!monitorTimer.IsEnabled)
                {
                    if (!monitorReading && monitorSampler != null)
                        monitorSampler.Dispose();
                    monitorSampler = new MonitoringSampler { Network = monitorNetwork };
                    monitorTimer.Start();
                    await RefreshMonitoring();
                }
            }
            else
            {
                PauseMonitoringDetails();
                monitorTimer.Stop();
                monitorGeneration++;
                monitorNetwork.SetActive(false);
                if (!monitorReading && monitorSampler != null)
                    monitorSampler.Dispose();
            }
        }

        async Task RefreshMonitoring()
        {
            if (monitorReading || !MonitoringActive)
                return;
            monitorReading = true;
            int generation = monitorGeneration;
            string cpu = settings.CpuFanSensor,
                gpu = settings.GpuFanSensor;
            var sampler = monitorSampler;
            bool monitoringDashboardRead = MonitoringVisible;
            var inventory = systemSpecsInventory;
            int hardwareGeneration = inventoryGeneration;
            int intervalMs = (int)monitorTimer.Interval.TotalMilliseconds;
            bool windowsClock =
                (monitoringDetailPage != null && monitoringDetailKey == "Cpu")
                || (savedMetrics[0] != null && savedMetrics[0].Id == "WindowsCpuClock")
                || (savedMetrics[1] != null && savedMetrics[1].Id == "WindowsCpuClock");
            bool psuDetails = (monitoringDetailPage != null && monitoringDetailKey == "Power") || savedMetrics.Any(m =>
                m != null && m.Id.StartsWith("Sensor:" + CorsairPsuSource.Provider + ":", StringComparison.Ordinal)
                && !m.Id.EndsWith(":output", StringComparison.Ordinal));
            bool libreCatalog = settings.LibreSensorCatalog,
                legacyAsus = settings.EnableLegacyAsusSensors,
                sharePsu = settings.AllowSharedCorsairPsu;
            await DispatchMonitoringRead(
                () =>
                {
                    sampler.LibreSensorCatalog = libreCatalog;
                    sampler.AllowSharedCorsairPsu = sharePsu;
                    sampler.PsuDetails = psuDetails;
                    sampler.AllowLegacyAsusSensors = legacyAsus;
                    return MonitoringRead(
                        sampler,
                        cpu,
                        gpu,
                        monitoringDashboardRead,
                        inventory,
                        intervalMs,
                        windowsClock
                    );
                },
                (sample, error) =>
                {
                    try
                    {
                        if (generation != monitorGeneration || !MonitoringActive)
                            return;
                        if (error != null)
                        {
                            string reason = "Monitoring unavailable · " + error.GetBaseException().Message;
                            monitorStatus.Text = reason;
                            if (MonitoringVisible)
                            {
                                var missing = new MonitorSnapshot
                                {
                                    SensorStatus = reason,
                                    ProcessStatus = reason,
                                    HardwareInventoryPending = systemSpecsInventory == null && !inventoryReadCompleted,
                                };
                                ApplyHardwareInventory(missing);
                                RenderMonitoring(missing);
                            }
                        }
                        else if (MonitoringVisible)
                        {
                            if (monitoringDashboardRead)
                            {
                                sample.HardwareInventoryPending = hardwareGeneration != inventoryGeneration
                                    || !Object.ReferenceEquals(inventory, systemSpecsInventory)
                                    || (inventory == null && !inventoryReadCompleted);
                                ApplyHardwareInventory(sample);
                                RenderMonitoring(sample);
                            }
                        }
                        else
                            RenderSensorSettings(sample);
                    }
                    finally
                    {
                        monitorReading = false;
                        // Space publications from completion, even when a hardware query took longer than usual.
                        if (generation == monitorGeneration && MonitoringActive && monitorTimer.IsEnabled)
                        {
                            monitorTimer.Stop();
                            monitorTimer.Start();
                        }
                        if (sampler != monitorSampler || !MonitoringActive)
                            sampler.Dispose();
                    }
                }
            );
        }

        internal async Task DispatchMonitoringRead(
            Func<MonitorSnapshot> read,
            Action<MonitorSnapshot, Exception> publish
        )
        {
            MonitorSnapshot sample = null;
            Exception error = null;
            try
            {
                sample = await Task.Run(read).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                error = e;
            }
            await window.Dispatcher.InvokeAsync(() => publish(sample, error));
        }

        static string MonitorBytes(double bytes)
        {
            string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
            int unit = 0;
            while (bytes >= 1024 && unit < units.Length - 1)
            {
                bytes /= 1024;
                unit++;
            }
            return bytes.ToString(unit >= 3 ? "0.0" : "0") + " " + units[unit];
        }

        internal static string Percent(double value, bool compact)
        {
            if (value > 0 && value < 0.05)
                return "<" + 0.1.ToString("0.0") + "%";
            return value.ToString(compact && (value == 0 || value >= 1) ? "0" : "0.0") + "%";
        }

        static bool UseWindowsClock(MonitorSnapshot sample)
        {
            return !sample.CpuClock.HasValue && sample.WindowsCpuClock.HasValue;
        }

        static string OverviewClockCaption(MonitorSnapshot sample)
        {
            return UseWindowsClock(sample) ? "Windows CPU clock" : sample.CpuClockLabel;
        }

        void SetMonitor(string key, double? value, string unit, double maximum)
        {
            var label = monitorText[key];
            string reading = !value.HasValue ? "—"
                : unit == "%" ? Percent(value.Value, true) : value.Value.ToString("0") + unit;
            if (label.Text != reading)
            {
                MonitorText(label, reading);
                if (monitorMeters[key].Ring && reading.EndsWith("%", StringComparison.Ordinal))
                {
                    label.Inlines.Clear();
                    label.Inlines.Add(new System.Windows.Documents.Run(reading.Substring(0, reading.Length - 1)));
                    label.Inlines.Add(new System.Windows.Documents.Run("%") { FontSize = label.FontSize * .61,
                        Foreground = MonitorMuted });
                }
            }
            monitorMeters[key].Value = value.HasValue ? 100 * value / maximum : null;
        }

        void RenderMonitoring(MonitorSnapshot sample)
        {
            if (dashboardReadingsPaused && monitoringDetailPage == null)
                return;
            monitorLast = sample;
            RememberPsuChoices(sample);
            PublishMonitoringDetails(sample);
            RefreshEditorialLoadGraphs();
            if (IsTraceMonitoring)
                RefreshTraceDashboard();
            RenderEnvironment(sample);
            RefreshQuickTelemetry();
            RenderMonitoringRefinements(sample);
            MonitorText(monitorCaptions["CpuClock"], OverviewClockCaption(sample));
            monitorCaptions["CpuClock"].ToolTip = UseWindowsClock(sample)
                ? "Highest current Windows-reported logical processor frequency."
                : SensorExplanation("CpuClock");
            monitorCaptions["CpuTemperature"].ToolTip =
                sample.CpuTemperatureSource ?? SensorExplanation("CpuTemperature");
            monitorCaptions["GpuTemperature"].ToolTip =
                sample.GpuTemperatureSource ?? SensorExplanation("GpuTemperature");
            monitorCaptions["GpuClock"].ToolTip = sample.GpuClockSource;
            monitorCaptions["GpuHotspot"].ToolTip =
                sample.GpuHotspotSource ?? SensorExplanation("GpuHotspot");
            monitorCaptions["CpuFan"].ToolTip = sample.CpuFanSource;
            MonitorText(monitorCaptions["CpuFan"], settings.FanName(settings.CpuFanSensor,
                String.IsNullOrEmpty(settings.CpuFanSensor) ? "CPU header fan" : "Assigned fan"));
            monitorCaptions["GpuFan"].ToolTip = sample.GpuFanSource;
            MonitorText(
                monitorCaptions["GpuFan"],
                settings.FanName(settings.GpuFanSensor, String.IsNullOrEmpty(settings.GpuFanSensor) ? "GPU fan" : "Assigned fan")
            );
            UpdateOptionalMonitorRows();
            SetMonitor("Cpu", sample.Cpu, "%", 100);
            SetMonitor("Gpu", sample.Gpu, "%", 100);
            SetMonitor("CpuTemperature", sample.CpuTemperature, "°C", 100);
            SetMonitor("GpuTemperature", sample.GpuTemperature, "°C", 100);
            SetMonitor("CpuClock", sample.CpuClock ?? sample.WindowsCpuClock, " MHz", 6000);
            SetMonitor("GpuClock", sample.GpuClock, " MHz", 3000);
            SetMonitor("CpuEClock", sample.CpuEClock, " MHz", 5000);
            SetMonitor("CpuAverageClock", sample.CpuAverageClock, " MHz", 6000);
            SetMonitor("GpuHotspot", sample.GpuHotspot, "°C", 110);
            SetMonitor("GpuMemoryClock", sample.GpuMemoryClock, " MHz", 1600);
            SetMonitor("CpuFan", sample.CpuFan, " RPM", 2500);
            SetMonitor("GpuFan", sample.GpuFan, " RPM", 2500);
            MonitorText(monitorText["CpuName"], sample.CpuName);
            MonitorText(monitorText["GpuName"], sample.GpuName);
            monitorText["CpuName"].ToolTip = sample.CpuName;
            monitorText["GpuName"].ToolTip = sample.GpuName;
            string memoryName = systemSpecsInventory == null ? "" : systemSpecsInventory.MemoryModel ?? "";
            MonitorText(monitorText["MemoryModel"], memoryName);
            monitorText["MemoryModel"].ToolTip = memoryName;
            double? memory =
                sample.MemoryTotal > 0
                    ? 100.0 * (sample.MemoryTotal - sample.MemoryAvailable) / sample.MemoryTotal
                    : (double?)null;
            SetMonitor("Memory", memory, "%", 100);
            if (IsTraceMonitoring)
                traceMemoryMeter.Value = memory;
            monitorText["MemoryDetail"].Text =
                sample.MemoryTotal > 0
                    ? MonitorBytes(sample.MemoryTotal - sample.MemoryAvailable)
                        + " / "
                        + MonitorBytes(sample.MemoryTotal)
                    : "—";
            monitorText["Download"].Text = sample.Download.HasValue
                ? MonitorBytes(sample.Download.Value) + "/s"
                : "—";
            monitorText["Upload"].Text = sample.Upload.HasValue
                ? MonitorBytes(sample.Upload.Value) + "/s"
                : "—";
            RenderMonitorDisks(sample);
            RenderMonitorProcesses(sample);
            RenderMonitorLeaders(sample);
            if (IsTraceMonitoring)
                RenderTraceSummaries();
            RenderAppTraffic();
        }

        void RenderAppTraffic()
        {
            if (monitorTrafficAction == null)
                return;
            bool connected = monitorNetwork.Connected;
            bool retry = settings.AppNetworkEnabled || networkError != null;
            string explanation = networkError ?? monitorNetwork.Status ?? "";
            string caption =
                networkStarting ? "Starting app traffic…"
                : monitorNetwork.Ready ? "App traffic live"
                : connected ? "App traffic warming up"
                : retry ? "App traffic unavailable"
                : "";
            MonitorText(monitorTrafficStatus, caption);
            monitorTrafficStatus.ToolTip = String.IsNullOrEmpty(explanation) ? null : explanation;
            monitorTrafficAction.Content = retry ? "Retry app traffic" : "Enable app traffic";
            monitorTrafficAction.Visibility =
                !connected && !networkStarting && !monitorNetwork.Ready
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            monitorTrafficAction.IsEnabled = !networkStarting;
            monitorTrafficAction.ToolTip = retry
                ? explanation + " · Retry per-app download and upload"
                : "Enable Down and Up per app. First-time setup asks for Windows administrator approval.";
            AutomationProperties.SetName(
                monitorTrafficAction,
                retry ? "Retry per-app download and upload" : "Enable per-app download and upload"
            );
        }

        void RenderNetworkStatus()
        {
            RenderAppTraffic();
            if (networkStatus != null)
                MonitorText(
                    networkStatus,
                    networkError
                        ?? (
                            networkStarting ? "Starting automatic app traffic…"
                            : monitorNetwork.Connected
                                ? (
                                    MonitoringVisible
                                        ? monitorNetwork.Status
                                        : "Enabled · paused outside Monitoring"
                                )
                            : settings.AppNetworkEnabled
                                ? "Enabled · collector unavailable. Use Retry to reconnect."
                            : "Off · enable once to remember this on future launches."
                        )
                );
        }

        void RenderSensorSettings(MonitorSnapshot sample)
        {
            networkDetailsButton.Visibility = monitorNetwork.Connected
                ? Visibility.Collapsed
                : Visibility.Visible;
            RenderNetworkStatus();
            monitorStatus.Text = sample.SensorStatus + " · " + DateTime.Now.ToString("HH:mm:ss");
            string inventory = String.Join(
                "|",
                sample.Sensors.Where(r => r.Unit == "RPM" && !String.IsNullOrEmpty(r.Key)).Select(r => r.Key)
            );
            if (inventory != monitorFanInventory)
            {
                monitorFanInventory = inventory;
                RenderFanNames(sample);
                monitorSync = true;
                foreach (var combo in new[] { cpuFanChoice, gpuFanChoice })
                {
                    combo.Items.Clear();
                    combo.Items.Add(
                        new ComboBoxItem
                        {
                            Content = combo == cpuFanChoice ? "Automatic · CPU fan" : "Automatic · GPU fan",
                            Tag = "",
                        }
                    );
                    foreach (
                        var sensor in sample.Sensors.Where(r =>
                            r.Unit == "RPM" && !String.IsNullOrEmpty(r.Key)
                        )
                    )
                        combo.Items.Add(
                            new ComboBoxItem
                            {
                                Content = settings.FanName(sensor.Key, sensor.Label) + " · " + sensor.Sensor,
                                Tag = sensor.Key,
                            }
                        );
                    string chosen = combo == cpuFanChoice ? settings.CpuFanSensor : settings.GpuFanSensor;
                    foreach (ComboBoxItem item in combo.Items)
                        if ((string)item.Tag == (chosen ?? ""))
                            combo.SelectedItem = item;
                    if (combo.SelectedIndex < 0 && String.IsNullOrEmpty(chosen))
                        combo.SelectedIndex = 0;
                }
                monitorSync = false;
            }
        }

        void RenderMonitorDisks(MonitorSnapshot sample)
        {
            if (Object.ReferenceEquals(renderedDisks, sample.Disks))
                return;
            renderedDisks = sample.Disks;
            var single = sample.Disks.Count == 1 && sample.Disks[0].Total > 0
                && sample.Disks[0].Free >= 0 && sample.Disks[0].Free <= sample.Disks[0].Total
                ? sample.Disks[0] : null;
            monitorSingleDrive.Visibility = single == null ? Visibility.Collapsed : Visibility.Visible;
            monitorDrives.Visibility = single == null ? Visibility.Visible : Visibility.Collapsed;
            monitorNoDrives.Visibility = sample.Disks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (single != null)
            {
                double used = single.Total - single.Free;
                SetMonitor("StorageUsed", 100.0 * used / single.Total, "%", 100);
                MonitorText(monitorSingleDriveCapacity, MonitorBytes(used) + " / " + MonitorBytes(single.Total));
                MonitorText(monitorSingleDriveFree, MonitorBytes(single.Free) + " free");
                string identity = VolumeCaption(single.Name);
                MonitorText(monitorSingleDriveName, identity);
                monitorSingleDriveName.ToolTip = identity;
                foreach (var row in driveRows)
                    row.Root.Visibility = Visibility.Collapsed;
                return;
            }

            while (driveRows.Count < sample.Disks.Count)
            {
                var name = MonitorLabel("", 12);
                var usage = MonitorLabel("", 11);
                usage.HorizontalAlignment = HorizontalAlignment.Right;
                usage.Foreground = MonitorMuted;
                var line = new Grid();
                line.ColumnDefinitions.Add(new ColumnDefinition());
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                name.Margin = new Thickness(0, 0, 5, 0);
                line.Children.Add(name);
                Grid.SetColumn(usage, 1);
                line.Children.Add(usage);
                var meter = new MonitorMeter { Height = 5, Margin = new Thickness(0, 7, 0, 10) };
                var free = MonitorLabel("", 11);
                free.Foreground = MonitorMuted;
                free.HorizontalAlignment = HorizontalAlignment.Right;
                var root = new StackPanel();
                root.Children.Add(line);
                root.Children.Add(meter);
                root.Children.Add(free);
                monitorDrives.Children.Add(root);
                driveRows.Add(
                    new MonitorDriveRow
                    {
                        Root = root,
                        Name = name,
                        Usage = usage,
                        Free = free,
                        Meter = meter,
                    }
                );
            }
            ApplyMonitorDensity(monitorDense);
            for (int i = 0; i < driveRows.Count; i++)
            {
                var row = driveRows[i];
                row.Root.Visibility = i < sample.Disks.Count ? Visibility.Visible : Visibility.Collapsed;
                if (i >= sample.Disks.Count)
                    continue;
                var disk = sample.Disks[i];
                row.Root.Margin = sample.Disks.Count == 2
                    ? new Thickness(0, i == 0 ? 2 : 10, 0, 0) : new Thickness(0);
                string identity = VolumeCaption(disk.Name);
                MonitorText(row.Name, identity);
                row.Name.ToolTip = identity;
                MonitorText(
                    row.Usage,
                    MonitorBytes(disk.Total - disk.Free) + " / " + MonitorBytes(disk.Total)
                );
                MonitorText(row.Free, MonitorBytes(disk.Free) + " free");
                row.Free.ToolTip = "Free space on " + disk.Name + " · refreshes every 30 seconds";
                row.Meter.Value =
                    disk.Total > 0 ? 100.0 * (disk.Total - disk.Free) / disk.Total : (double?)null;
            }
        }

        Grid ProcessColumns()
        {
            var row = new Grid();
            // All rows receive the same finite viewport, independent of the longest process name.
            row.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(130, GridUnitType.Star) }
            );
            foreach (int width in new[] { 50, 50, 70, 78, 78 })
                row.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = new GridLength(width, GridUnitType.Star),
                        MaxWidth = width,
                    }
                );
            return row;
        }

        void RenderMonitorProcesses(MonitorSnapshot sample)
        {
            if (
                Object.ReferenceEquals(renderedProcesses, sample.Processes)
                && Object.ReferenceEquals(renderedProcessGroups, sample.Apps)
                && renderedMemorySort == monitorSortMemory
                && renderedSort == monitorSort
                && renderedMoreRows == monitorMoreRows
                && renderedNetworkReady == monitorNetwork.Ready
                && renderedAscending == monitorAscending
            )
                return;
            renderedProcesses = sample.Processes;
            renderedProcessGroups = sample.Apps;
            renderedMemorySort = monitorSortMemory;
            renderedSort = monitorSort;
            renderedMoreRows = monitorMoreRows;
            renderedNetworkReady = monitorNetwork.Ready;
            renderedAscending = monitorAscending;
            var focusedRow = processRows.FirstOrDefault(r => r.Root.IsKeyboardFocused);
            var focusedApp = focusedRow == null ? null : focusedRow.Root.Tag as AppUsage;
            monitorProcessEmpty.Visibility =
                sample.Processes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MonitorText(
                monitorProcessEmpty,
                String.IsNullOrEmpty(sample.ProcessStatus)
                    ? "Waiting for Windows app counters…"
                    : "Windows app counters unavailable"
            );
            monitorProcessEmpty.ToolTip = sample.ProcessStatus;
            string sampled = sample.ProcessSampleAt.HasValue
                ? " · sampled " + sample.ProcessSampleAt.Value.ToLocalTime().ToString("T")
                : "";
            monitorTopAppsHeading.ToolTip =
                (monitorMoreRows ? "Show fewer" : "Show more")
                + " apps and background processes · 3-second samples"
                + sampled;
            var rows = sample.GroupedApps.Where(p => AppUsageGroups.IsApp(p.Name)).ToList();
            string sort = monitorSortMemory ? "RAM" : monitorSort;
            foreach (var item in monitorSortButtons)
            {
                if (item.Key == "Down" || item.Key == "Up")
                {
                    item.Value.IsEnabled = monitorNetwork.Ready;
                    item.Value.ToolTip = monitorNetwork.Ready
                        ? "Sort by per-app TCP and UDP bytes per second"
                        : "App traffic must be enabled and sampled before sorting.";
                }
                item.Value.Content = item.Key + (item.Key == sort ? (monitorAscending ? " ↑" : " ↓") : "");
                item.Value.Foreground = item.Key == sort ? ThemeBrush("AccentBrush") : MonitorMuted;
            }
            Func<AppUsage, double> key = p =>
                sort == "CPU" ? p.Cpu ?? -1
                : sort == "GPU" ? p.Gpu ?? -1
                : sort == "RAM" ? p.Memory
                : sort == "Down" ? (monitorNetwork.Ready ? p.Download ?? -1 : -1)
                : (monitorNetwork.Ready ? p.Upload ?? -1 : -1);
            var known = rows.Where(p => key(p) >= 0);
            var unknown = rows.Where(p => key(p) < 0);
            var ordered = monitorAscending
                ? known.OrderBy(key).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                : known
                    .OrderByDescending(key)
                    .ThenByDescending(p => p.Memory)
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase);
            var selected = ordered.Concat(unknown).Take(monitorMoreRows ? 12 : 4).ToArray();
            while (processRows.Count < selected.Length)
            {
                var root = ProcessColumns();
                root.Children.Add(MonitorRule(6));
                root.MinHeight = 18;
                root.Margin = new Thickness(0, monitorDense ? 1 : 3, 0, monitorDense ? 1 : 3);
                WireProcessDetails(root);
                var name = MonitorLabel("", 12);
                name.Height = 18;
                name.LineHeight = 18;
                name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                name.VerticalAlignment = VerticalAlignment.Center;
                root.Children.Add(name);
                var texts = new List<TextBlock>();
                for (int i = 1; i <= 5; i++)
                {
                    var text = MonitorLabel("", 11);
                    text.VerticalAlignment = VerticalAlignment.Center;
                    text.HorizontalAlignment = HorizontalAlignment.Right;
                    Grid.SetColumn(text, i);
                    root.Children.Add(text);
                    texts.Add(text);
                }
                monitorProcesses.Children.Add(root);
                processRows.Add(
                    new MonitorProcessRow
                    {
                        Root = root,
                        Name = name,
                        Cpu = texts[0],
                        Gpu = texts[1],
                        Memory = texts[2],
                        Download = texts[3],
                        Upload = texts[4],
                    }
                );
            }
            for (int i = 0; i < processRows.Count; i++)
            {
                var row = processRows[i];
                row.Root.Visibility = i < selected.Length ? Visibility.Visible : Visibility.Collapsed;
                if (i >= selected.Length)
                {
                    row.Root.Tag = null;
                    continue;
                }
                var process = selected[i];
                row.Root.Tag = process;
                System.Windows.Automation.AutomationProperties.SetName(
                    row.Root,
                    "Details for " + process.Name
                );
                MonitorText(row.Name, process.Name);
                row.Name.ToolTip =
                    process.ProcessIds.Length
                    + " process(es) · PID "
                    + String.Join(", ", process.ProcessIds)
                    + sampled;
                MonitorText(row.Cpu, process.Cpu.HasValue ? Percent(process.Cpu.Value, false) : "—");
                MonitorText(row.Gpu, process.Gpu.HasValue ? Percent(process.Gpu.Value, false) : "—");
                MonitorText(row.Memory, MonitorBytes(process.Memory));
                MonitorText(
                    row.Download,
                    monitorNetwork.Ready && process.Download.HasValue
                        ? MonitorBytes(process.Download.Value) + "/s"
                        : "—"
                );
                MonitorText(
                    row.Upload,
                    monitorNetwork.Ready && process.Upload.HasValue
                        ? MonitorBytes(process.Upload.Value) + "/s"
                        : "—"
                );
            }
            if (focusedApp != null)
            {
                var matching = processRows.FirstOrDefault(row =>
                {
                    var app = row.Root.Tag as AppUsage;
                    return app != null
                        && String.Equals(app.Name, focusedApp.Name, StringComparison.OrdinalIgnoreCase)
                        && app.ProcessIds.Intersect(focusedApp.ProcessIds).Any();
                });
                if (matching == null)
                    monitorTopAppsHeading.Focus();
                else if (matching != focusedRow)
                    matching.Root.Focus();
            }
        }

        void AddMonitorLeader(Panel parent, string key)
        {
            var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            monitorLeaderRows[key] = row;
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = MonitorValue(key + "LeaderName", 11);
            name.Foreground = MonitorMuted;
            name.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(name);
            var value = MonitorValue(key + "LeaderValue", 11);
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            parent.Children.Add(row);
        }

        List<AppUsage> renderedLeaderApps;
        string renderedLeaderLuid;
        bool renderedLeaderNetworkReady,
            renderedLeaderNetworkConnected;

        void RenderMonitorLeaders(MonitorSnapshot sample)
        {
            var groups = sample.GroupedApps;
            var adapter = systemSpecsInventory == null ? null : systemSpecsInventory.DashboardAdapter;
            string luid = adapter == null ? null : adapter.Luid;
            if (
                Object.ReferenceEquals(renderedLeaderApps, groups)
                && renderedLeaderLuid == luid
                && renderedLeaderNetworkReady == monitorNetwork.Ready
                && renderedLeaderNetworkConnected == monitorNetwork.Connected
            )
                return;
            renderedLeaderApps = groups;
            renderedLeaderLuid = luid;
            renderedLeaderNetworkReady = monitorNetwork.Ready;
            renderedLeaderNetworkConnected = monitorNetwork.Connected;
            var apps = groups.Where(p => AppUsageGroups.IsApp(p.Name)).ToList();
            Leader(
                "Cpu",
                apps.Where(p => p.Cpu.HasValue).OrderByDescending(p => p.Cpu).FirstOrDefault(),
                p => Percent(p.Cpu.Value, false)
            );
            var gpu =
                luid == null
                    ? apps.Where(p => p.Gpu.HasValue).OrderByDescending(p => p.Gpu).FirstOrDefault()
                    : AppUsageGroups.LeadingOnAdapter(sample.Processes, luid);
            Leader(
                "Gpu",
                gpu,
                p => Percent(p.Gpu.Value, false),
                gpu == null && sample.Processes.Count > 0 ? "App GPU usage unavailable" : null
            );
            Leader(
                "Memory",
                apps.OrderByDescending(p => p.Memory).FirstOrDefault(),
                p => MonitorBytes(p.Memory)
            );
            Leader(
                "Network",
                apps.Where(p => monitorNetwork.Ready && (p.Download.HasValue || p.Upload.HasValue))
                    .OrderByDescending(p => (p.Download ?? 0) + (p.Upload ?? 0))
                    .FirstOrDefault(),
                p => MonitorBytes((p.Download ?? 0) + (p.Upload ?? 0)) + "/s"
            );
        }

        void Leader(string key, AppUsage app, Func<AppUsage, string> value, string unavailable = null)
        {
            string empty =
                unavailable
                ?? (
                    key == "Network"
                        ? (monitorNetwork.Connected ? "App traffic warming up" : "App traffic off")
                        : "Reading app usage…"
                );
            MonitorText(monitorText[key + "LeaderName"], app == null ? empty : app.Name);
            MonitorText(monitorText[key + "LeaderValue"], app == null ? "—" : value(app));
            monitorText[key + "LeaderName"].ToolTip =
                app == null
                    ? (unavailable ?? "Waiting for a valid sample")
                    : app.Name
                        + " · "
                        + app.ProcessIds.Length
                        + " process(es)"
                        + (key == "Network" ? " · TCP/UDP including local connections" : "");
        }

        async Task EnableNetworkDetails()
        {
            await StartNetworkDetails(true);
        }

        async Task StartSavedNetworkDetails()
        {
            if (settings.AppNetworkEnabled)
                await StartNetworkDetails(false);
        }

        async Task StartNetworkDetails(bool explicitRequest)
        {
            if (networkStarting || quitting)
                return;
            networkStarting = true;
            networkError = null;
            if (networkDetailsButton != null)
                networkDetailsButton.IsEnabled = false;
            if (networkStopButton != null)
                networkStopButton.IsEnabled = false;
            RenderNetworkStatus();
            try
            {
                bool installed = await Task.Run(() => NetworkRegistration.IsReady());
                if (!installed)
                {
                    if (!explicitRequest)
                        throw new InvalidOperationException(
                            "Automatic app traffic needs one-time setup in Preferences."
                        );
                    await NetworkRegistration.Setup();
                }
                if (quitting)
                    return;
                monitorNetwork.Dispose();
                monitorNetwork = new ProcessNetworkClient();
                await monitorNetwork.Start(true);
                if (quitting)
                {
                    monitorNetwork.Dispose();
                    return;
                }
                if (monitorSampler != null)
                    monitorSampler.Network = monitorNetwork;
                monitorNetwork.SetActive(MonitoringVisible);
                if (explicitRequest)
                {
                    settings.AppNetworkEnabled = true;
                    SaveSettings();
                }
            }
            catch (Exception e)
            {
                networkError = "App network unavailable · " + e.GetBaseException().Message;
            }
            finally
            {
                networkStarting = false;
                RenderNetworkStatus();
                if (networkDetailsButton != null)
                {
                    networkDetailsButton.IsEnabled = true;
                    networkDetailsButton.Visibility = monitorNetwork.Connected
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                    networkDetailsButton.Content = settings.AppNetworkEnabled
                        ? "Retry automatic app traffic"
                        : "Enable automatic app traffic";
                }
                if (networkStopButton != null)
                    networkStopButton.IsEnabled = true;
            }
        }

        Rect MonitoringWorkArea(Forms.Screen screen)
        {
            var source = PresentationSource.FromVisual(window);
            var transform =
                source != null && source.CompositionTarget != null
                    ? source.CompositionTarget.TransformFromDevice
                    : Matrix.Identity;
            var area = screen.WorkingArea;
            return new Rect(
                transform.Transform(new Point(area.Left, area.Top)),
                transform.Transform(new Point(area.Right, area.Bottom))
            );
        }

        void ApplyMonitoringPlacement()
        {
            if (String.IsNullOrEmpty(settings.WindowScreen))
                return;
            var screen =
                Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.WindowScreen)
                ?? Forms.Screen.PrimaryScreen;
            var area = MonitoringWorkArea(screen);
            window.WindowState = WindowState.Normal;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Width = Math.Max(
                window.MinWidth,
                Math.Min(settings.WindowWidth > 0 ? settings.WindowWidth : 1240, area.Width)
            );
            window.Height = Math.Max(
                window.MinHeight,
                Math.Min(settings.WindowHeight > 0 ? settings.WindowHeight : 800, area.Height)
            );
            window.Left =
                area.Left
                + Math.Max(0, area.Width - window.Width) * Math.Max(0, Math.Min(1, settings.WindowLeft));
            window.Top =
                area.Top
                + Math.Max(0, area.Height - window.Height) * Math.Max(0, Math.Min(1, settings.WindowTop));
            if (settings.WindowMaximized)
                window.WindowState = WindowState.Maximized;
        }

        void SaveMonitoringPlacement()
        {
            if (quitting || !window.IsVisible || window.WindowState == WindowState.Minimized)
                return;
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
                return;
            var screen = Forms.Screen.FromHandle(handle);
            var area = MonitoringWorkArea(screen);
            settings.WindowScreen = screen.DeviceName;
            settings.WindowMaximized = window.WindowState == WindowState.Maximized;
            var bounds =
                window.WindowState == WindowState.Normal
                    ? new Rect(window.Left, window.Top, window.Width, window.Height)
                    : window.RestoreBounds;
            if (bounds.IsEmpty)
                return;
            settings.WindowWidth = bounds.Width;
            settings.WindowHeight = bounds.Height;
            settings.WindowLeft =
                area.Width > bounds.Width ? (bounds.Left - area.Left) / (area.Width - bounds.Width) : 0;
            settings.WindowTop =
                area.Height > bounds.Height ? (bounds.Top - area.Top) / (area.Height - bounds.Height) : 0;
            try
            {
                settings.Save();
            }
            catch (Exception e)
            {
                StartupLog.Write("Window placement could not be saved: " + e.Message);
            }
        }
    }
}
