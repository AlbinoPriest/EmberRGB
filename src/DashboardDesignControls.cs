using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EmberRGB
{
    public sealed partial class App
    {
        Ellipse dashboardLiveDot;
        TextBlock dashboardLiveLabel;
        Tuple<bool, bool> previousDashboardLayout;
        bool ShowDashboardTrends { get { return !settings.HideDashboardTrends; } }

        void UpdateDashboardSceneHeader()
        {
            var button = Find<Button>("HeaderScene");
            bool dashboard = activeNavigation == "MonitoringNav" && monitoringDetailPage == null;
            button.Visibility = dashboard ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("HeaderContext").Visibility = dashboard ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("HeaderContextDivider").Visibility = dashboard ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("HeaderSceneLabel").Text = String.IsNullOrEmpty(activeScene) ? "Scene · None" : "Scene · " + activeScene;
            Find<Ellipse>("HeaderSceneDot").Fill = ThemeBrush(String.IsNullOrEmpty(activeScene) ? "MutedBrush" : "AccentBrush");
        }

        FrameworkElement DashboardLiveBadge()
        {
            dashboardLiveDot = new Ellipse
            {
                Height = 6, Width = 6, Margin = new Thickness(12, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            dashboardLiveLabel = MonitorLabel("Live", 11);
            dashboardLiveLabel.VerticalAlignment = VerticalAlignment.Center;
            dashboardLiveLabel.Foreground = MonitorMuted;
            UpdateDashboardLiveBadge();
            return QuickRow(dashboardLiveDot, dashboardLiveLabel);
        }

        void UpdateDashboardLiveBadge()
        {
            dashboardLiveDot.Fill = dashboardReadingsPaused ? ThemeBrush("AccentBrush") : Brushes.DarkSeaGreen;
            dashboardLiveLabel.Text = dashboardReadingsPaused ? "Paused" : "Live";
            if (IsTraceMonitoring && traceCpu != null)
                RefreshTraceLegend();
        }

        void LayoutDashboardProcessors()
        {
            bool stacked = monitorProcessorGrid.RowDefinitions.Count > 1;
            var first = settings.DashboardGpuFirst ? monitorGpuCard : monitorCpuCard;
            var second = settings.DashboardGpuFirst ? monitorCpuCard : monitorGpuCard;
            Grid.SetRow(first, 0);
            Grid.SetColumn(first, 0);
            Grid.SetRow(second, stacked ? 1 : 0);
            Grid.SetColumn(second, stacked ? 0 : 2);
            first.Margin = new Thickness(0);
            second.Margin = new Thickness(0, stacked ? (IsEditorialMonitoring ? 1 : 10) : 0, 0, 0);
            LayoutTraceSummaries(stacked);
        }

        void RefreshDashboardTrends()
        {
            for (int i = 0; i < slotTrends.Length; i++)
            {
                var chart = slotTrends[i];
                if (chart == null)
                    continue;
                var last = chart.History.SampleAtFraction(1);
                chart.Visibility = ShowDashboardTrends && last != null && last.Value.HasValue
                    ? Visibility.Visible : Visibility.Collapsed;
                if (chart.Visibility == Visibility.Visible)
                    chart.Refresh();
            }
        }

        void SetDashboardLayout(bool gpuFirst, bool hideTrends, bool recordUndo)
        {
            if (recordUndo)
                previousDashboardLayout = Tuple.Create(settings.DashboardGpuFirst, settings.HideDashboardTrends);
            settings.DashboardGpuFirst = gpuFirst;
            settings.HideDashboardTrends = hideTrends;
            LayoutDashboardProcessors();
            RefreshDashboardTrends();
            if (window.IsVisible)
                PlayDesignEntrance(IsTraceMonitoring ? tracePanel : processorPanel, 0, 4, 275, startOpacity: .74);
            SaveSettings();
        }

        void OpenDashboardOptions(Button anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var order = new MenuItem { Header = "GPU card first", IsCheckable = true, IsChecked = settings.DashboardGpuFirst };
            var trends = new MenuItem { Header = "Show metric sparklines", IsCheckable = true, IsChecked = ShowDashboardTrends };
            order.Click += (s, e) => SetDashboardLayout(order.IsChecked, settings.HideDashboardTrends, true);
            trends.Click += (s, e) => SetDashboardLayout(settings.DashboardGpuFirst, !trends.IsChecked, true);
            menu.Items.Add(order);
            menu.Items.Add(trends);
            for (int i = 0; i < slotPickers.Length; i++)
            {
                int slot = i;
                var metric = new MenuItem { Header = "Choose metric " + (slot + 1) };
                metric.Click += (s, e) => window.Dispatcher.BeginInvoke(new Action(() => ShowSlotPicker(slot)));
                menu.Items.Add(metric);
            }
            menu.Items.Add(new Separator());
            var undo = new MenuItem { Header = "Undo layout change", IsEnabled = previousDashboardLayout != null };
            undo.Click += (s, e) =>
            {
                var previous = previousDashboardLayout;
                previousDashboardLayout = null;
                if (previous != null)
                    SetDashboardLayout(previous.Item1, previous.Item2, false);
            };
            menu.Items.Add(undo);
            anchor.ContextMenu = menu;
            menu.IsOpen = true;
        }
    }
}
