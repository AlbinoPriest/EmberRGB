using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        public static void VerifyLiveDashboard(
            string directory,
            bool libreCatalog = false,
            bool sharedPsu = false,
            bool boardSensors = false,
            int boardTrialSamples = 0
        )
        {
            Directory.CreateDirectory(directory);
            var app = new App { settings = new Settings() };
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.InitializeAppearance();
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureShell();
            app.ConfigureAppearance();
            app.MonitoringPage();

            // Exercise the same async inventory reader and source selection used by the dashboard.
            // Pump the STA while the Windows worker runs so publication reaches the real dispatcher.
            var load = app.LoadSystemSpecs(false);
            var frame = new DispatcherFrame();
            load.ContinueWith(t =>
                app.window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false))
            );
            Dispatcher.PushFrame(frame);
            load.GetAwaiter().GetResult();
            var inventory = app.systemSpecsInventory;
            if (inventory == null)
                throw new Exception("Windows did not return an inventory snapshot.");
            MonitorSnapshot actual;
            using (
                var sampler = new MonitoringSampler
                {
                    LibreSensorCatalog = app.settings.LibreSensorCatalog,
                    AllowSharedCorsairPsu = sharedPsu,
                    DirectBoardOnly = boardTrialSamples > 0,
                    AllowLegacyAsusSensors = boardSensors,
                }
            )
            {
                var adapter = inventory.DashboardAdapter;
                bool ambiguous =
                    adapter != null
                    && !GraphicsAdapterInfo.MatchesSensor(inventory.Adapters, adapter, adapter.Name);
                sampler.Read(
                    gpuModel: adapter == null ? null : adapter.Name,
                    ambiguousGpu: ambiguous,
                    inventory: inventory
                );
                Thread.Sleep(3100);
                actual = sampler.Read(
                    gpuModel: adapter == null ? null : adapter.Name,
                    ambiguousGpu: ambiguous,
                    inventory: inventory
                );
                if (boardTrialSamples > 0)
                {
                    var values = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < boardTrialSamples; i++)
                    {
                        var elapsed = Stopwatch.StartNew();
                        actual = sampler.Read(
                            inventory: inventory,
                            gpuModel: adapter == null ? null : adapter.Name,
                            ambiguousGpu: ambiguous
                        );
                        var board = actual.Sensors.Where(row =>
                            LibreBoardTelemetry.Validate(row, inventory.BoardModel)
                        );
                        values.Add(
                            DateTime.UtcNow.ToString("o")
                                + "\t"
                                + elapsed.ElapsedMilliseconds
                                + " ms\t"
                                + String.Join(
                                    "\t",
                                    board.Select(row =>
                                        row.Label
                                        + "="
                                        + row.Value.ToString(
                                            "0.#",
                                            System.Globalization.CultureInfo.InvariantCulture
                                        )
                                        + " "
                                        + row.Unit
                                    )
                                )
                        );
                        if (i + 1 < boardTrialSamples)
                            Thread.Sleep(1550);
                    }
                    File.WriteAllLines(Path.Combine(directory, "direct-board-samples.tsv"), values);
                }
                if (
                    boardSensors
                    && (
                        !actual.CoolantTemperature.HasValue
                        || !actual.CpuFan.HasValue
                        || !actual.CpuTemperature.HasValue
                        || !actual.CpuPower.HasValue
                    )
                )
                {
                    Thread.Sleep(2600);
                    actual = sampler.Read(
                        gpuModel: adapter == null ? null : adapter.Name,
                        ambiguousGpu: ambiguous,
                        inventory: inventory
                    );
                }
                if (libreCatalog)
                {
                    var preferences = sampler.ReadSensors(
                        inventory: inventory,
                        gpuModel: adapter == null ? null : adapter.Name,
                        ambiguousGpu: ambiguous
                    );
                    if (
                        preferences.Processes.Count != 0
                        || preferences.Disks.Count != 0
                        || !preferences.Sensors.Any(r => r.Provider == LibreHardwareSensorMapper.Provider)
                    )
                        throw new Exception(
                            "Sensor settings did not use the bundled provider independently of dashboard counters."
                        );
                }
            }
            app.ApplyHardwareInventory(actual);
            app.RenderMonitoring(actual);
            var libreChoices = app.MetricChoices(actual)
                .Where(m => m.Group == "LibreHardwareMonitor")
                .ToList();
            if (
                sharedPsu
                && (
                    !actual.PsuPowerOut.HasValue
                    || actual.PsuOutputSource == null
                    || !actual.PsuOutputSource.StartsWith(CorsairPsuSource.Provider, StringComparison.Ordinal)
                )
            )
                throw new Exception("No live Corsair DC output reached the dashboard.");
            if (
                sharedPsu
                && (
                    !actual.CpuTemperature.HasValue
                    || !actual.CpuPower.HasValue
                    || !actual.CpuEClock.HasValue
                    || !actual.CpuCoreClocks.Any(r => r.Metric == SensorMetric.PerformanceCoreClock)
                )
            )
                throw new Exception(
                    "No complete Intel package and P/E-core telemetry reached the dashboard."
                );
            if (boardSensors)
            {
                var board = actual.Sensors.Where(r => r.Provider == AsusBoardTelemetry.Provider).ToArray();
                if (
                    !actual.CoolantTemperature.HasValue
                    || !actual.CpuFan.HasValue
                    || !board.Any(r => r.Label == "W_PUMP+" && r.Unit == "RPM")
                    || !board.Any(r => r.Label == "Chassis Fan 1" && r.Unit == "RPM")
                )
                    throw new Exception("Motherboard cooling readings did not reach the dashboard.");
                app.OpenMonitoringDetail("Coolant");
                if (app.detailBoardReadings == null || !app.detailBoardReadings.Text.Contains("W_PUMP+"))
                    throw new Exception("Pump tachometer did not reach cooling details.");
                app.MonitoringPage();
            }
            if (boardTrialSamples > 0)
            {
                bool directFan =
                    actual.CpuFanSource != null
                    && actual.CpuFanSource.StartsWith("LibreHardwareMonitor", StringComparison.Ordinal);
                if (
                    actual.CoolantSource == null
                    || !actual.CoolantSource.StartsWith("LibreHardwareMonitor", StringComparison.Ordinal)
                )
                    throw new Exception("Direct coolant did not reach EmberRGB.");
                app.OpenMonitoringDetail("Coolant");
                if (directFan)
                    foreach (
                        string label in new[]
                        {
                            "CPU Fan",
                            "Chassis Fan 1",
                            "Chassis Fan 2",
                            "Chassis Fan 3",
                            "Waterpump",
                            "AIO Pump",
                        }
                    )
                    {
                        if (app.detailBoardReadings == null || !app.detailBoardReadings.Text.Contains(label))
                            throw new Exception("Cooling details omitted " + label);
                    }
                app.MonitoringPage();
            }
            if (actual.Sensors.Any(r => r.Provider == "HWiNFO"))
                throw new Exception("Production monitoring used HWiNFO.");
            if (libreCatalog)
            {
                var choice = libreChoices.FirstOrDefault(m => m.Read(actual).HasValue);
                if (choice == null)
                    throw new Exception("No live LibreHardwareMonitor metrics reached the picker.");
                app.SelectSlot(0, choice, false);
                app.RenderMonitoring(actual);
                if (app.slotValues[0].Text != choice.Display(choice.Read(actual)))
                    throw new Exception("The selected LibreHardwareMonitor metric did not render.");
                app.RenderMonitoring(new MonitorSnapshot());
                if (app.slotValues[0].Text != choice.Display(null))
                    throw new Exception("Missing catalogue reading stayed live.");
                app.SelectSlot(0, null, false);
                app.RenderMonitoring(actual);
            }
            if (actual.MemoryTotal == 0 || !actual.Cpu.HasValue)
                throw new Exception("Basic Windows CPU and memory readings unavailable.");
            if (
                !String.IsNullOrEmpty(inventory.CpuModel)
                && inventory.ProcessorCount == 1
                && app.monitorText["CpuName"].Text != inventory.CpuModel
            )
                throw new Exception("Processor card differs from Windows inventory.");
            if (
                inventory.DashboardAdapter != null
                && app.monitorText["GpuName"].Text != inventory.DashboardAdapter.Name
            )
                throw new Exception("GPU card differs from selected DXGI hardware adapter.");

            var evidence = new System.Collections.Generic.List<string>
            {
                "Native WPF render on " + Environment.OSVersion + " at " + DateTime.UtcNow.ToString("o"),
                "CPU header = " + app.monitorText["CpuName"].Text,
                "Windows CPU inventory = "
                    + (String.IsNullOrWhiteSpace(inventory.CpuModel) ? "unavailable" : inventory.CpuModel),
                "CPU busy = " + app.monitorText["Cpu"].Text,
                "GPU header = " + app.monitorText["GpuName"].Text,
                "Selected DXGI LUID = "
                    + (inventory.DashboardAdapter == null ? "unavailable" : inventory.DashboardAdapter.Luid),
                "GPU load = "
                    + app.monitorText["Gpu"].Text
                    + " ("
                    + (actual.GpuLoadSource ?? "unavailable")
                    + ")",
                "GPU hotspot = "
                    + (actual.GpuHotspot.HasValue ? app.monitorText["GpuHotspot"].Text : "unavailable"),
                "GPU power = "
                    + (
                        actual.GpuPower.HasValue
                            ? actual.GpuPower.Value.ToString("0.0") + " W"
                            : "unavailable"
                    ),
                "GPU VRAM = " + (actual.GpuMemoryTotal.HasValue ? app.monitorVram.Text : "unavailable"),
                "GPU diagnostics = " + (actual.GpuDiagnostic ?? "unavailable"),
                "RAM header = "
                    + (
                        String.IsNullOrEmpty(inventory.MemoryModel)
                            ? "unavailable"
                            : app.monitorText["MemoryModel"].Text
                    ),
                "RAM usage = " + app.monitorText["MemoryDetail"].Text,
                "RAM transfer rate = "
                    + (actual.MemoryDataRate.HasValue ? app.monitorRamSpeed.Text : "unavailable"),
                "Windows inventory gaps = " + String.Join(", ", inventory.Unavailable),
                "Sensor status = " + actual.SensorStatus,
                "Selectable LibreHardwareMonitor readings = " + libreChoices.Count,
            };
            evidence.AddRange(
                app.driveRows.Where(r => r.Root.Visibility == Visibility.Visible)
                    .Select(r => "Volume = " + r.Name.Text)
            );
            var root = (Grid)app.window.Content;
            root.Background = app.window.Background;
            root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, app.window.Foreground);
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, app.window.FontFamily);
            app.window.Content = null;
            root.Resources.MergedDictionaries.Add(app.window.Resources);
            foreach (bool expanded in new[] { false, true })
            foreach (var size in new[] { new Size(720, 480), new Size(1240, 800) })
            {
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(size.Width, size.Height);
                string label =
                    "live-"
                    + (int)size.Width
                    + "x"
                    + (int)size.Height
                    + "-"
                    + (expanded ? "expanded" : "collapsed");
                app.CaptureDashboard(root, size, directory, label);
                evidence.Add(
                    label
                        + " · header widths CPU "
                        + app.monitorText["CpuName"].ActualWidth.ToString("0")
                        + " px, GPU "
                        + app.monitorText["GpuName"].ActualWidth.ToString("0")
                        + " px"
                );
            }
            evidence.Add(
                "CPU package temperature = "
                    + (actual.CpuTemperature.HasValue ? actual.CpuTemperature + " °C" : "unavailable")
            );
            evidence.Add(
                "CPU package power = " + (actual.CpuPower.HasValue ? actual.CpuPower + " W" : "unavailable")
            );
            evidence.Add("CPU measured core clocks = " + actual.CpuCoreClocks.Count);
            evidence.Add(
                "Fastest P-core = "
                    + actual
                        .CpuCoreClocks.Where(r => r.Metric == SensorMetric.PerformanceCoreClock)
                        .Select(r => (double?)r.Value)
                        .Max()
                    + " MHz"
            );
            evidence.Add("Fastest E-core = " + actual.CpuEClock + " MHz");
            evidence.Add(
                "CPU header fan = " + (actual.CpuFan.HasValue ? actual.CpuFan + " RPM" : "unavailable")
            );
            evidence.Add(
                "PSU DC output = " + (actual.PsuPowerOut.HasValue ? actual.PsuPowerOut + " W" : "unavailable")
            );
            evidence.Add(
                "Water inlet = "
                    + (actual.CoolantTemperature.HasValue ? actual.CoolantTemperature + " °C" : "unavailable")
            );
            foreach (
                var row in actual.Sensors.Where(r =>
                    r.Provider == AsusBoardTelemetry.Provider
                    || LibreBoardTelemetry.Validate(r, inventory.BoardModel)
                )
            )
                evidence.Add(row.Label + " = " + row.Value + " " + row.Unit + " · " + row.Provider);
            File.WriteAllLines(Path.Combine(directory, "live-dashboard.txt"), evidence);
            app.VerifyLaptopDashboard(root, directory);

            var longNames = new MonitorSnapshot
            {
                CpuName =
                    "Fixture CPU with a deliberately long model number and a full architecture description",
                GpuName =
                    "Fixture graphics adapter with a deliberately long manufacturer, chip name and board revision",
                Cpu = 24,
                Gpu = 12,
            };
            app.systemSpecsInventory = new SystemSpecInventory
            {
                MemoryModel =
                    "Fixture DIMM manufacturer and part number with a very long revision identifier",
            };
            app.RenderMonitoring(longNames);
            foreach (bool expanded in new[] { false, true })
            {
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(720, 480);
                app.CaptureDashboard(
                    root,
                    new Size(720, 480),
                    directory,
                    "fixture-long-models-720x480-" + (expanded ? "expanded" : "collapsed")
                );
            }
            app.window.Close();
            Console.WriteLine(String.Join(Environment.NewLine, evidence));
        }

        void VerifyLaptopDashboard(FrameworkElement root, string directory)
        {
            var sample = new MonitorSnapshot
            {
                CpuName = "AMD Ryzen 9 6900HS with Radeon Graphics",
                GpuName = "AMD Radeon RX 6800S",
                Cpu = 9,
                Gpu = 0.14,
                WindowsCpuClock = 3260,
                CpuAverageClock = 2875,
                SystemBattery = 81,
                SystemUptime = 5020,
                MemoryCommitted = 32000000000,
                GpuTemperature = 41,
                GpuClock = 502,
                CpuFan = 0,
                GpuFan = 2300,
                CpuFanSource = "Notebook firmware",
                GpuFanSource = "Notebook firmware",
                MemoryTotal = 30UL * 1073741824,
                MemoryAvailable = 6UL * 1073741824,
                MemoryDataRate = 4800,
                MemoryDataRateSource = "Firmware configuration",
                ProcessSampleAt = DateTime.UtcNow,
                SensorStatus = "Laptop fixture",
            };
            sample.CpuCoreClocks.Add(new SensorReading { Value = 2800 });
            sample.CpuCoreClocks.Add(new SensorReading { Value = 2950 });
            sample.Disks.Add(
                new DiskUsage
                {
                    Name = "C:\\",
                    Total = 1000000000,
                    Free = 450000000,
                }
            );
            sample.Links.Add(
                new MonitorLink
                {
                    Name = "Wi-Fi",
                    Type = "Wi-Fi",
                    BitsPerSecond = 1000000000,
                }
            );
            sample.Sensors.Add(
                new SensorReading
                {
                    Key = "notebook:fan",
                    Label = "CPU fan",
                    Sensor = "Notebook firmware",
                    Unit = "RPM",
                    Value = 0,
                }
            );
            sample.Processes.Add(
                new ProcessUsage
                {
                    Name = "chrome",
                    Id = 3,
                    Cpu = 1,
                    CpuKnown = true,
                    Memory = 200000000,
                    Gpu = 0,
                    Download = 2048,
                    Upload = 1024,
                }
            );
            sample.Processes.Add(
                new ProcessUsage
                {
                    Name = "wmiprvse",
                    Id = 4,
                    Cpu = 3,
                    CpuKnown = true,
                    Memory = 24000000,
                    Gpu = null,
                    Download = 1024,
                    Upload = 0,
                }
            );
            sample.Processes.Add(
                new ProcessUsage
                {
                    Name =
                        "Fixture process with a very long executable name that must never widen the network columns",
                    Id = 5,
                    Cpu = 0.2,
                    CpuKnown = true,
                    Memory = 94000000,
                    Gpu = 0.14,
                    Download = 0,
                    Upload = 0,
                }
            );
            sample.Processes.Add(
                new ProcessUsage
                {
                    Name = "svchost",
                    Id = 6,
                    Cpu = 0.4,
                    CpuKnown = true,
                    Memory = 56000000,
                    Gpu = null,
                    Download = 100,
                    Upload = 5000,
                }
            );
            sample.Apps = AppUsageGroups.Group(sample.Processes);
            systemSpecsInventory = new SystemSpecInventory { MemoryModel = "DDR5 SODIMM" };
            automaticShown[0] = automaticShown[1] = null;
            processorReadingSeenAt.Clear();
            monitorNetwork.Ready = false;
            RenderMonitoring(sample);
            if (
                slotLabels[0].Text != "System battery"
                || slotLabels[1].Text != "System uptime"
                || monitorOptionalRows["CpuAverageClockLine"].Visibility != Visibility.Visible
                || monitorText["CpuAverageClock"].Text != "2875 MHz"
                || monitorSingleDrive.Visibility != Visibility.Visible
                || monitorDrives.Visibility != Visibility.Collapsed
                || monitorText["StorageUsed"].Text != "55%"
                || monitorText["Gpu"].Text != Percent(0.14, true)
                || monitorText["Gpu"].Text == "0%"
                || monitorText["CpuClock"].Text != "3260 MHz"
                || monitorOptionalRows["CpuEClockLine"].Visibility != Visibility.Collapsed
                || monitorOptionalRows["CpuFanLine"].Visibility != Visibility.Visible
                || monitorText["CpuFan"].Text != "0 RPM"
                || monitorOptionalRows["GpuFanLine"].Visibility != Visibility.Visible
                || monitorTrafficAction.Visibility != Visibility.Visible
                || processRows.Any(r => r.Download.Text != "—" || r.Upload.Text != "—")
            )
                throw new Exception(
                    "Laptop clock/fans, sub-percent GPU, automatic slots or uncollected process traffic are misrepresented."
                );
            sample.CpuEClock = 2200;
            RenderMonitoring(sample);
            if (monitorOptionalRows["CpuEClockLine"].Visibility != Visibility.Visible
                || monitorOptionalRows["CpuAverageClockLine"].Visibility != Visibility.Collapsed)
                throw new Exception("Hybrid CPUs must keep the E-core row without also showing the substitute.");
            sample.CpuEClock = null;
            processorReadingSeenAt.Remove("CpuEClock");
            SelectSlot(0, SlotById["SystemUptime"], false);
            if (slotLabels[1].Text != "Memory committed")
                throw new Exception("Automatic metric duplicated the other pinned slot.");
            SelectSlot(0, null, false);

            sample.PsuPowerOut = 0;
            sample.GpuHotspot = 75;
            RenderMonitoring(sample);
            if (slotValues[0].Text != "0 W" || monitorOptionalRows["GpuHotspotLine"].Visibility != Visibility.Visible)
                throw new Exception("Newly available metrics did not appear.");
            sample.PsuPowerOut = sample.GpuHotspot = null;
            RenderMonitoring(sample);
            if (slotLabels[0].Text != "PSU output" || slotValues[0].Text != "Unavailable")
                throw new Exception("A transient gap switched metrics or reused an old value.");
            automaticSeenAt[0] = processorReadingSeenAt["GpuHotspot"] = unchecked(Environment.TickCount - 8100);
            RenderMonitoring(sample);
            if (slotLabels[0].Text != "System battery"
                || monitorOptionalRows["GpuHotspotLine"].Visibility != Visibility.Collapsed
                || settings.FirstMetric != null || settings.SecondMetric != null)
                throw new Exception("Automatic fallback persisted a selection or kept unsupported readings.");
            sample.PsuPowerOut = 46;
            RenderMonitoring(sample);
            if (slotLabels[0].Text != "PSU output")
                throw new Exception("Automatic metric did not recover when USB telemetry returned.");
            sample.PsuPowerOut = null;
            if (!WithinSensorGrace(Int32.MinValue, Int32.MaxValue))
                throw new Exception("Sensor grace should survive TickCount rollover.");
            var raw = MetricChoices(sample).Single(m => m.Id == "Sensor:notebook:fan");
            SelectSlot(0, raw, false);
            SelectSlot(1, SlotById["PsuOutput"], false);
            if (
                slotValues[0].Text != "0 RPM"
                || slotValues[1].Text != "Unavailable"
                || slotLabels[1].Text != "PSU output"
                || SavedMetric(settings.FirstMetric).Read(sample) != 0
                || SavedMetric(settings.SecondMetric).Id != "PsuOutput"
            )
                throw new Exception(
                    "Independent metric selection did not preserve zero, missing value or settings identity."
                );
            sample.Sensors.Clear();
            RenderMonitoring(sample);
            if (slotLabels[0].Text != raw.Label || slotValues[0].Text != "Unavailable")
                throw new Exception("Missing selected channel silently changed identity.");
            SelectSlot(0, SlotById["WindowsCpuClock"], false);
            SelectSlot(1, SlotById["GpuTemperature"], false);
            settings.SidebarExpanded = true;
            UpdateShellLayout(1098, 703);
            CaptureDashboard(root, new Size(1098, 703), directory, "fixture-laptop-1098x703-traffic-off");

            var pressed = processRows[0].Root.Tag as AppUsage;
            BeginProcessClick(processRows[0].Root);
            monitorNetwork.Ready = true;
            monitorSort = "Down";
            monitorAscending = false;
            RenderMonitoring(sample);
            if (
                processRows[0].Name.Text != "Chrome"
                || FinishProcessClick(processRows[0].Root) != pressed
                || processRows[0].Download.Text != MonitorBytes(2048) + "/s"
                || processRows[0].Upload.Text != MonitorBytes(1024) + "/s"
                || monitorTrafficAction.Visibility != Visibility.Collapsed
                || monitorSortButtons["Down"].Visibility != Visibility.Visible
            )
                throw new Exception("Down/Up failed to render or an app moved under a pending click.");
            monitorSort = "Up";
            RenderMonitorProcesses(sample);
            if (
                processRows[0].Name.Text != "Service Host"
                || processRows[0].Upload.Text != MonitorBytes(5000) + "/s"
            )
                throw new Exception("Upload sorting failed.");
            foreach (var size in new[] { new Size(720, 480), new Size(1098, 703), new Size(1240, 800) })
            {
                UpdateShellLayout(size.Width, size.Height);
                CaptureDashboard(
                    root,
                    size,
                    directory,
                    "fixture-laptop-" + (int)size.Width + "x" + (int)size.Height + "-traffic-on"
                );
                if (monitorProcessScroller.ScrollableWidth > 1)
                    throw new Exception(
                        "Down and Up need horizontal scrolling at "
                            + size
                            + " · viewport "
                            + monitorProcessScroller.ViewportWidth
                            + ", extent "
                            + monitorProcessScroller.ExtentWidth
                    );
                var first = processRows[0];
                foreach (
                    var field in new[] { first.Cpu, first.Gpu, first.Memory, first.Download, first.Upload }
                )
                {
                    var text = new FormattedText(
                        field.Text,
                        System.Globalization.CultureInfo.CurrentCulture,
                        field.FlowDirection,
                        new Typeface(field.FontFamily, field.FontStyle, field.FontWeight, field.FontStretch),
                        field.FontSize,
                        field.Foreground
                    );
                    if (field.ActualWidth + 1 < text.Width)
                        throw new Exception("Top apps value " + field.Text + " clipped at " + size);
                }
                if (first.Name.ActualWidth < 45)
                    throw new Exception("Top apps has no space for app identity at " + size);
                var cell = processRows[0].Upload;
                Rect bounds = cell.TransformToAncestor(monitorProcessScroller)
                    .TransformBounds(new Rect(cell.RenderSize));
                if (cell.ActualWidth <= 0 || bounds.Right > monitorProcessScroller.ActualWidth + 1)
                    throw new Exception("Upload clipped at " + size);
            }
            monitorNetwork.Ready = false;
            monitorSort = "CPU";
            SelectSlot(0, null, false);
            SelectSlot(1, null, false);
        }

        void CaptureDashboard(FrameworkElement root, Size size, string directory, string name)
        {
            root.Measure(size);
            root.Arrange(new Rect(new Point(), size));
            root.UpdateLayout();
            foreach (string key in new[] { "Cpu", "Gpu" })
            {
                var text = monitorText[key + "Name"];
                var header = processorHeadings[key];
                Rect bounds = text.TransformToAncestor(header).TransformBounds(new Rect(text.RenderSize));
                if (
                    text.ActualWidth <= 0
                    || bounds.Left < -1
                    || bounds.Right > header.ActualWidth + 1
                    || text.TextTrimming != TextTrimming.CharacterEllipsis
                    || !Equals(text.ToolTip, text.Text)
                )
                    throw new Exception(name + " · " + key + " header clipped or full model inaccessible.");
            }
            var memoryLabel = monitorText["MemoryModel"];
            var memoryLayer = (Grid)((Border)monitorMiddleGrid.Children[0]).Child;
            var indicator = (TextBlock)memoryLayer.Children[1];
            Rect labelBounds = memoryLabel
                .TransformToAncestor(memoryLayer)
                .TransformBounds(new Rect(memoryLabel.RenderSize));
            Rect indicatorBounds = indicator
                .TransformToAncestor(memoryLayer)
                .TransformBounds(new Rect(indicator.RenderSize));
            if (
                memoryLabel.Text.Length > 0
                && (
                    memoryLabel.ActualWidth <= 0
                    || labelBounds.Right > indicatorBounds.Left - 2
                    || memoryLabel.TextTrimming != TextTrimming.CharacterEllipsis
                    || !Equals(memoryLabel.ToolTip, memoryLabel.Text)
                )
            )
                throw new Exception(
                    name + " · RAM model overlaps the detail indicator or cannot expose its full name."
                );
            foreach (var slot in slotPickers)
                if (slot.RenderSize.Width <= 10 || slot.RenderSize.Height < 8)
                    throw new Exception(name + " · Metric selection is clipped.");
            var bitmap = new RenderTargetBitmap(
                (int)size.Width,
                (int)size.Height,
                96,
                96,
                PixelFormats.Pbgra32
            );
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(directory, name + ".png")))
                encoder.Save(file);
        }

        static string DiagnosticText(DependencyObject current)
        {
            var label = current as TextBlock;
            if (label != null)
                return label.Text;
            return String.Join(
                "|",
                LogicalTreeHelper.GetChildren(current).OfType<DependencyObject>().Select(DiagnosticText)
            );
        }

        public static void VerifyHardwareView()
        {
            var app = new App { settings = new Settings { NewProfile = true } };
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
            if (
                !DiagnosticText(app.monitoringPage).Contains("Welcome to EmberRGB")
                || app.settings.EnableLegacyAsusSensors
            )
                throw new Exception("New profile must show onboarding without opting into ASUS access.");
            app.ShowHardwareDiagnostics(false);
            if (app.monitorTimer.IsEnabled || app.monitoringPage.Visibility != Visibility.Collapsed)
                throw new Exception("Hidden diagnostics started polling or left the dashboard visible.");
            app.RenderMonitoringDetails(new MonitorSnapshot { HardwareInventoryPending = true });
            if (app.diagnosticView.CompatibilityReport() != null
                || !DiagnosticText(app.monitoringDetailPage).Contains("matching sensor sample"))
                throw new Exception("Diagnostics exported the early sample before inventory was ready.");
            app.systemSpecsInventory = new SystemSpecInventory
            {
                CpuModel = "Fixture Ryzen", BoardModel = "Fixture laptop"
            };
            var ready = new MonitorSnapshot
            {
                CpuTemperature = 80, CpuTemperatureSource = "LibreHardwareMonitor · Core (Tctl/Tdie)",
                CpuPower = 20, GpuTemperature = 67,
                GpuTemperatureSource = "LibreHardwareMonitor · GPU Core",
                CpuFan = 0, CpuFanSource = "Fixture tachometer", GpuName = "Fixture graphics",
                GpuDiagnostic = "Adapter unavailable",
            };
            ready.Sensors.Add(new SensorReading
            {
                Provider = "LibreHardwareMonitor", Metric = SensorMetric.CpuPower, Unit = "W", Value = 20
            });
            app.RenderMonitoringDetails(ready);
            var report = app.diagnosticView.CompatibilityReport();
            if (report == null || !report.Contains("CPU Fixture Ryzen") || !report.Contains("Board Fixture laptop")
                || !report.Contains("CPU temperature 80 °C") || !report.Contains("GPU temperature 67 °C")
                || !report.Contains("CPU fan 0 RPM") || !report.Contains("CPU power 20 W  ·  LibreHardwareMonitor"))
                throw new Exception("The exported hardware report did not match the live diagnostics.");
            app.diagnosticView.WaitForInventory();
            if (app.diagnosticView.CompatibilityReport() != null)
                throw new Exception("Diagnostics exported a stale sample during hardware refresh.");
            app.RenderMonitoringDetails(ready);
            var text = DiagnosticText(app.monitoringDetailPage);
            if (
                !text.Contains("0 RPM")
                || !text.Contains("Fixture tachometer")
                || !text.Contains("Adapter unavailable")
                || !text.Contains("No DC output")
            )
                throw new Exception("Diagnostics lost a valid zero, provenance or missing sensor state.");
            app.RenderMonitoringDetails(new MonitorSnapshot());
            if (DiagnosticText(app.monitoringDetailPage).Contains("Fixture tachometer"))
                throw new Exception("Diagnostics kept a stale reading.");
            app.ReturnFromMonitoringDetails();
            if (app.diagnosticView != null || app.monitoringPage.Visibility != Visibility.Visible)
                throw new Exception("Diagnostics did not return to Monitoring.");
            app.Page(true);
            app.ShowHardwareDiagnostics(true);
            app.ReturnFromMonitoringDetails();
            if (
                app.Find<ScrollViewer>("SettingsPage").Visibility != Visibility.Visible
                || app.diagnosticView != null
            )
                throw new Exception("Diagnostics did not return to Preferences.");
            app.window.Close();
        }

        public static void VerifyMonitoring(
            string preview,
            int seconds,
            int width = 1240,
            int height = 760,
            string page = "Monitoring"
        )
        {
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                foreach (bool fail in new[] { false, true })
                {
                    bool published = false;
                    var task = app.DispatchMonitoringRead(
                        () =>
                        {
                            if (fail)
                                throw new IOException("Test sensor outage");
                            return new MonitorSnapshot();
                        },
                        (value, error) =>
                        {
                            app.window.Dispatcher.VerifyAccess();
                            if (fail != (error != null))
                                throw new Exception("Sensor result/error was lost");
                            published = true;
                        }
                    );
                    var frame = new DispatcherFrame();
                    task.ContinueWith(t =>
                        app.window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false))
                    );
                    Dispatcher.PushFrame(frame);
                    task.GetAwaiter().GetResult();
                    if (!published)
                        throw new Exception("No monitoring result published");
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureShell();
            app.MonitoringPage();
            if (app.monitorTimer.IsEnabled || app.MonitoringVisible)
                throw new Exception("Hidden monitoring must not run a timer.");
            var selectedAdapter = new GraphicsAdapterInfo
            {
                Name = "NVIDIA GeForce RTX 4080",
                Luid = "0x00000001_0x00000002",
            };
            var otherAdapter = new GraphicsAdapterInfo
            {
                Name = selectedAdapter.Name,
                Luid = "0x00000003_0x00000004",
            };
            var gpuInventory = new SystemSpecInventory { DashboardAdapter = selectedAdapter };
            gpuInventory.Adapters.Add(selectedAdapter);
            gpuInventory.Adapters.Add(otherAdapter);
            app.systemSpecsInventory = gpuInventory;
            var bound = new MonitorSnapshot
            {
                GpuName = selectedAdapter.Name,
                GpuPower = 100,
                GpuHotspot = 65,
                GpuMemoryAllocated = 1024,
                GpuMemoryTotal = 2048,
            };
            bound.Sensors.Add(
                new SensorReading
                {
                    Sensor = selectedAdapter.Name,
                    Device = selectedAdapter.Luid,
                    Provider = "NVIDIA driver (NVAPI)",
                    Metric = SensorMetric.GpuHotspot,
                    Value = 65,
                    Unit = "°C",
                    IsLuidBound = true,
                }
            );
            app.ApplyHardwareInventory(bound);
            if (bound.GpuHotspot != 65 || bound.GpuPower != 100 || bound.GpuMemoryTotal != 2048)
                throw new Exception("LUID-bound readings were discarded for duplicate models");
            bound.Sensors.Add(
                new SensorReading
                {
                    Sensor = selectedAdapter.Name,
                    Device = otherAdapter.Luid,
                    Provider = "Windows display driver (WDDM)",
                    Metric = SensorMetric.GpuClock,
                    Value = 500,
                    Unit = "MHz",
                    IsLuidBound = true,
                }
            );
            app.ApplyHardwareInventory(bound);
            if (bound.GpuHotspot.HasValue || bound.GpuPower.HasValue || bound.GpuMemoryTotal.HasValue)
                throw new Exception("Mismatched LUID readings were accepted");
            app.systemSpecsInventory = null;
            var fixture = new MonitorSnapshot
            {
                Cpu = 27,
                Gpu = 12,
                CpuTemperature = 43,
                GpuTemperature = 31,
                CpuClock = 4200,
                GpuClock = 350,
                CpuFan = 980,
                SystemUptime = 300,
                MemoryCommitted = 17000000000,
                MemoryTotal = 32UL * 1024 * 1024 * 1024,
                MemoryAvailable = 16UL * 1024 * 1024 * 1024,
                Download = 81920,
                Upload = 10240,
                CpuName = "Intel Core i7-13700K",
                GpuName = "NVIDIA GeForce RTX 4080",
                SensorStatus = "Fixture",
            };
            fixture.Disks.Add(
                new DiskUsage
                {
                    Name = "C:\\",
                    Total = 1000,
                    Free = 500,
                }
            );
            fixture.Disks.Add(new DiskUsage { Name = "D:\\", Total = 2000, Free = 1000 });
            fixture.Processes.Add(
                new ProcessUsage
                {
                    Name = "First",
                    Id = 1,
                    Cpu = 5,
                    CpuKnown = true,
                    Memory = 1024,
                }
            );
            fixture.Processes.Add(
                new ProcessUsage
                {
                    Name = "Second",
                    Id = 2,
                    Cpu = 1,
                    CpuKnown = true,
                    Memory = 2048,
                }
            );
            app.RenderMonitoring(fixture);
            if (
                app.monitorOptionalRows["GpuFanLine"].Visibility != Visibility.Collapsed
                || app.monitorOptionalRows["GpuFanBar"].Visibility != Visibility.Collapsed
            )
                throw new Exception("Unassigned GPU cooling must collapse both row and bar");
            if (
                app.monitorEnvironment.Visibility != Visibility.Visible
                || app.slotLabels[0].Text != "System uptime"
                || app.slotLabels[1].Text != "Memory committed"
                || app.monitorSingleDrive.Visibility != Visibility.Collapsed
                || app.monitorDrives.Visibility != Visibility.Visible
            )
                throw new Exception("Missing PSU/coolant must leave two useful laptop metric slots.");
            fixture.CpuPower = 66;
            fixture.GpuPower = 26;
            app.RenderMonitoring(fixture);
            if (
                app.monitorEnvironment.Visibility != Visibility.Visible
                || !app.monitorText["CpuPower"].Text.Contains("66 W")
                || !app.monitorText["GpuPower"].Text.Contains("26 W")
            )
                throw new Exception("Component watts must live in headers without empty strip");
            fixture.PsuPowerOut = 148;
            fixture.CoolantTemperature = 25;
            app.RenderMonitoring(fixture);
            if (
                app.monitorEnvironment.Visibility != Visibility.Visible
                || !app.monitorText["SystemPower"].Text.Contains("148")
            )
                throw new Exception("PSU/coolant values not exposed");
            var diskRow = app.driveRows[0].Root;
            var processRow = app.processRows[0].Root;
            app.RenderMonitoring(fixture);
            if (
                !Object.ReferenceEquals(diskRow, app.driveRows[0].Root)
                || !Object.ReferenceEquals(processRow, app.processRows[0].Root)
            )
                throw new Exception("Unchanged samples rebuilt visual rows");
            fixture.GpuFan = 1000;
            fixture.GpuMemoryAllocated = 2 * 1073741824.0;
            fixture.GpuMemoryTotal = 8 * 1073741824.0;
            app.settings.HiddenProcessorMetrics = new System.Collections.Generic.List<string>
            {
                "GpuFan",
                "CpuTemperature",
                "GpuPower",
                "GpuVram",
                "CpuLeader",
                "CpuLoad",
            };
            app.RenderMonitoring(fixture);
            if (
                app.monitorOptionalRows["GpuFanLine"].Visibility != Visibility.Collapsed
                || app.monitorOptionalRows["GpuFanBar"].Visibility != Visibility.Collapsed
                || app.monitorOptionalRows["CpuTemperatureLine"].Visibility != Visibility.Collapsed
                || app.monitorText["GpuPower"].Visibility != Visibility.Collapsed
                || app.monitorVramRow.Visibility != Visibility.Collapsed
                || app.monitorLeaderRows["Cpu"].Visibility != Visibility.Collapsed
                || app.monitorProcessorRows["Cpu"].ColumnDefinitions[0].Width.Value != 0
            )
                throw new Exception("Hidden processor readings remained visible");
            using (var buffer = new System.IO.MemoryStream())
            {
                var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(
                    typeof(Settings)
                );
                serializer.WriteObject(buffer, app.settings);
                buffer.Position = 0;
                var restored = (Settings)serializer.ReadObject(buffer);
                if (
                    restored.HiddenProcessorMetrics == null
                    || !restored.HiddenProcessorMetrics.Contains("GpuFan")
                )
                    throw new Exception("Hidden readings did not survive settings serialization");
            }
            app.settings.HiddenProcessorMetrics.Clear();
            app.RenderMonitoring(fixture);
            if (
                app.monitorOptionalRows["GpuFanLine"].Visibility != Visibility.Visible
                || app.monitorText["GpuPower"].Visibility != Visibility.Visible
                || app.monitorVramRow.Visibility != Visibility.Visible
                || app.monitorProcessorRows["Cpu"].ColumnDefinitions[0].Width.Value == 0
            )
                throw new Exception("Restored processor readings did not reappear");
            fixture.GpuFan = null;
            fixture.GpuMemoryAllocated = fixture.GpuMemoryTotal = null;
            app.RenderMonitoring(fixture);
            app.monitorSortMemory = true;
            app.RenderMonitorProcesses(fixture);
            if (
                app.processRows[0].Name.Text != "Second"
                || !Object.ReferenceEquals(processRow, app.processRows[0].Root)
            )
                throw new Exception("Sorting must update existing rows");
            app.monitorSortMemory = false;
            app.monitorSort = "RAM";
            app.monitorAscending = true;
            app.RenderMonitorProcesses(fixture);
            if (app.processRows[0].Name.Text != "First")
                throw new Exception("Ascending sort failed");
            app.monitorAscending = false;
            app.monitorSort = "CPU";
            foreach (var process in fixture.Processes)
            {
                process.Gpu = process.Cpu;
                process.Download = process.Cpu * 100;
                process.Upload = process.Cpu * 10;
            }
            fixture.Processes.Add(
                new ProcessUsage
                {
                    Name = "Unknown",
                    Id = 90,
                    Memory = 0,
                }
            );
            app.monitorNetwork.Ready = true;
            foreach (string metric in new[] { "CPU", "GPU", "RAM", "Down", "Up" })
            foreach (bool ascending in new[] { false, true })
            {
                app.monitorSort = metric;
                app.monitorAscending = ascending;
                app.RenderMonitorProcesses(fixture);
                string expected =
                    metric == "RAM" ? (ascending ? "Unknown" : "Second") : (ascending ? "Second" : "First");
                if (
                    app.processRows[0].Name.Text != expected
                    || ((AppUsage)app.processRows[0].Root.Tag).Name != expected
                )
                    throw new Exception(
                        "Sort/detailed-row identity failed: " + metric + " ascending=" + ascending
                    );
                if (metric != "RAM" && app.processRows[2].Name.Text != "Unknown")
                    throw new Exception("Unavailable sort values must remain last");
            }
            app.monitorNetwork.Ready = false;
            app.monitorSort = "Down";
            app.monitorAscending = true;
            app.RenderMonitorProcesses(fixture);
            if (app.processRows[0].Name.Text != "First")
                throw new Exception("Unavailable app traffic was sorted using stale rates");
            app.monitorSort = "CPU";
            app.monitorAscending = false;
            fixture.Processes = new System.Collections.Generic.List<ProcessUsage>
            {
                new ProcessUsage
                {
                    Name = "Replacement",
                    Id = 3,
                    Cpu = 2,
                    CpuKnown = true,
                    Memory = 4096,
                },
            };
            fixture.Disks = new System.Collections.Generic.List<DiskUsage> { fixture.Disks[0] };
            app.RenderMonitoring(fixture);
            if (app.monitorSingleDrive.Visibility != Visibility.Visible || app.monitorDrives.Visibility != Visibility.Collapsed)
                throw new Exception("Removing the second drive did not switch to a single-drive gauge.");
            fixture.Disks = new System.Collections.Generic.List<DiskUsage>();
            app.RenderMonitoring(fixture);
            if (
                app.processRows[0].Name.Text != "Replacement"
                || app.processRows[1].Root.Visibility != Visibility.Collapsed
                || app.driveRows[0].Root.Visibility != Visibility.Collapsed
                || app.monitorSingleDrive.Visibility != Visibility.Collapsed
                || app.monitorNoDrives.Visibility != Visibility.Visible
            )
                throw new Exception("Changed/removed processes and disks did not update");
            app.OpenDetailPage("Cpu", null);
            app.MonitoringPage();
            if (app.monitoringDetailPage != null)
                throw new Exception("Monitoring navigation must dismiss details");
            app.RenderMonitoring(fixture);
            app.Page(false);
            if (app.monitoringPage.Visibility != Visibility.Collapsed)
                throw new Exception("Lighting navigation must hide monitoring.");
            app.MonitoringPage();
            var appsFixture = new MonitorSnapshot();
            for (int i = 0; i < 8; i++)
                appsFixture.Processes.Add(
                    new ProcessUsage
                    {
                        Name = "App" + i,
                        Id = 100 + i,
                        Cpu = i,
                        CpuKnown = true,
                        Memory = 1024,
                    }
                );
            app.RenderMonitoring(appsFixture);
            if (app.processRows.Count(row => row.Root.Visibility == Visibility.Visible) != 4)
                throw new Exception("Top apps must default to four rows");
            var appHeading = app.Find<Button>("TopAppsHeading");
            appHeading.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (app.processRows.Count(row => row.Root.Visibility == Visibility.Visible) != 8)
                throw new Exception("Top apps heading did not expand the list");
            appHeading.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (app.processRows.Count(row => row.Root.Visibility == Visibility.Visible) != 4)
                throw new Exception("Top apps heading did not collapse the list");
            var source = new MonitoringSampler();
            var sensorOnly = source.ReadSensors();
            if (sensorOnly.Processes.Count != 0 || sensorOnly.Disks.Count != 0)
                throw new Exception("Preferences must not sample process or disk counters");
            var first = source.Read();
            Thread.Sleep(3100);
            var sample = source.Read();
            app.RenderMonitoring(sample);
            Console.WriteLine(
                "Actual read-only sample: CPU="
                    + sample.Cpu
                    + "%, CPU package="
                    + sample.CpuTemperature
                    + "°C, GPU="
                    + sample.Gpu
                    + "%, GPU temperature="
                    + sample.GpuTemperature
                    + "°C, CPU fan="
                    + sample.CpuFan
                    + " RPM; "
                    + sample.SensorStatus
            );
            if (app.monitorTimer.IsEnabled || app.window.IsVisible)
                throw new Exception("Offscreen checks must not show a window or start polling.");
            app.UpdateShellLayout(960, 640);
            if (
                app.monitorGaugeHosts["Cpu"].Width != 100
                || Grid.GetRow(app.monitorNetworkRates.Children[1]) != 1
            )
                throw new Exception("Compact dashboard density did not reflow");
            app.UpdateShellLayout(1240, 800);
            if (
                app.monitorGaugeHosts["Cpu"].Width != 119
                || Grid.GetRow(app.monitorNetworkRates.Children[1]) != 1
            )
                throw new Exception("Dashboard density did not restore at larger sizes");
            app.UpdateShellLayout(width, height);
            if (page == "Lighting")
            {
                app.wheel = new ColourWheel();
                app.Find<ContentControl>("WheelHost").Content = app.wheel;
                app.AddColours();
                app.Page(false);
            }
            else if (page == "Mouse")
            {
                app.HideMonitoring();
                app.Find<ScrollViewer>("MousePage").Visibility = Visibility.Visible;
                app.Find<Border>("MouseApplyBar").Visibility = Visibility.Visible;
                app.Navigation("MouseNav");
            }
            else if (page == "Preferences")
                app.Page(true);
            else if (page == "Ambient")
            {
                app.HideMonitoring();
                app.RenderAmbient(
                    new AmbientLite.Control.Reply
                    {
                        Ok = true,
                        Running = true,
                        Title = "Ambient lighting",
                        Detail = "Following your screen.",
                        SettingsKey = "fixture",
                        Settings = new AmbientLite.Control.Options
                        {
                            Mode = "screen",
                            Colour = "#F39485",
                            Monitor = "fixture",
                            Brightness = 100,
                            Smoothing = 45,
                            Rate = 40,
                            Top = 27,
                            Side = 22,
                        },
                        Displays = new[]
                        {
                            new AmbientLite.Control.Display { Id = "fixture", Name = "Main display" },
                        },
                    }
                );
                app.ambientPage.Visibility = app.ambientBar.Visibility = Visibility.Visible;
                app.Navigation("AmbientNav");
            }
            var root = (FrameworkElement)app.window.Content;
            ((System.Windows.Controls.Grid)root).Background = app.window.Background;
            root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, app.window.Foreground);
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, app.window.FontFamily);
            app.window.Content = null;
            root.Resources.MergedDictionaries.Add(app.window.Resources);
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            if (page == "Monitoring")
            {
                app.monitorMoreRows = true;
                app.RenderMonitorProcesses(sample);
                root.UpdateLayout();
                double oldOffset = app.monitoringPage.VerticalOffset;
                var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                {
                    RoutedEvent = Mouse.PreviewMouseWheelEvent,
                };
                app.monitorProcessScroller.RaiseEvent(wheel);
                root.UpdateLayout();
                if (!wheel.Handled || app.monitoringPage.VerticalOffset <= oldOffset)
                    throw new Exception("Mouse wheel over app rows did not scroll the dashboard");
                app.monitoringPage.ScrollToTop();
                app.monitorMoreRows = false;
                app.RenderMonitorProcesses(sample);
                root.UpdateLayout();
            }
            if (page == "Monitoring")
            {
                foreach (string metric in new[] { "Cpu", "Gpu", "Memory" })
                {
                    var text = app.monitorText[metric];
                    string saved = text.Text;
                    text.Text = "100%";
                    root.UpdateLayout();
                    var host = app.monitorGaugeHosts[metric];
                    var bounds = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
                    if (
                        bounds.Left < 15
                        || bounds.Right > host.ActualWidth - 15
                        || bounds.Top < 15
                        || bounds.Bottom > host.ActualHeight - 15
                    )
                        throw new Exception("Gauge text overlaps its arc: " + metric);
                    text.Text = saved;
                }
                root.UpdateLayout();
            }
            app.settings.SidebarExpanded = true;
            app.UpdateShellLayout(960, 640);
            if (
                app.Find<Grid>("ShellBody").ColumnDefinitions[0].Width.Value != 196
                || app.navigationLabels.Any(label => label.Visibility != Visibility.Visible)
            )
                throw new Exception("Sidebar did not expand at compact width");
            app.settings.SidebarExpanded = false;
            app.UpdateShellLayout(1240, 800);
            if (
                app.Find<Grid>("ShellBody").ColumnDefinitions[0].Width.Value != 60
                || app.navigationLabels.Any(label => label.Visibility != Visibility.Collapsed)
            )
                throw new Exception("Sidebar did not collapse at wide width");
            app.settings.SidebarExpanded = null;
            app.UpdateShellLayout(width, height);
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            foreach (bool expanded in new[] { true, false })
            {
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(720, 480);
                root.Measure(new Size(720, 480));
                root.Arrange(new Rect(0, 0, 720, 480));
                root.UpdateLayout();
                app.Navigation("AmbientNav");
                var button = app.Find<Button>("AmbientNav");
                button.ApplyTemplate();
                var dot = (System.Windows.Shapes.Ellipse)button.Template.FindName("SelectedDot", button);
                if (dot.Visibility != (expanded ? Visibility.Visible : Visibility.Collapsed))
                    throw new Exception("Sidebar active indicator did not follow expansion");
                if (((SidebarIcon)((StackPanel)button.Content).Children[0]).Kind != SidebarIconKind.Ambient)
                    throw new Exception("Ambient navigation icon lost");
                foreach (
                    string id in new[]
                    {
                        "MonitoringNav",
                        "SpecsNav",
                        "LightingNav",
                        "AmbientNav",
                        "MouseNav",
                        "SettingsNav",
                    }
                )
                {
                    var nav = app.Find<Button>(id);
                    if (((SidebarIcon)((StackPanel)nav.Content).Children[0]).IsActive != (id == "AmbientNav"))
                        throw new Exception("Only the current sidebar icon should be accented");
                    if (nav.ActualWidth < 40 || nav.ActualHeight < 35)
                        throw new Exception("Sidebar hit target too small: " + id);
                }
                var preferences = app.Find<Button>("SettingsNav")
                    .TransformToAncestor(root)
                    .TransformBounds(new Rect(app.Find<Button>("SettingsNav").RenderSize));
                if (preferences.Bottom > 480 || preferences.Left < 0)
                    throw new Exception("Preferences clipped at minimum height");
            }
            app.settings.SidebarExpanded = null;
            app.UpdateShellLayout(width, height);
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            app.Navigation(
                page == "Ambient" ? "AmbientNav"
                : page == "Mouse" ? "MouseNav"
                : page == "Preferences" ? "SettingsNav"
                : page == "Lighting" ? "LightingNav"
                : "MonitoringNav"
            );
            if (app.Find<Grid>("ShellBody").ColumnDefinitions[0].Width.Value != (width < 1080 ? 60 : 196))
                throw new Exception("Sidebar breakpoint was not applied");
            foreach (string name in new[] { "WindowMinimize", "WindowMaximize", "WindowClose" })
            {
                var button = app.Find<Button>(name);
                var bounds = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
                if (bounds.Left < 0 || bounds.Right > width + 1 || button.ActualHeight < 20)
                    throw new Exception("Header action clipped: " + name);
            }
            app.PublishHeaderBattery(255, false);
            var battery = app.Find<TextBlock>("HeaderMouseBattery");
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            var batteryBounds = battery
                .TransformToAncestor(root)
                .TransformBounds(new Rect(battery.RenderSize));
            var batteryRuns = battery.Inlines.OfType<System.Windows.Documents.Run>().ToList();
            Func<string> batteryLabel = () => String.Concat(batteryRuns.Select(run => run.Text));
            if (
                batteryLabel() != "Viper V3 Pro · 100%"
                || app.Find<Button>("QuickAccess") != null
                || batteryBounds.Left < 0
                || batteryBounds.Right > width + 1
            )
                throw new Exception(
                    "Title-bar battery: text=["
                        + batteryLabel()
                        + "], bounds="
                        + batteryBounds
                        + ", viewport="
                        + width
                        + ", visibility="
                        + battery.Visibility
                );
            app.MarkHeaderBatteryUnavailable();
            if (
                batteryLabel() != "Viper V3 Pro · ~100%"
                || !((string)battery.ToolTip).Contains("Last read at")
            )
                throw new Exception("A sleeping mouse needs its last known level and timestamp.");
            if (page == "Monitoring" && width == 960 && height == 640 && app.processRows.Count >= 4)
            {
                var row = app.processRows[3].Root;
                var bounds = row.TransformToAncestor(root).TransformBounds(new Rect(row.RenderSize));
                if (bounds.Bottom > height - 8)
                    throw new Exception("Compact dashboard must show four process rows without scrolling");
            }
            if (app.Find<Grid>("PageIntro").Visibility != Visibility.Collapsed)
                throw new Exception("Legacy page heading duplicates the integrated header");
            Action render = () =>
            {
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                if (preview != null)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var output = File.Create(preview))
                        encoder.Save(output);
                }
            };
            render();
            if (seconds > 0)
            {
                AppDomain.MonitoringIsEnabled = true;
                long allocatedStart = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                int gen0 = GC.CollectionCount(0),
                    gen1 = GC.CollectionCount(1),
                    gen2 = GC.CollectionCount(2);
                Console.WriteLine(
                    "BEGIN offscreen dashboard workload; interval=1 second; duration=" + seconds
                );
                var process = Process.GetCurrentProcess();
                double cpuStart = process.TotalProcessorTime.TotalSeconds;
                var watch = Stopwatch.StartNew();
                int frames = 0;
                long ws = 0,
                    commit = 0;
                while (watch.Elapsed.TotalSeconds < seconds)
                {
                    Thread.Sleep(1000);
                    app.RenderMonitoring(source.Read());
                    root.UpdateLayout();
                    render();
                    process.Refresh();
                    ws += process.WorkingSet64;
                    commit += process.PrivateMemorySize64;
                    frames++;
                }
                double cpu = process.TotalProcessorTime.TotalSeconds - cpuStart;
                Console.WriteLine(
                    "BENCH seconds="
                        + watch.Elapsed.TotalSeconds.ToString("0.00")
                        + " CPU-seconds="
                        + cpu.ToString("0.0000")
                        + " machine-CPU="
                        + (100 * cpu / watch.Elapsed.TotalSeconds / Environment.ProcessorCount).ToString(
                            "0.0000"
                        )
                        + "% average-working-set-MiB="
                        + (ws / (double)frames / 1048576).ToString("0.00")
                        + " average-private-commit-MiB="
                        + (commit / (double)frames / 1048576).ToString("0.00")
                        + " frames="
                        + frames
                        + " allocated-MiB="
                        + (
                            (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - allocatedStart)
                            / 1048576.0
                        ).ToString("0.00")
                        + " GC="
                        + (GC.CollectionCount(0) - gen0)
                        + "/"
                        + (GC.CollectionCount(1) - gen1)
                        + "/"
                        + (GC.CollectionCount(2) - gen2)
                );
            }
            app.window.Close();
        }
    }
}

