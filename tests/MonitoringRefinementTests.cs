using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        public static void VerifyRefinements(string output)
        {
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureShell();
            app.MonitoringPage();
            var sample = new MonitorSnapshot
            {
                Cpu = 13,
                Gpu = 9,
                CpuPower = 52,
                GpuPower = 31,
                CpuClockLabel = "Fastest P-core",
                CpuName = "Intel Core i7-13700K",
                GpuName = "NVIDIA GeForce RTX 4080",
                CpuTemperature = 42,
                CpuClock = 5300,
                CpuEClock = 4100,
                CpuFan = 981,
                GpuTemperature = 28,
                GpuHotspot = 36,
                GpuClock = 750,
                GpuMemoryClock = 625,
                MemoryTotal = 32UL * 1024 * 1024 * 1024,
                MemoryAvailable = 16UL * 1024 * 1024 * 1024,
                MemoryDataRate = 6800,
                MemoryDataRateSource = "Verified DDR clock",
                GpuMemoryAllocated = 4.6 * 1073741824,
                GpuMemoryTotal = 16.0 * 1073741824,
                Download = 74 * 1024,
                Upload = 13 * 1024,
                PsuPowerOut = 114,
                CoolantTemperature = 24,
            };
            sample.Links.Add(
                new MonitorLink
                {
                    Name = "Ethernet",
                    Type = "Ethernet",
                    BitsPerSecond = 2500000000,
                }
            );
            for (int i = 0; i < 4; i++)
                sample.Processes.Add(
                    new ProcessUsage
                    {
                        Id = 10 + i,
                        Name = new[] { "Firefox", "Discord", "Steam", "EmberRGB" }[i],
                        Cpu = new[] { 3.5, 1.8, 0.9, 0.2 }[i],
                        CpuKnown = true,
                        Gpu = new[] { 2.1, 0.6, 0.1, 0.2 }[i],
                        Memory = new[] { 1512L, 413L, 325L, 62L }[i] * 1048576,
                    }
                );
            foreach (string name in new[] { "C:\\", "D:\\", "E:\\" })
                sample.Disks.Add(
                    new DiskUsage
                    {
                        Name = name,
                        Total = 2L * 1024 * 1024 * 1024 * 1024,
                        Free = new[] { 640L, 1120L, 380L }[sample.Disks.Count] * 1073741824,
                    }
                );
            app.RenderMonitoring(sample);
            if (app.slotTrends.Any(graph => graph == null || graph.Visibility != Visibility.Visible))
                throw new Exception("Available dashboard metrics must show their history");
            var oldPower = sample.PsuPowerOut;
            sample.PsuPowerOut = oldPower + 12;
            app.RenderMonitoring(sample);
            if (app.slotTrends[0].History.Points.Count() < 2)
                throw new Exception("Metric sparkline must retain prior samples");
            sample.PsuPowerOut = oldPower;
            app.RenderMonitoring(sample);
            if (
                !app.monitorRamSpeed.Text.Contains("6800")
                || app.monitorRamSpeed.Visibility != Visibility.Visible
                || !app.monitorVram.Text.Contains("VRAM")
                || app.monitorVram.Visibility != Visibility.Visible
            )
                throw new Exception("Available speed/VRAM details were lost.");
            if (!app.monitorNetworkNote.Text.Contains("2,5") && !app.monitorNetworkNote.Text.Contains("2.5"))
                throw new Exception("Link rate missing.");
            if (!app.driveRows.All(r => r.Free.Text.Contains("free")))
                throw new Exception("Free storage label missing.");
            var root = (FrameworkElement)app.window.Content;
            ((Grid)root).Background = app.window.Background;
            root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, app.window.Foreground);
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, app.window.FontFamily);
            app.window.Content = null;
            root.Resources.MergedDictionaries.Add(app.window.Resources);
            foreach (var size in new[] { new Size(960, 640), new Size(1240, 800), new Size(720, 480) })
            {
                app.UpdateShellLayout(size.Width, size.Height);
                root.Measure(size);
                root.Arrange(new Rect(new Point(), size));
                root.UpdateLayout();
                root.UpdateLayout();
                if (size.Width == 960)
                {
                    double bottom = app.processRows[3]
                        .Root.TransformToAncestor(root)
                        .TransformBounds(new Rect(app.processRows[3].Root.RenderSize))
                        .Bottom;
                    if (bottom > size.Height - 8)
                        throw new Exception(
                            "New details pushed four app rows out of compact dashboard: " + bottom
                        );
                }
                if (size.Width == 960)
                {
                    var appCard = (FrameworkElement)
                        ((FrameworkElement)app.monitorProcessScroller.Parent).Parent;
                    double cardBottom = appCard
                        .TransformToAncestor(root)
                        .TransformBounds(new Rect(appCard.RenderSize))
                        .Bottom;
                    if (cardBottom > size.Height - 12)
                        throw new Exception("Top apps card is clipped at compact size: " + cardBottom);
                }
                if (output != null)
                {
                    var bitmap = new RenderTargetBitmap(
                        (int)size.Width,
                        (int)size.Height,
                        96,
                        96,
                        PixelFormats.Pbgra32
                    );
                    bitmap.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(output, "monitoring-" + size.Width + ".png")))
                        png.Save(file);
                }
            }
            sample.Cpu = sample.Gpu = 100;
            sample.MemoryAvailable = 0;
            sample.CpuPower = 300;
            sample.GpuPower = 450;
            sample.CpuName = "Intel Core i7-13700K with a deliberately long processor label";
            sample.GpuName = "NVIDIA GeForce RTX 4080 with a deliberately long adapter label";
            app.RenderMonitoring(sample);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.ClearType);
            root.UseLayoutRounding = true;
            root.SnapsToDevicePixels = true;
            foreach (bool expanded in new[] { false, true })
            foreach (
                var size in new[]
                {
                    new Size(720, 480),
                    new Size(769, 520),
                    new Size(900, 600),
                    new Size(960, 640),
                    new Size(1014, 640),
                    new Size(1079, 739),
                    new Size(1080, 740),
                    new Size(1100, 740),
                    new Size(1240, 800),
                    new Size(1600, 900),
                    new Size(2560, 1440),
                }
            )
            {
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(size.Width, size.Height);
                root.Measure(size);
                root.Arrange(new Rect(new Point(), size));
                root.UpdateLayout();
                root.UpdateLayout();
                if (
                    app.monitorProcessScroller.ViewportHeight + 1
                    < ((FrameworkElement)app.monitorProcessScroller.Content).DesiredSize.Height
                )
                    throw new Exception("Process viewport clips the last row at " + size);
                foreach (string metric in new[] { "Cpu", "Gpu", "Memory" })
                {
                    var host = app.monitorGaugeHosts[metric];
                    var text = app.monitorText[metric];
                    var bounds = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
                    if (bounds.Left < 13 || bounds.Right > host.ActualWidth - 13)
                        throw new Exception("100% gauge text clips: " + metric + " at " + size);
                    int expectedSize = metric == "Memory" ? 21 : size.Height < 740 ? 26 : 29;
                    if (text.FontSize != expectedSize)
                        throw new Exception("Gauge typography must follow the configured dashboard density");
                }
                foreach (var processor in app.monitorProcessorRows.Values)
                {
                    var stats = (StackPanel)processor.Children[1];
                    foreach (var line in stats.Children.OfType<Grid>())
                    {
                        var label = (TextBlock)line.Children[0];
                        var value = (TextBlock)line.Children[1];
                        var left = label
                            .TransformToAncestor(line)
                            .TransformBounds(new Rect(label.RenderSize));
                        var right = value
                            .TransformToAncestor(line)
                            .TransformBounds(new Rect(value.RenderSize));
                        if (left.Right > right.Left + 0.5 || right.Right > line.ActualWidth + 0.5)
                            throw new Exception("Sensor label and value overlap at " + size);
                    }
                }
                if (Grid.GetRow(app.monitorCpuCard) == Grid.GetRow(app.monitorGpuCard))
                {
                    double cpuTop =
                            app.monitorGaugeHosts["Cpu"].TransformToAncestor(root).Transform(new Point()).Y,
                        gpuTop =
                            app.monitorGaugeHosts["Gpu"].TransformToAncestor(root).Transform(new Point()).Y;
                    if (Math.Abs(cpuTop - gpuTop) > 1)
                        throw new Exception("CPU and GPU gauges are not aligned at " + size);
                }
                if (output != null && (size.Width == 1014 || size.Width == 1100 || size.Width == 720))
                {
                    var bitmap = new RenderTargetBitmap(
                        (int)size.Width,
                        (int)size.Height,
                        96,
                        96,
                        PixelFormats.Pbgra32
                    );
                    bitmap.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (
                        var file = File.Create(
                            Path.Combine(
                                output,
                                "responsive-"
                                    + size.Width
                                    + "-"
                                    + (expanded ? "expanded" : "compact")
                                    + ".png"
                            )
                        )
                    )
                        png.Save(file);
                }
            }
            app.VerifyLayoutSwitch(root, sample, output);
            app.VerifyDashboardArrangement(root, sample, output);
            sample.Links.Clear();
            sample.Links.Add(
                new MonitorLink
                {
                    Type = "Wi-Fi",
                    Name = "Wireless",
                    BitsPerSecond = 1200000000,
                    WifiBand = "6 GHz",
                    WifiSignalQuality = 76,
                }
            );
            app.RenderMonitoring(sample);
            if (app.monitorLinkIcon.Kind != NetworkLinkKind.Wifi
                || !app.monitorNetworkNote.Text.Contains("6 GHz")
                || !app.monitorNetworkNote.ToolTip.ToString().Contains("76% signal quality"))
                throw new Exception("Wireless card lost its band, signal quality or icon.");
            sample.Links.Add(
                new MonitorLink
                {
                    Type = "Ethernet",
                    Name = "Wired",
                    BitsPerSecond = 2500000000,
                }
            );
            app.RenderMonitoring(sample);
            if (app.monitorLinkIcon.Kind != NetworkLinkKind.Mixed)
                throw new Exception("Multiple link types are misrepresented");
            if (App.HelperNeedsUpdate("0.13.1.0") || !App.HelperNeedsUpdate("0.13.0.0"))
                throw new Exception("UI-only update should not require a compatible helper reinstall");
            sample.MemoryDataRate = null;
            sample.GpuMemoryAllocated = null;
            sample.GpuMemoryTotal = null;
            sample.Links.Clear();
            app.RenderMonitoring(sample);
            if (
                app.monitorRamSpeed.Visibility != Visibility.Collapsed
                || app.monitorVram.Visibility != Visibility.Collapsed
                || !app.monitorNetworkNote.Text.StartsWith("No active")
            )
                throw new Exception("Missing readings left stale optional values.");
            var sampler = new MonitoringSampler();
            var live = sampler.Read();
            sampler.Dispose();
            Console.WriteLine(
                "Actual read-only: RAM="
                    + live.MemoryDataRate
                    + " MT/s ("
                    + live.MemoryDataRateSource
                    + "); VRAM="
                    + live.GpuMemoryAllocated
                    + " / "
                    + live.GpuMemoryTotal
                    + " bytes; "
                    + LinkCaption(live.Links)
            );
            app.window.Close();
        }

        void VerifyDashboardArrangement(FrameworkElement root, MonitorSnapshot sample, string output)
        {
            settings.DashboardGpuFirst = true;
            settings.MonitoringLayout = "Classic";
            if (DashboardCardOrder(null)[0] != "Gpu")
                throw new Exception("Legacy GPU-first preference was lost");
            settings.DashboardLayouts = new System.Collections.Generic.Dictionary<string, DashboardLayoutPreference>
            {
                { HaloDesign, new DashboardLayoutPreference { Cards = new[] { "Apps", "Gpu", "Memory", "Cpu" }, Density = "Compact" } },
                { FolioDesign, new DashboardLayoutPreference { Cards = new[] { "Memory", "Apps", "Storage", "Memory", "unknown" }, Density = "Comfortable" } },
                { TraceDesign, new DashboardLayoutPreference { Cards = new[] { "Network", "Trace", "Apps", "Gpu" }, Density = "Automatic" } },
            };
            var serializer = new DataContractJsonSerializer(typeof(Settings));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, settings);
                stream.Position = 0;
                settings = (Settings)serializer.ReadObject(stream);
            }
            foreach (string design in new[] { HaloDesign, FolioDesign, TraceDesign })
            {
                settings.MonitoringLayout = design;
                foreach (var size in new[] { new Size(720, 480), new Size(960, 640), new Size(1240, 800) })
                {
                    shellLayout = -1;
                    UpdateShellLayout(size.Width, size.Height);
                    RenderMonitoring(sample);
                    root.Measure(size);
                    root.Arrange(new Rect(new Point(), size));
                    root.UpdateLayout();
                    var active = dashboardCards.Children.Cast<Border>().ToArray();
                    var order = active.Select(view => dashboardCardSlots.Single(card => card.View == view).Key).ToArray();
                    string first = design == HaloDesign ? "Apps" : design == FolioDesign ? "Memory" : "Network";
                    bool dense = design == HaloDesign || (design == TraceDesign && size.Height < 740);
                    if (order[0] != first || order.Length != (design == TraceDesign ? 7 : 8)
                        || order.Distinct().Count() != order.Length || monitorDense != dense)
                        throw new Exception("Saved dashboard layout was not restored for " + design + " at " + size);
                    if (active.Any(card => card.ActualWidth <= 0 || card.ActualWidth > dashboardCards.ActualWidth + 1))
                        throw new Exception("Dashboard card does not fit for " + design + " at " + size);
                    double priorTop = -1;
                    double priorLeft = -1;
                    foreach (var card in active)
                    {
                        var position = card.TranslatePoint(new Point(), dashboardCards);
                        if (position.Y < priorTop - 1 || (Math.Abs(position.Y - priorTop) < 1 && position.X <= priorLeft))
                            throw new Exception("Dashboard cards are out of visual order for " + design + " at " + size);
                        priorTop = position.Y;
                        priorLeft = position.X;
                    }
                    if (design == TraceDesign && (tracePanel.Parent != dashboardCards
                        || traceModes.Parent != traceScope
                        || Math.Abs(tracePanel.ActualWidth - dashboardCards.ActualWidth) > 1
                        || monitorCpuCard.Parent != monitorProcessorGrid))
                        throw new Exception("Trace did not keep its shared chart and processor summaries together");
                    if (output != null)
                    {
                        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(root);
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(bitmap));
                        using (var file = File.Create(Path.Combine(output, "dashboard-" + design + "-" + size.Width + ".png")))
                            png.Save(file);
                    }
                }
                OpenDashboardEditor();
                if (dashboardEditor == null)
                    throw new Exception("Dashboard layout editor failed to open");
                var editor = (StackPanel)dashboardEditor.Child;
                var densityPicker = (ComboBox)((Grid)editor.Children[0]).Children[1];
                var editorRows = (StackPanel)editor.Children[1];
                var firstRow = (Grid)editorRows.Children[0];
                var name = ((TextBlock)firstRow.Children[0]).Text;
                var down = (Button)((StackPanel)firstRow.Children[1]).Children[1];
                down.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((TextBlock)((Grid)editorRows.Children[1]).Children[0]).Text != name)
                    throw new Exception("Dashboard move action did not update the draft order");
                var reset = (Button)((Grid)editor.Children[2]).Children[0];
                reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (densityPicker.SelectedIndex != 0
                    || ((TextBlock)((Grid)editorRows.Children[0]).Children[0]).Text == name)
                    throw new Exception("Restore defaults did not reset the dashboard draft");
                if (DashboardPreference.Cards[0] != (design == HaloDesign ? "Apps" : design == FolioDesign ? "Memory" : "Network"))
                    throw new Exception("Dashboard draft changed preferences before Save");
                CloseDashboardEditor(false);

                var previous = DashboardPreference;
                var before = dashboardCards.Children.Cast<Border>().ToArray();
                double compactHeight = 0;
                foreach (string density in new[] { "Compact", "Comfortable" })
                {
                    settings.DashboardLayouts[design] = new DashboardLayoutPreference { Cards = previous.Cards, Density = density };
                    ApplyMonitorDensity(DashboardUsesCompactDensity);
                    root.UpdateLayout();
                    if (!dashboardCards.Children.Cast<Border>().SequenceEqual(before))
                        throw new Exception("Changing density rebuilt or moved the cards for " + design);
                    if (density == "Compact")
                        compactHeight = dashboardCards.ActualHeight;
                    else if (dashboardCards.ActualHeight <= compactHeight)
                        throw new Exception("Comfortable density did not add breathing room for " + design);
                }
                settings.DashboardLayouts[design] = previous;
            }
            settings.DashboardLayouts = null;
            settings.DashboardGpuFirst = false;
            settings.MonitoringLayout = "Classic";
            shellLayout = -1;
            UpdateShellLayout(960, 640);
            if (dashboardCards.Children.Count != 0 || monitorCpuCard.Parent != monitorProcessorGrid
                || tracePanel.Parent != dashboardRoot || traceModes.Parent != dashboardHeadingLeft
                || monitorStorageCard.Parent != monitorMiddleGrid
                || monitorEnvironment.Visibility != Visibility.Visible || !monitorDense)
                throw new Exception("Restoring defaults did not reinstate the original dashboard");
        }

        void VerifyLayoutSwitch(FrameworkElement root, MonitorSnapshot sample, string output)
        {
            string[] keys =
            {
                "CpuClock",
                "CpuEClock",
                "CpuFan",
                "GpuHotspot",
                "GpuMemoryClock",
                "SystemPower",
                "Coolant",
                "Download",
                "Upload",
            };
            var values = keys.Select(key => monitorText[key].Text).ToArray();
            settings.MonitoringLayout = "Editorial";
            var serializer = new DataContractJsonSerializer(typeof(Settings));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, settings);
                stream.Position = 0;
                if (((Settings)serializer.ReadObject(stream)).MonitoringLayout != "Editorial")
                    throw new Exception("Editorial choice was not saved in settings");
            }
            foreach (var size in new[] { new Size(720, 480), new Size(960, 640), new Size(1240, 800) })
            {
                shellLayout = -1;
                UpdateShellLayout(size.Width, size.Height);
                RenderMonitoring(sample);
                root.Measure(size);
                root.Arrange(new Rect(new Point(), size));
                root.UpdateLayout();
                root.UpdateLayout();
                if (
                    editorialMonitoringHeading.Visibility != Visibility.Visible
                    || monitorMeters["Gpu"].Visibility != Visibility.Collapsed
                    || editorialLoadGraphs["Gpu"].Visibility != Visibility.Visible
                    || editorialLoadGraphs["Gpu"].History == null
                )
                    throw new Exception("Editorial layout did not show its heading and load history");
                if (
                    processorPanel.BorderThickness.Top != 1
                    || secondaryPanel.BorderThickness.Top != 1
                    || monitorAppsCard.Background != Brushes.Transparent
                    || monitorProcessorGrid.ColumnDefinitions[1].Width.Value != 1
                    || editorialVramRow.Visibility != Visibility.Visible
                    || monitorVram.Visibility != Visibility.Collapsed
                )
                    throw new Exception("Editorial panel grouping or aligned VRAM row is missing");
                if (
                    !keys.Select(key => monitorText[key].Text).SequenceEqual(values)
                    || keys.Any(key => monitorText[key].Visibility != Visibility.Visible)
                    || driveRows.Count != 3
                    || processRows.Count != 4
                    || monitorSortButtons.Count != 5
                )
                    throw new Exception("Layout switch lost a dashboard reading or process column");
                foreach (string key in new[] { "Cpu", "Gpu", "Memory" })
                {
                    var text = monitorText[key];
                    text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    if (text.DesiredSize.Width > monitorGaugeLabels[key].ActualWidth)
                        throw new Exception("Editorial load value is clipped at " + size);
                }
                if (output != null)
                {
                    var bitmap = new RenderTargetBitmap(
                        (int)size.Width,
                        (int)size.Height,
                        96,
                        96,
                        PixelFormats.Pbgra32
                    );
                    bitmap.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(output, "editorial-" + size.Width + ".png")))
                        png.Save(file);
                }
            }
            settings.MonitoringLayout = "Classic";
            shellLayout = -1;
            UpdateShellLayout(1240, 800);
            if (
                editorialMonitoringHeading.Visibility != Visibility.Visible
                || monitorMeters["Gpu"].Visibility != Visibility.Visible
                || !monitorMeters["Gpu"].ShowTicks
                || monitorMeters["CpuClock"].Visibility != Visibility.Visible
                || editorialLoadGraphs["Gpu"].Visibility != Visibility.Collapsed
                || monitorCpuCard.CornerRadius.TopLeft != 14
                || processorPanel.BorderThickness.Top != 0
                || monitorProcessorGrid.ColumnDefinitions[1].Width.Value != 14
            )
                throw new Exception("Switching back from Folio did not restore Halo styling for a legacy Classic setting");
        }
    }
}

