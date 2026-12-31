using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly List<TextBlock> navigationLabels = new List<TextBlock>();
        int shellLayout = -1;

        void ConfigureShell()
        {
            Find<Image>("HeaderMark").Source = AppIcon.Mark(ThemeBrush("AccentBrush"));
            Find<Button>("HeaderScene").Click += (s, e) => ToggleTrayQuick();
            string[] ids = NavigationIds;
            for (int i = 0; i < ids.Length; i++)
            {
                var button = Find<Button>(ids[i]);
                button.Style = (Style)window.FindResource("NavigationButton");
                button.BorderThickness = new Thickness(0);
                button.MinHeight = 40;
                button.Margin = new Thickness(0, 0, 0, 3);
                string text = button.Content.ToString();
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(
                    new SidebarIcon
                    {
                        Kind = NavigationIcon(ids[i]),
                        Width = 20,
                        Height = 20,
                        VerticalAlignment = VerticalAlignment.Center,
                        IsActive = ids[i] == activeNavigation,
                    }
                );
                var label = new TextBlock
                {
                    Text = text,
                    FontSize = 13,
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                row.Children.Add(label);
                navigationLabels.Add(label);
                button.Content = row;
                button.ToolTip = text;
                System.Windows.Automation.AutomationProperties.SetName(button, text);
            }
            ConfigureSidebarTabs();
            Navigation(activeNavigation);
            Find<Button>("SidebarToggle").Click += (s, e) =>
            {
                settings.SidebarExpanded = !(settings.SidebarExpanded ?? window.ActualWidth >= 1080);
                shellLayout = -1;
                UpdateShellLayout(window.ActualWidth, window.ActualHeight);
                SaveSettings();
            };
            Find<Button>("WindowMinimize").Click += (s, e) => SystemCommands.MinimizeWindow(window);
            Find<Button>("WindowMaximize").Click += (s, e) => ToggleMaximize();
            Find<Button>("WindowClose").Click += (s, e) => window.Close();
            window.StateChanged += (s, e) =>
                Find<Button>("WindowMaximize").Content =
                    window.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            window.SizeChanged += (s, e) => UpdateShellLayout(window.ActualWidth, window.ActualHeight);
            UpdateShellLayout(window.Width, window.Height);
        }

        void ConfigureSidebarTabs()
        {
            if (settings.HiddenTabs == null)
                settings.HiddenTabs = new List<string>();
            var choices = Find<WrapPanel>("SidebarTabChoices");
            foreach (string id in NavigationIds)
            {
                if (id == "SettingsNav")
                    continue;
                string tab = id;
                var button = Find<Button>(tab);
                string title = (string)button.ToolTip;
                button.Visibility = settings.HiddenTabs.Contains(tab)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                var choice = new CheckBox
                {
                    Content = title,
                    IsChecked = button.Visibility == Visibility.Visible,
                    Margin = new Thickness(0, 6, 24, 6),
                };
                choice.Click += (sender, args) =>
                {
                    bool visible = choice.IsChecked == true;
                    settings.HiddenTabs.Remove(tab);
                    if (!visible)
                        settings.HiddenTabs.Add(tab);
                    button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    double width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
                    UpdateSidebarGroups(!(settings.SidebarExpanded ?? width >= 1080));
                    SaveSettings();
                };
                choices.Children.Add(choice);
            }
        }

        void UpdateSidebarGroups(bool collapsed)
        {
            bool computer = TabVisible("MonitoringNav") || TabVisible("SpecsNav") || TabVisible("DisplaysNav");
            bool controls = TabVisible("LightingNav") || TabVisible("AmbientNav")
                || TabVisible("MouseNav") || TabVisible("ScenesNav");
            bool connected = TabVisible("HomeAssistantNav");
            Find<TextBlock>("SidebarLabel").Visibility = GroupVisibility(computer && !collapsed);
            Find<TextBlock>("SidebarControlsLabel").Visibility = GroupVisibility(controls && !collapsed);
            Find<TextBlock>("SidebarConnectionsLabel").Visibility = GroupVisibility(connected && !collapsed);
            Find<Border>("SidebarDivider").Visibility = GroupVisibility(computer && controls);
            Find<Border>("SidebarConnectionsDivider").Visibility = GroupVisibility(connected && (computer || controls));
        }

        bool TabVisible(string id)
        {
            return Find<Button>(id).Visibility == Visibility.Visible;
        }

        static Visibility GroupVisibility(bool visible)
        {
            return visible ? Visibility.Visible : Visibility.Collapsed;
        }

        IntPtr ShellHitTest(int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x84)
            {
                long packed = lParam.ToInt64();
                var point = window.PointFromScreen(
                    new Point((short)(packed & 65535), (short)((packed >> 16) & 65535))
                );
                var button = Find<Button>("WindowMaximize");
                if (button.ActualWidth > 0)
                {
                    var rect = button
                        .TransformToAncestor(window)
                        .TransformBounds(new Rect(button.RenderSize));
                    if (rect.Contains(point))
                    {
                        handled = true;
                        return new IntPtr(9);
                    }
                }
            }
            if ((message == 0xA1 || message == 0xA2) && wParam.ToInt32() == 9)
            {
                handled = true;
                if (message == 0xA2)
                    ToggleMaximize();
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }

        void ToggleMaximize()
        {
            if (window.WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(window);
            else
                SystemCommands.MaximizeWindow(window);
        }

        internal void UpdateShellLayout(double width, double height)
        {
            bool small = width < 1080,
                tight = height < 620,
                dense = height < 740,
                collapsed = !(settings.SidebarExpanded ?? width >= 1080);
            double side = collapsed ? 60 : 196,
                content = width - side - (small ? 32 : 48);
            bool editorial = IsEditorialMonitoring;
            bool processorStack = content < (editorial ? 620 : 660),
                middleStack = content < (editorial ? 680 : 760);
            int mode =
                (small ? 1 : 0)
                | (tight ? 2 : 0)
                | (processorStack ? 4 : 0)
                | (middleStack ? 8 : 0)
                | (content < 760 ? 16 : 0)
                | (dense ? 32 : 0)
                | (collapsed ? 64 : 0)
                | (content < 900 ? 128 : 0);
            monitorContentWidth = content;
            monitorAutoDense = dense;
            if (mode != shellLayout)
            {
                shellLayout = mode;
                Find<Grid>("ShellBody").ColumnDefinitions[0].Width = new GridLength(side);
                Find<Border>("Sidebar").Padding = collapsed
                    ? new Thickness(tight ? 0 : 7, 18, tight ? 0 : 7, 14)
                    : new Thickness(12, 18, 12, 18);
                foreach (var label in navigationLabels)
                    label.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
                foreach (string name in NavigationIds)
                {
                    var button = Find<Button>(name);
                    button.Padding = collapsed
                        ? new Thickness(6, 8, 6, 8)
                        : new Thickness(8, dense ? 7 : 9, 5, dense ? 7 : 9);
                    button.Uid = collapsed ? "compact" : "expanded";
                    button.HorizontalContentAlignment = collapsed
                        ? HorizontalAlignment.Center
                        : HorizontalAlignment.Left;
                }
                Find<Border>("SidebarDivider").Margin = collapsed
                    ? new Thickness(5, 10, 5, 10)
                    : new Thickness(8, dense ? 10 : 14, 8, dense ? 10 : 14);
                UpdateDashboardSceneHeader();
                Find<TextBlock>("PageTitle").Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
                Find<Grid>("ContentRoot").Margin = small
                    ? new Thickness(16, 12, 16, 12)
                    : new Thickness(24, 18, 24, 16);
                var toggle = Find<Button>("SidebarToggle");
                toggle.HorizontalAlignment = collapsed
                    ? HorizontalAlignment.Stretch
                    : HorizontalAlignment.Left;
                toggle.Width = collapsed ? Double.NaN : 36;
                toggle.ToolTip = collapsed ? "Expand sidebar" : "Collapse sidebar";
                System.Windows.Automation.AutomationProperties.SetName(toggle, (string)toggle.ToolTip);
                foreach (var card in monitorCards)
                    card.Padding = new Thickness(small ? 12 : 16);
                if (monitorProcessorGrid != null)
                {
                    monitorProcessorGrid.RowDefinitions.Clear();
                    monitorProcessorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    if (processorStack)
                        monitorProcessorGrid.RowDefinitions.Add(
                            new RowDefinition { Height = GridLength.Auto }
                        );
                    Grid.SetColumn(monitorGpuCard, processorStack ? 0 : 2);
                    Grid.SetRow(monitorGpuCard, processorStack ? 1 : 0);
                    Grid.SetColumnSpan(monitorCpuCard, processorStack ? 3 : 1);
                    Grid.SetColumnSpan(monitorGpuCard, processorStack ? 3 : 1);
                    monitorGpuCard.Margin = processorStack ? new Thickness(0, 12, 0, 0) : new Thickness(0);
                    monitorMiddleGrid.RowDefinitions.Clear();
                    monitorMiddleGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    if (middleStack)
                        monitorMiddleGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    monitorMiddleGrid.ColumnDefinitions[4].Width = middleStack
                        ? new GridLength(0)
                        : new GridLength(1.2, GridUnitType.Star);
                    monitorMiddleGrid.ColumnDefinitions[3].Width = new GridLength(middleStack ? 0 : 14);
                    Grid.SetColumn(monitorStorageCard, middleStack ? 0 : 4);
                    Grid.SetRow(monitorStorageCard, middleStack ? 1 : 0);
                    Grid.SetColumnSpan(monitorStorageCard, middleStack ? 3 : 1);
                    monitorStorageCard.Margin = middleStack ? new Thickness(0, 12, 0, 0) : new Thickness(0);
                    foreach (var pair in monitorGaugeHosts)
                    {
                        int size = pair.Key == "Memory" || pair.Key == "StorageUsed"
                            ? (small ? 86 : 90) : (small ? 94 : 100);
                        pair.Value.Width = pair.Value.Height = size;
                        monitorMeters[pair.Key].Width = monitorMeters[pair.Key].Height = size;
                        monitorText[pair.Key].FontSize = small ? 25 : 29;
                    }
                    foreach (var row in monitorProcessorRows.Values)
                        row.ColumnDefinitions[0].Width = new GridLength(small ? 104 : 116);
                }
                ApplyMonitorDensity(DashboardUsesCompactDensity);
            }
            LayoutLightingPage(content);
            UpdateSidebarGroups(collapsed);
            Find<Border>("SidebarConnectionsDivider").Margin = collapsed
                ? new Thickness(5, 10, 5, 10)
                : new Thickness(8, dense ? 10 : 14, 8, dense ? 10 : 14);
        }

        void LayoutLightingPage(double content)
        {
            // Keep the original side-by-side device list and colour controls at every
            // supported window size. Each column scrolls within the available page height.
            var page = Find<Grid>("LightingPage");
            page.Height = Double.NaN;
            if (page.RowDefinitions.Count != 1)
            {
                page.RowDefinitions.Clear();
                page.RowDefinitions.Add(new RowDefinition());
            }
            double left =
                content < 650 ? 180
                : content < 900 ? 230
                : 260;
            page.ColumnDefinitions[0].Width = new GridLength(left);
            page.ColumnDefinitions[1].Width = new GridLength(content < 650 ? 14 : 20);
            page.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            var devices = Find<Grid>("LightingDevices");
            devices.Height = Double.NaN;
            devices.Margin = new Thickness(0);
            Find<ScrollViewer>("DeviceScroll").MaxHeight = Double.PositiveInfinity;
            var controls = Find<ScrollViewer>("LightingControlsScroll");
            Grid.SetColumn(controls, 2);
            Grid.SetRow(controls, 0);
            bool narrow = content - left - 20 < 390;
            Find<Border>("LightingColourCard").Padding = narrow
                ? new Thickness(14)
                : new Thickness(22, 18, 22, 18);
            Find<Grid>("LightingColourLayout").ColumnDefinitions[0].Width = new GridLength(
                narrow ? 128 : 185
            );
            var wheel = Find<Viewbox>("LightingWheelView");
            wheel.MaxWidth = wheel.MaxHeight = narrow ? 122 : 170;
        }
    }
}
