using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed partial class App
    {
        ScrollViewer systemSpecsPage;
        StackPanel systemSpecsItems;
        TextBlock systemSpecsStatus;
        Button systemSpecsRefresh;
        SystemSpecInventory systemSpecsInventory;
        bool systemSpecsLoading;

        void ConfigureSystemSpecs()
        {
            ConfigureInventoryRefresh();
            var body = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var intro = new StackPanel();
            intro.Children.Add(MonitorLabel("System specs", 20));
            var note = MonitorLabel("Your hardware, firmware and Windows configuration.", 12);
            note.Foreground = MonitorMuted;
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 6, 12, 0);
            intro.Children.Add(note);
            header.Children.Add(intro);
            systemSpecsRefresh = new Button
            {
                Content = "Refresh specs",
                FontSize = 11,
                Padding = new Thickness(10, 7, 10, 7),
                VerticalAlignment = VerticalAlignment.Top,
            };
            systemSpecsRefresh.Click += async (s, e) => await LoadSystemSpecs(true);
            Grid.SetColumn(systemSpecsRefresh, 1);
            header.Children.Add(systemSpecsRefresh);
            body.Children.Add(header);
            systemSpecsStatus = MonitorLabel("Reading Windows hardware inventory…", 11);
            systemSpecsStatus.Foreground = MonitorMuted;
            systemSpecsStatus.TextWrapping = TextWrapping.Wrap;
            systemSpecsStatus.Margin = new Thickness(0, 0, 0, 16);
            body.Children.Add(systemSpecsStatus);
            var inventoryNote = MonitorLabel(
                "Windows reports firmware configuration and device identities. Hardware changes, resume and Refresh specs renew the cached snapshot.",
                11
            );
            inventoryNote.Foreground = MonitorMuted;
            inventoryNote.TextWrapping = TextWrapping.Wrap;
            inventoryNote.Margin = new Thickness(0, 8, 0, 12);
            body.Children.Add(
                new Expander
                {
                    Header = "About this inventory",
                    Content = inventoryNote,
                    Foreground = window.Foreground,
                    Margin = new Thickness(0, 0, 0, 16),
                }
            );
            systemSpecsItems = new StackPanel();
            body.Children.Add(systemSpecsItems);
            systemSpecsPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = body,
                Visibility = Visibility.Collapsed,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(systemSpecsPage, 1);
            Grid.SetRowSpan(systemSpecsPage, 3);
            Find<Grid>("ContentRoot").Children.Add(systemSpecsPage);
            Find<Button>("SpecsNav").Click += (s, e) => SystemSpecsPage();
        }

        async void SystemSpecsPage()
        {
            HideMonitoring();
            HideAmbient();
            Find<Grid>("LightingPage").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("LightingScroll").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("MousePage").Visibility = Visibility.Collapsed;
            Find<ScrollViewer>("SettingsPage").Visibility = Visibility.Collapsed;
            foreach (string id in new[] { "LightingStatus", "ApplyBar", "MouseApplyBar" })
                Find<Border>(id).Visibility = Visibility.Collapsed;
            systemSpecsPage.Visibility = Visibility.Visible;
            Navigation("SpecsNav");
            Find<TextBlock>("PageTitle").Text = "Hardware details, kept close.";
            await LoadSystemSpecs(false);
        }

        void HideSystemSpecs()
        {
            if (systemSpecsPage != null)
                systemSpecsPage.Visibility = Visibility.Collapsed;
        }

        bool monitoringSuspended;
        int inventoryGeneration;
        bool inventoryReadCompleted;
        readonly DispatcherTimer inventoryDebounce = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(800),
        };

        void ConfigureInventoryRefresh()
        {
            window.SourceInitialized += (s, e) =>
                HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(InventoryMessage);
            window.Closed += (s, e) => inventoryDebounce.Stop();
            inventoryDebounce.Tick += async (s, e) =>
            {
                inventoryDebounce.Stop();
                if (diagnosticView != null)
                    diagnosticView.RefreshPointers();
                if (InventoryVisible)
                    await LoadSystemSpecs(false);
            };

            window.IsVisibleChanged += (s, e) => EnsureVisibleInventory();
            window.StateChanged += (s, e) => EnsureVisibleInventory();
        }

        bool InventoryVisible
        {
            get
            {
                return !quitting
                    && !monitoringSuspended
                    && window.Opacity > 0
                    && window.IsVisible
                    && window.WindowState != WindowState.Minimized
                    && (
                        MonitoringActive
                        || (systemSpecsPage != null && systemSpecsPage.Visibility == Visibility.Visible)
                    );
            }
        }

        async void EnsureVisibleInventory()
        {
            if (InventoryVisible && systemSpecsInventory == null && !inventoryDebounce.IsEnabled)
                await LoadSystemSpecs(false);
        }

        IntPtr InventoryMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != 0x219 && message != 0x218)
                return IntPtr.Zero;
            long change = wParam.ToInt64();
            if (message == 0x218 && change == 4)
            {
                monitoringSuspended = true;
                MonitoringVisibility();
                return IntPtr.Zero;
            }
            if (
                (message == 0x219 && (change == 7 || change == 0x8000 || change == 0x8004))
                || (message == 0x218 && (change == 7 || change == 18))
            )
            {
                inventoryGeneration++;
                inventoryReadCompleted = false;
                systemSpecsInventory = null;
                if (diagnosticView != null)
                    diagnosticView.WaitForInventory();
                if (systemSpecsPage.Visibility == Visibility.Visible)
                {
                    systemSpecsItems.Children.Clear();
                    systemSpecsStatus.Text = "Hardware changed · refreshing inventory…";
                }
                renderedDisks = detailRenderedDisks = null;
                inventoryDebounce.Stop();
                if (message == 0x218)
                {
                    monitoringSuspended = false;
                    MonitoringVisibility();
                }
                if (InventoryVisible)
                    inventoryDebounce.Start();
            }
            return IntPtr.Zero;
        }

        async Task LoadSystemSpecs(bool refresh, Func<SystemSpecInventory> read = null)
        {
            if (refresh)
            {
                inventoryGeneration++;
                inventoryReadCompleted = false;
                systemSpecsInventory = null;
                if (diagnosticView != null)
                    diagnosticView.WaitForInventory();
                systemSpecsItems.Children.Clear();
            }
            if (systemSpecsInventory != null)
            {
                if (systemSpecsPage.Visibility == Visibility.Visible)
                    RenderSystemSpecs();
                return;
            }
            if (systemSpecsLoading || quitting)
                return;
            systemSpecsLoading = true;
            systemSpecsRefresh.IsEnabled = false;
            systemSpecsStatus.Text = "Reading Windows hardware inventory…";
            int generation = inventoryGeneration;
            SystemSpecInventory acquired = null;
            try
            {
                acquired = await Task.Run(read ?? SystemSpecInventory.Read).ConfigureAwait(false);
            }
            catch
            { /* Preserve basic counters when Windows inventory providers fail. */
            }
            if (window.Dispatcher.HasShutdownStarted)
                return;
            await window.Dispatcher.InvokeAsync(() =>
            {
                systemSpecsLoading = false;
                if (quitting)
                    return;
                systemSpecsRefresh.IsEnabled = true;
                if (generation != inventoryGeneration)
                {
                    if (!inventoryDebounce.IsEnabled)
                        EnsureVisibleInventory();
                    return;
                }
                inventoryReadCompleted = true;
                if (acquired == null)
                {
                    systemSpecsStatus.Text = "Windows hardware inventory is unavailable. Try Refresh specs.";
                    return;
                }
                systemSpecsInventory = acquired;
                renderedDisks = detailRenderedDisks = null;
                if (systemSpecsPage.Visibility == Visibility.Visible)
                    RenderSystemSpecs();
            });
        }

        string VolumeCaption(string letter)
        {
            string model = systemSpecsInventory == null ? null : systemSpecsInventory.Storage.Model(letter);
            return model == null ? letter : letter + " · " + model;
        }

        string activeGpuIdentity,
            activeGpuLoadSource;

        void ApplyHardwareInventory(MonitorSnapshot sample)
        {
            var inventory = systemSpecsInventory;
            string gpuIdentity = sample.GpuName;
            if (inventory != null)
            {
                if (
                    !String.IsNullOrEmpty(inventory.CpuModel)
                    && (inventory.ProcessorCount == 1 || sample.CpuName == "Processor")
                )
                    sample.CpuName = inventory.CpuModel;
                var selected = inventory.DashboardAdapter;
                if (selected != null)
                {
                    bool matched = GraphicsAdapterInfo.MatchesSensor(
                        inventory.Adapters,
                        selected,
                        sample.GpuName
                    );
                    bool hasLuid = false,
                        hasModelOnly = false,
                        wrongLuid = false;
                    foreach (var sensor in sample.Sensors)
                        if (sensor.IsGpuMetric && sensor.HasValidValue)
                        {
                            if (sensor.IsLuidBound || sensor.Provider == WddmSensorSource.Provider)
                            {
                                if (
                                    String.Equals(
                                        sensor.Device,
                                        selected.Luid,
                                        StringComparison.OrdinalIgnoreCase
                                    )
                                )
                                    hasLuid = true;
                                else
                                    wrongLuid = true;
                            }
                            else
                                hasModelOnly = true;
                        }
                    matched = !wrongLuid && (hasLuid || matched) && (!hasModelOnly || matched);
                    if (!matched)
                    {
                        sample.Gpu =
                            sample.GpuTemperature =
                            sample.GpuClock =
                            sample.GpuHotspot =
                            sample.GpuMemoryClock =
                                null;
                        sample.GpuPower = sample.GpuMemoryAllocated = sample.GpuMemoryTotal = null;
                        sample.GpuLoadSource =
                            sample.GpuClockSource =
                            sample.GpuTemperatureSource =
                            sample.GpuHotspotSource =
                                null;
                        if (!sample.GpuFanIsChassis && String.IsNullOrEmpty(settings.GpuFanSensor))
                        {
                            sample.GpuFan = null;
                            sample.GpuFanSource = null;
                        }
                    }
                    sample.GpuName = selected.Name;
                    gpuIdentity = selected.Luid;
                    double load;
                    if (
                        sample.GpuAdapterLoads != null
                        && sample.GpuAdapterLoads.TryGetValue(selected.Luid, out load)
                    )
                    {
                        sample.Gpu = load;
                        sample.GpuLoadSource = "Windows GPU Engine · busiest engine on this adapter";
                    }
                }
                else if (sample.GpuName == "Graphics" && !String.IsNullOrEmpty(inventory.WmiGraphicsCaption))
                {
                    sample.GpuName = inventory.WmiGraphicsCaption;
                }
                var clock = inventory.CanDoubleMemoryClock
                    ? sample.Sensors.FirstOrDefault(r =>
                        r.Metric == SensorMetric.MemoryClock && r.Unit == "MHz" && r.Value > 0
                    )
                    : null;
                sample.MemoryDataRate = clock == null ? inventory.ConfiguredRate : (double?)(2 * clock.Value);
                sample.MemoryDataRateSource = clock == null ? "Firmware configuration" : "Live DDR clock × 2";
            }
            if (!String.Equals(gpuIdentity, activeGpuIdentity, StringComparison.OrdinalIgnoreCase))
            {
                foreach (
                    var history in detailHistories.Where(p =>
                        p.Key.StartsWith("Gpu", StringComparison.Ordinal)
                    )
                )
                    history.Value.Clear();
                activeGpuIdentity = gpuIdentity;
            }
            else if (activeGpuLoadSource != sample.GpuLoadSource && detailHistories.ContainsKey("Gpu"))
            {
                detailHistories["Gpu"].Clear();
            }
            activeGpuLoadSource = sample.GpuLoadSource;
        }

        void RenderSystemSpecs()
        {
            if (systemSpecsInventory == null)
                return;
            systemSpecsItems.Children.Clear();
            foreach (var category in systemSpecsInventory.Items.GroupBy(i => i.Category))
            {
                var title = MonitorLabel(category.Key, 15);
                title.Margin = new Thickness(0, 4, 0, 10);
                systemSpecsItems.Children.Add(title);
                foreach (var item in category)
                {
                    var panel = new StackPanel();
                    var name = MonitorLabel(item.Name, 14);
                    name.TextWrapping = TextWrapping.Wrap;
                    panel.Children.Add(name);
                    foreach (var field in item.Fields)
                    {
                        var line = new Grid { Margin = new Thickness(0, 9, 0, 0) };
                        line.ColumnDefinitions.Add(
                            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
                        );
                        line.ColumnDefinitions.Add(
                            new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) }
                        );
                        var label = MonitorLabel(field.Key, 11);
                        label.Foreground = MonitorMuted;
                        label.TextWrapping = TextWrapping.Wrap;
                        label.Margin = new Thickness(0, 0, 12, 0);
                        line.Children.Add(label);
                        var value = MonitorLabel(field.Value, 12);
                        value.TextWrapping = TextWrapping.Wrap;
                        Grid.SetColumn(value, 1);
                        line.Children.Add(value);
                        panel.Children.Add(line);
                    }
                    systemSpecsItems.Children.Add(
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
            systemSpecsStatus.Text =
                "Windows-reported inventory · refreshed "
                + systemSpecsInventory.ReadAt.ToString("t")
                + " · cached snapshot"
                + (
                    systemSpecsInventory.Unavailable.Count > 0
                        ? "\nUnavailable: " + String.Join(", ", systemSpecsInventory.Unavailable.Distinct())
                        : ""
                );
        }
    }
}