class MonitoringRefinementTests
{
    static void CheckWifiBand()
    {
        const int linkSize = 272;
        var block = new byte[24 + 3 * linkSize];
        BitConverter.GetBytes(76u).CopyTo(block, 4);
        BitConverter.GetBytes(3u).CopyTo(block, 20);
        BitConverter.GetBytes(2412000u).CopyTo(block, 28);
        BitConverter.GetBytes(5745000u).CopyTo(block, 28 + linkSize);
        BitConverter.GetBytes(6115000u).CopyTo(block, 28 + 2 * linkSize);
        var info = WifiLinkReader.Decode(block);
        if (info == null || info.Band != "2.4 + 5 + 6 GHz" || info.SignalQuality != 76)
            throw new Exception("Wi-Fi band labels must follow the actual multi-link frequencies.");
        if (WifiLinkReader.Decode(block.Take(block.Length - 1).ToArray()) != null)
            throw new Exception("A truncated WLAN response produced a band.");
        BitConverter.GetBytes(1u).CopyTo(block, 20);
        BitConverter.GetBytes(0u).CopyTo(block, 28);
        if (WifiLinkReader.Decode(block).Band != null)
            throw new Exception("Unknown frequency must not be assigned a band.");
        foreach (var pair in new[] {
            Tuple.Create(2412000u, "2.4 GHz"), Tuple.Create(5180u, "5 GHz"), Tuple.Create(5935000u, "6 GHz"),
        })
        {
            BitConverter.GetBytes(pair.Item1).CopyTo(block, 28);
            var single = WifiLinkReader.Decode(block);
            if (single.Band != pair.Item2)
                throw new Exception("Wi-Fi band boundary failed.");
        }
        var link = new MonitorLink { Name = "Wi-Fi", Type = "Wi-Fi", BitsPerSecond = 216000000,
            WifiBand = "5 GHz", WifiSignalQuality = 76 };
        if (App.LinkCaption(new[] { link }) != "Wi-Fi · 5 GHz · 216 Mbps link"
            || !App.DescribeLink(link, true).EndsWith("76% signal quality")
            || !App.LinkCaption(new[] { link, new MonitorLink { Type = "Ethernet" } }).Contains("5 GHz"))
            throw new Exception("The Wi-Fi card lost its band, speed or mixed-link label.");
        link.WifiBand = null;
        if (App.LinkCaption(new[] { link }) != "Wi-Fi · 216 Mbps link")
            throw new Exception("The plain link caption must survive a missing channel.");

        int calls = 0;
        var reader = new WifiLinkReader(_ => ++calls == 1 ? info : null);
        string adapter = Guid.NewGuid().ToString();
        if (reader.Read(adapter, 0) != info || reader.Read(adapter, 1) != info || calls != 1
            || reader.Read(adapter, 8) != null || reader.Read(adapter, 9) != null || calls != 2)
            throw new Exception("WLAN refresh must be throttled and clear on failure.");
        reader.RetainActive(new System.Collections.Generic.HashSet<string>());
        reader.Read(adapter, 10);
        if (calls != 3)
            throw new Exception("A disconnected adapter must not retain an old band or retry delay.");
        Console.WriteLine("PASS: Wi-Fi bands, multi-link telemetry, signal quality, truncated data and reconnect.");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var sample = new MonitorSnapshot();
            sample.Sensors.Add(
                new SensorReading
                {
                    Sensor = "GPU [#0]: Test",
                    Label = "GPU Memory Allocated",
                    Unit = "MB",
                    Value = 1024,
                }
            );
            sample.Sensors.Add(
                new SensorReading
                {
                    Sensor = "GPU [#0]: Test",
                    Label = "GPU Memory Available",
                    Unit = "MB",
                    Value = 15360,
                }
            );
            MonitoringSampler.FillSensors(sample, null, null);
            if (sample.GpuMemoryAllocated != 1073741824 || sample.GpuMemoryTotal != 17179869184)
                throw new Exception("VRAM conversion failed.");
            sample.Sensors.Clear();
            MonitoringSampler.FillSensors(sample, null, null);
            if (sample.GpuMemoryAllocated.HasValue || sample.GpuMemoryTotal.HasValue)
                throw new Exception("Stale VRAM survived a missing source.");
            if (
                App.LinkCaption(new[] { new MonitorLink(), new MonitorLink() })
                != "2 active links · combined traffic"
            )
                throw new Exception("Multiple adapter totals imply one link.");
            CheckWifiBand();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.VerifyRefinements(args.Length > 0 ? args[0] : null);
            app.Shutdown();
            Console.WriteLine(
                "PASS: optional readings, units, aggregate link labels, compact four-row layout and live read-only sources."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