class MonitoringTests
{
    static void Put(byte[] data, int offset, byte[] value)
    {
        Array.Copy(value, 0, data, offset, value.Length);
    }

    static void CheckDecoder()
    {
        var data = new byte[628];
        Put(data, 0, BitConverter.GetBytes(0x53695748u));
        Put(data, 4, BitConverter.GetBytes(2u));
        Put(data, 12, BitConverter.GetBytes(1000L));
        uint[] layout = { 48, 264, 1, 312, 316, 1 };
        for (int i = 0; i < layout.Length; i++)
            Put(data, 20 + i * 4, BitConverter.GetBytes(layout[i]));
        Put(data, 48, BitConverter.GetBytes(1u));
        Put(data, 56, System.Text.Encoding.Default.GetBytes("CPU [#0]: Fixture"));
        Put(data, 320, BitConverter.GetBytes(7u));
        Put(data, 324, System.Text.Encoding.Default.GetBytes("CPU Package"));
        Put(data, 580, System.Text.Encoding.Default.GetBytes("C"));
        Put(data, 596, BitConverter.GetBytes(40.0));
        var utf8Data = (byte[])data.Clone();
        Array.Clear(utf8Data, 580, 16);
        Put(utf8Data, 580, System.Text.Encoding.UTF8.GetBytes("°C"));
        var utf8Row = new HwInfoDecoder().Decode(utf8Data, utf8Data.Length, 1000)[0];
        if (utf8Row.Unit != "°C" || utf8Row.Metric != SensorMetric.CpuTemperature)
            throw new Exception("UTF-8 temperature unit was not recognized");
        var decoder = new HwInfoDecoder();
        var first = decoder.Decode(data, data.Length, 1000);
        var same = decoder.Decode(data, data.Length, 1000);
        if (!Object.ReferenceEquals(first, same) || first[0].Value != 40)
            throw new Exception("Unchanged sensor data was not reused");
        Put(data, 596, BitConverter.GetBytes(42.0));
        var next = decoder.Decode(data, data.Length, 1000);
        if (next[0].Value != 42 || first[0].Value != 40 || !Object.ReferenceEquals(first[0].Key, next[0].Key))
            throw new Exception("Value refresh mutated a published snapshot or rebuilt metadata");
        Array.Clear(data, 324, 128);
        Put(data, 324, System.Text.Encoding.Default.GetBytes("New label"));
        var renamed = decoder.Decode(data, data.Length, 1000);
        if (renamed[0].Label != "New label" || next[0].Label != "CPU Package")
            throw new Exception("Metadata changes were not detected");
        Put(data, 320, BitConverter.GetBytes(8u));
        if (decoder.Decode(data, data.Length, 1000)[0].Key == renamed[0].Key)
            throw new Exception("Changed sensor identity was reused");
        Put(data, 596, BitConverter.GetBytes(Double.NaN));
        if (decoder.Decode(data, data.Length, 1000).Count != 0)
            throw new Exception("Invalid value was published");
        bool stale = false;
        try
        {
            decoder.Decode(data, data.Length, 1016);
        }
        catch (IOException)
        {
            stale = true;
        }
        if (!stale)
            throw new Exception("Cached feed bypassed freshness checks");
        Put(data, 316, BitConverter.GetBytes(3u));
        bool invalid = false;
        try
        {
            decoder.Decode(data, data.Length, 1000);
        }
        catch (IOException)
        {
            invalid = true;
        }
        if (!invalid)
            throw new Exception("Cached feed accepted an invalid sensor index");
        if (!Object.ReferenceEquals(decoder.Buffer(628), decoder.Buffer(628)))
            throw new Exception("Read buffer was not reused");
        Put(data, 316, BitConverter.GetBytes(0u));
        Put(data, 596, BitConverter.GetBytes(42.0));
        Array.Resize(ref data, 944);
        Put(data, 40, BitConverter.GetBytes(2u));
        Put(data, 636, BitConverter.GetBytes(9u));
        Put(data, 640, System.Text.Encoding.Default.GetBytes("CPU fan"));
        Put(data, 896, System.Text.Encoding.Default.GetBytes("RPM"));
        Put(data, 912, BitConverter.GetBytes(960.0));
        var filtered = new HwInfoDecoder(r => r.Unit == "RPM");
        var fan = filtered.Decode(data, data.Length, 1000);
        if (fan.Count != 1 || fan[0].Value != 960)
            throw new Exception("Selected sensor filtering lost an RPM reading");
        Put(data, 596, BitConverter.GetBytes(43.0));
        if (!Object.ReferenceEquals(fan, filtered.Decode(data, data.Length, 1000)))
            throw new Exception("Unused values invalidated the selected sensor snapshot");
        Put(data, 912, BitConverter.GetBytes(971.0));
        if (filtered.Decode(data, data.Length, 1000)[0].Value != 971 || fan[0].Value != 960)
            throw new Exception("Selected value update was lost or mutated the previous snapshot");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (
                args.Length > 0
                && (
                    args[0] == "--live-dashboard"
                    || args[0] == "--live-libre-catalog"
                    || args[0] == "--live-bundled-hardware"
                    || args[0] == "--live-board-sensors"
                    || args[0] == "--live-board-trial"
                )
            )
            {
                if (args.Length != (args[0] == "--live-board-trial" ? 3 : 2))
                    throw new ArgumentException(
                        "Usage: MonitoringTests.exe --live-dashboard OUTPUT_DIRECTORY or --live-board-trial OUTPUT_DIRECTORY SAMPLE_COUNT"
                    );
                var native = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                App.VerifyLiveDashboard(
                    args[1],
                    args[0] != "--live-dashboard",
                    args[0] == "--live-bundled-hardware" || args[0] == "--live-board-sensors",
                    args[0] == "--live-board-sensors",
                    args[0] == "--live-board-trial" ? Int32.Parse(args[2]) : 0
                );
                native.Shutdown();
                return 0;
            }
            CheckDecoder();
            bool rejected = false;
            try
            {
                HwInfoFeed.Validate(1000, 48, 392, 10, 3968, 460, 1);
            }
            catch (IOException)
            {
                rejected = true;
            }
            if (!rejected)
                throw new Exception("Out-of-bounds sensor table accepted.");
            HwInfoFeed.Validate(1000, 48, 264, 1, 312, 316, 1);
            var sample = new MonitorSnapshot();
            sample.Sensors.Add(
                new SensorReading
                {
                    Sensor = "GPU [#0]: Test",
                    Label = "GPU Fan1",
                    Unit = "RPM",
                    Value = 0,
                }
            );
            sample.Sensors.Add(
                new SensorReading
                {
                    Sensor = "CPU [#0]: Test",
                    Label = "CPU Package",
                    Unit = "°C",
                    Value = 40,
                }
            );
            MonitoringSampler.FillSensors(sample, null, null);
            if (sample.CpuTemperature != 40 || sample.GpuFan.HasValue)
                throw new Exception("Sensor mapping invented a GPU cooling source.");
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.VerifyHardwareView();
            App.VerifyMonitoring(
                args.Length > 0 && args[0] != "-" ? args[0] : null,
                args.Length > 1 ? Int32.Parse(args[1]) : 0,
                args.Length > 2 ? Int32.Parse(args[2]) : 1240,
                args.Length > 3 ? Int32.Parse(args[3]) : 760,
                args.Length > 4 ? args[4] : "Monitoring"
            );
            application.Shutdown();
            Console.WriteLine(
                "PASS: sensor bounds, source mapping, native landing page and navigation, hidden timer gating, and live read-only sampling; no windows shown or cooling settings changed."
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
