using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        static void DetailCheck(bool good, string message)
        {
            if (!good)
                throw new Exception(message);
        }

        static void RenderDetailFixture(Window target, int width, int height, string path)
        {
            var content = (FrameworkElement)target.Content;
            if (!content.Resources.MergedDictionaries.Contains(target.Resources))
                content.Resources.MergedDictionaries.Add(target.Resources);
            target.Content = null;
            content.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, target.Foreground);
            content.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, target.FontFamily);
            var panel = content as Panel;
            if (panel != null)
                panel.Background = target.Background;
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            if (path != null)
            {
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream = File.Create(path))
                    encoder.Save(stream);
            }
            target.Content = content;
        }

        static void DrainInventory(Task task, Window window)
        {
            var frame = new DispatcherFrame();
            task.ContinueWith(t => window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }

        void VerifyInventoryCycle()
        {
            int reads = 0;
            int ui = Thread.CurrentThread.ManagedThreadId;
            using (var release = new ManualResetEventSlim(false))
            {
                var pending = LoadSystemSpecs(
                    true,
                    () =>
                    {
                        Interlocked.Increment(ref reads);
                        if (Thread.CurrentThread.ManagedThreadId == ui)
                            throw new Exception("Inventory ran on the UI thread.");
                        if (!release.Wait(TimeSpan.FromSeconds(10)))
                            throw new Exception("Inventory fixture timed out.");
                        return new SystemSpecInventory { CpuModel = "Removed processor" };
                    }
                );
                LoadSystemSpecs(
                        false,
                        () =>
                        {
                            Interlocked.Increment(ref reads);
                            return new SystemSpecInventory();
                        }
                    )
                    .GetAwaiter()
                    .GetResult();
                bool handled = false;
                InventoryMessage(IntPtr.Zero, 0x219, new IntPtr(7), IntPtr.Zero, ref handled);
                release.Set();
                DrainInventory(pending, window);
                DetailCheck(
                    reads == 1 && systemSpecsInventory == null,
                    "Concurrent read duplicated work or published superseded inventory."
                );
            }
            var discrete = new GraphicsAdapterInfo
            {
                Name = "Discrete model with a long name",
                Luid = "0x00000001_0x00000123",
                DedicatedVideoBytes = 8000000000,
            };
            var live = new SystemSpecInventory
            {
                CpuModel = "Windows CPU model with a long name",
                ProcessorCount = 1,
                MemoryModel = "DIMM manufacturer and part number",
                ConfiguredRate = 5600,
                CanDoubleMemoryClock = true,
            };
            live.Adapters.Add(
                new GraphicsAdapterInfo { Name = "Integrated model", Luid = "0x00000000_0x00000123" }
            );
            live.Adapters.Add(discrete);
            live.DashboardAdapter = discrete;
            DrainInventory(LoadSystemSpecs(false, () => live), window);
            var current = new MonitorSnapshot
            {
                GpuName = "Integrated model",
                GpuTemperature = 90,
                GpuMemoryAllocated = 5000,
            };
            current.GpuAdapterLoads = new System.Collections.Generic.Dictionary<string, double>
            {
                { discrete.Luid, 0 },
            };
            current.Processes.Add(
                new ProcessUsage
                {
                    Name = "Integrated busy",
                    Id = 30,
                    Gpu = 95,
                    GpuEngines = new System.Collections.Generic.Dictionary<string, double>
                    {
                        { "luid_0x00000000_0x00000123_phys_0_eng_0_engtype_3D", 95 },
                    },
                }
            );
            current.Processes.Add(
                new ProcessUsage
                {
                    Name = "Discrete app",
                    Id = 31,
                    Gpu = 0,
                    GpuEngines = new System.Collections.Generic.Dictionary<string, double>
                    {
                        { "luid_0x00000001_0x00000123_phys_0_eng_0_engtype_3D", 0 },
                    },
                }
            );
            ApplyHardwareInventory(current);
            RenderMonitoring(current);
            DetailCheck(
                monitorText["GpuLeaderName"].Text == "Discrete app",
                "GPU card selected an app busy on another adapter."
            );
            DetailCheck(
                current.Gpu == 0 && !current.GpuTemperature.HasValue && !current.GpuMemoryAllocated.HasValue,
                "Stale or wrong-adapter telemetry reached the dashboard."
            );
            DetailCheck(
                monitorText["GpuName"].Text == discrete.Name
                    && monitorText["CpuName"].Text == live.CpuModel
                    && monitorText["MemoryModel"].Text == live.MemoryModel,
                "Monitoring missed cached hardware names."
            );
            DetailCheck(
                monitorRamSpeed.Text.Contains("5600") && monitorRamSpeed.Text.Contains("Configured"),
                "Configured memory speed is missing or presented as measured."
            );
            current = new MonitorSnapshot { GpuName = discrete.Name, GpuTemperature = 32 };
            current.Sensors.Add(
                new SensorReading
                {
                    Metric = SensorMetric.MemoryClock,
                    Unit = "MHz",
                    Value = 2900,
                }
            );
            ApplyHardwareInventory(current);
            DetailCheck(
                current.GpuTemperature == 32 && current.MemoryDataRate == 5800 && !current.Gpu.HasValue,
                "Matched sensor lost, stale GPU load, or incorrect live DDR rate."
            );

            current.Processes.Add(
                new ProcessUsage
                {
                    Name = "emberrgb.network",
                    Id = 32,
                    CpuKnown = true,
                    Cpu = 8,
                }
            );
            current.Apps = AppUsageGroups.Group(current.Processes);
            RenderMonitoring(current);
            DetailCheck(
                Object.ReferenceEquals(current.Apps[0], processRows[0].Root.Tag),
                "Process table recomputed a group that had already been published."
            );
            DetailCheck(
                monitorText["GpuLeaderName"].Text == "App GPU usage unavailable",
                "Absent GPU counters left the card in a perpetual loading state."
            );
            var next = new MonitorSnapshot { Processes = current.Processes, Apps = current.Apps };
            monitorNetwork.Ready = true;
            RenderMonitoring(next);
            DetailCheck(
                renderedLeaderNetworkReady,
                "Leader cache did not respond to a network state change."
            );
            monitorNetwork.Ready = false;
            live.Adapters.Add(
                new GraphicsAdapterInfo { Name = discrete.Name, Luid = "0x00000000_0x00007654" }
            );
            var sameModel = new MonitorSnapshot { GpuName = discrete.Name, GpuTemperature = 39 };
            sameModel.Sensors.Add(
                new SensorReading
                {
                    Metric = SensorMetric.GpuTemperature,
                    Provider = WddmSensorSource.Provider,
                    Device = discrete.Luid,
                    Unit = "°C",
                    Value = 39,
                }
            );
            ApplyHardwareInventory(sameModel);
            DetailCheck(
                sameModel.GpuTemperature == 39,
                "LUID-verified WDDM reading lost on identical adapter names."
            );
            sameModel.GpuFan = 0;
            sameModel.GpuFanSource = "ASUS firmware · chassis GPU fan tachometer";
            sameModel.GpuFanIsChassis = true;
            sameModel.Sensors[0].Device = live.Adapters.Last().Luid;
            ApplyHardwareInventory(sameModel);
            DetailCheck(
                !sameModel.GpuTemperature.HasValue,
                "Wrong physical adapter contributed WDDM telemetry."
            );
            DetailCheck(
                sameModel.GpuFan == 0 && sameModel.GpuFanSource.Contains("chassis"),
                "Adapter mismatch removed a verified stopped chassis fan."
            );
            sameModel.GpuFanIsChassis = false;
            ApplyHardwareInventory(sameModel);
            DetailCheck(
                !sameModel.GpuFan.HasValue && sameModel.GpuFanSource == null,
                "Wrong-adapter tachometer survived identity filtering."
            );
        }

        public static void VerifyDetails(string directory)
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
            var hardware = new HardwareDiagnostics(app, false);
            var sizingFixture = new MonitorSnapshot { CpuName = "Fixture processor", PsuPowerOut = 0 };
            hardware.Render(sizingFixture, new SystemSpecInventory { BoardModel = "Fixture mainboard" }, app.settings);
            hardware.Body.Measure(new Size(650, Double.PositiveInfinity));
            DetailCheck(hardware.Body.DesiredSize.Width <= 650 && hardware.Body.DesiredSize.Height > 0,
                "Detected hardware should fit a compact window and accept a stopped device reading.");
            hardware.Clear();
            var fixture = new MonitorSnapshot
            {
                Cpu = 12,
                Gpu = 9,
                CpuTemperature = 36,
                GpuTemperature = 28,
                CpuClock = 5300,
                CpuAverageClock = 3000,
                CpuClockLabel = "Fastest P-core",
                GpuClock = 750,
                CpuFan = 978,
                CpuPower = 31,
                GpuPower = 29,
                PsuPowerOut = 158,
                PsuPowerIn = 177,
                PsuPowerInEstimated = true,
                PsuName = "Corsair RM1000i",
                CoolantTemperature = 25,
                CoolantSource = "ASUS · Water In T Sensor",
                MemoryTotal = 32UL * 1024 * 1024 * 1024,
                MemoryAvailable = 16UL * 1024 * 1024 * 1024,
                Download = 17408,
                Upload = 2048,
                CpuName = "Fixture processor",
                GpuName = "Fixture graphics",
                SensorStatus = "Fixture",
            };
            fixture.Disks.Add(
                new DiskUsage
                {
                    Name = "C:\\",
                    Total = 1000000,
                    Free = 400000,
                }
            );
            fixture.Processes.Add(
                new ProcessUsage
                {
                    Name = "Fixture",
                    Id = 1,
                    Cpu = 2,
                    CpuKnown = true,
                    Memory = 4 * 1024 * 1024,
                    Gpu = 1,
                }
            );
            app.monitorLast = fixture;
            for (int i = 0; i < 150; i++)
                app.PublishMonitoringDetails(fixture);
            DetailCheck(
                app.detailHistories["Cpu"].Points.Count() == MetricHistory.Capacity,
                "Metric history must remain bounded"
            );
            fixture.Gpu = null;
            app.PublishMonitoringDetails(fixture);
            DetailCheck(
                !app.detailHistories["Gpu"].Points.Last().Value.HasValue,
                "Missing sensor data must leave a graph gap"
            );
            fixture.Gpu = 9;
            foreach (var pair in app.detailHistories)
            {
                pair.Value.Clear();
                for (int i = 0; i < 120; i++)
                    pair.Value.Add(
                        DateTime.UtcNow.AddSeconds(i - 120),
                        Math.Max(
                            0,
                            (app.DetailReading(pair.Key, fixture) ?? 0) * (1 + Math.Sin(i / 9.0) * 0.08)
                        )
                    );
            }
            foreach (string key in new[] { "Cpu", "Gpu", "Memory", "Network", "Storage", "Power", "Coolant" })
            {
                app.MonitoringPage();
                app.OpenDetailPage(key, null);
                DetailCheck(
                    app.monitoringDetailPage != null
                        && !app.window.IsVisible
                        && Application.Current.Windows.Count == 1,
                    "Details must stay in the one existing window"
                );
                if (key == "Gpu")
                    DetailCheck(
                        app.detailMetrics.Last().Root.Visibility == Visibility.Collapsed,
                        "Unassigned GPU fan card must disappear"
                    );
                if (key == "Power")
                    DetailCheck(
                        app.monitoringDetailNotes.Text.Contains("estimate"),
                        "Estimated PSU input must be explicit"
                    );
                RenderDetailFixture(
                    app.window,
                    720,
                    480,
                    directory == null
                        ? null
                        : Path.Combine(directory, "detail-" + key.ToLowerInvariant() + "-compact.png")
                );
                app.CloseMonitoringDetails();
            }
            app.MonitoringPage();
            app.OpenDetailPage("Cpu", null);
            RenderDetailFixture(
                app.window,
                960,
                640,
                directory == null ? null : Path.Combine(directory, "detail-cpu-wide.png")
            );
            DetailCheck(
                app.detailMetrics[0].Root.ActualWidth < 460 && app.detailMetrics[0].Root.ActualWidth > 300,
                "Wide details must use two columns"
            );
            app.ReturnFromMonitoringDetails();
            DetailCheck(
                app.monitoringDetailPage == null && app.monitoringPage.Visibility == Visibility.Visible,
                "Back must restore the dashboard"
            );
            app.PauseMonitoringDetails();
            DetailCheck(
                !app.detailHistories["Cpu"].Points.Last().Value.HasValue,
                "Pause must insert a graph gap"
            );
            var selected = new AppUsage
            {
                Name = "Fixture",
                ProcessIds = new[] { 1 },
                Memory = 4 * 1024 * 1024,
            };
            app.MonitoringPage();
            app.OpenDetailPage("Process", selected);
            app.PublishMonitoringDetails(fixture);
            DetailCheck(
                app.processCpuHistory.Points.Last().Value == 2,
                "Process detail lost selected PID metrics"
            );
            fixture.Processes[0].Name = "Different process";
            app.PublishMonitoringDetails(fixture);
            DetailCheck(
                !app.processCpuHistory.Points.Last().Value.HasValue,
                "Reused PID with another name must not become the selected app"
            );
            DetailCheck(
                app.monitoringDetailSummary.Text.Contains("exited"),
                "Exited process needs a clear state"
            );
            RenderDetailFixture(
                app.window,
                960,
                640,
                directory == null ? null : Path.Combine(directory, "detail-process.png")
            );
            app.CloseMonitoringDetails();
            app.VerifyInventoryCycle();
            app.systemSpecsInventory = new SystemSpecInventory { ReadAt = DateTime.Now };
            foreach (
                string category in new[]
                {
                    "Processor",
                    "Graphics",
                    "Motherboard",
                    "Firmware",
                    "Memory",
                    "Physical storage",
                    "Volumes",
                    "Audio",
                    "Windows",
                    "Network",
                }
            )
            {
                var item = new SystemSpecItem { Category = category, Name = category + " fixture hardware" };
                item.Add(
                    "Useful property with a long label",
                    "A useful verified value that should wrap in a narrow window"
                );
                app.systemSpecsInventory.Items.Add(item);
            }
            var cached = app.systemSpecsInventory;
            app.SystemSpecsPage();
            DetailCheck(
                Object.ReferenceEquals(cached, app.systemSpecsInventory) && !app.systemSpecsLoading,
                "Reopening cached specs must not query hardware"
            );
            app.UpdateShellLayout(720, 480);
            RenderDetailFixture(
                app.window,
                720,
                480,
                directory == null ? null : Path.Combine(directory, "system-specs-compact.png")
            );
            DetailCheck(
                app.systemSpecsPage.Visibility == Visibility.Visible
                    && app.monitoringPage.Visibility == Visibility.Collapsed,
                "Specs and Monitoring must not overlap"
            );
            app.MonitoringPage();
            DetailCheck(
                app.systemSpecsPage.Visibility == Visibility.Collapsed,
                "Monitoring navigation must hide specs"
            );
            DetailCheck(
                !app.monitorTimer.IsEnabled && !app.window.IsVisible,
                "Fixture must not show windows or start polling"
            );
            app.window.Close();
        }
    }
}

static class MonitoringDetailsTests
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var history = new MetricHistory();
            history.Add(DateTime.UtcNow, Double.NaN);
            if (history.Points.Single().Value.HasValue)
                throw new Exception("Invalid graph sample was accepted");
            if (SystemSpecInventory.Size("0", true) != "0 GiB")
                throw new Exception("Full volume free space must show zero");
            if (SystemSpecInventory.Size("34359738368") != "32 GiB")
                throw new Exception("Inventory capacity conversion failed");
            if (args.Contains("--live-inventory"))
            {
                var inventory = SystemSpecInventory.Read();
                if (
                    !inventory.Items.Any(i => i.Category == "Processor")
                    || !inventory.Items.Any(i => i.Category == "Memory")
                )
                    throw new Exception("Windows inventory omitted processor or memory");
                Console.WriteLine(
                    "Read-only Windows inventory: "
                        + inventory.Items.Count
                        + " items; "
                        + inventory.Unavailable.Count
                        + " unavailable categories"
                );
            }
            string directory = args.FirstOrDefault(a => !a.StartsWith("--"));
            if (directory != null)
                Directory.CreateDirectory(directory);
            var timeline = new MetricHistory();
            var stamp = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
            timeline.Add(stamp, 20);
            timeline.Add(stamp.AddSeconds(1), 25);
            timeline.Add(stamp.AddSeconds(2), null);
            if (timeline.SampleAtFraction(0.5).Value != 25 || timeline.SampleAtFraction(1).Value.HasValue)
                throw new Exception("Hover did not select the actual timeline sample/gap");
            var graph = new MetricHistoryGraph { History = timeline, Format = v => v.ToString("0") + " °C" };
            graph.InspectAtFraction(0.5, false);
            if (
                !graph.InspectionText.Contains("25 °C")
                || !graph.InspectionText.Contains(stamp.AddSeconds(1).ToLocalTime().ToString("HH:mm:ss"))
            )
                throw new Exception("Graph inspection lost units or timestamp");
            timeline.Add(stamp.AddSeconds(60), 30);
            if (timeline.SampleAtFraction(0.5).Value.HasValue)
                throw new Exception("Hover invented values across a pause");
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.VerifyDetails(directory);
            application.Shutdown();
            Console.WriteLine(
                "PASS: bounded history, sensor gaps, all detail layouts, PID/name isolation, hidden GPU fan, estimated power labels and cached compact specs; no windows shown or UAC requested."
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
