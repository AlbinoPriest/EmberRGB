using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EmberRGB
{
    public sealed partial class App
    {
        Ellipse dashboardLiveDot;
        TextBlock dashboardLiveLabel;
        readonly Dictionary<string, DashboardLayoutPreference> dashboardUndo =
            new Dictionary<string, DashboardLayoutPreference>();
        static readonly DashboardLayoutPreference DefaultDashboardPreference = new DashboardLayoutPreference();
        static readonly string[] DashboardDensityOptions = { "Automatic", "Compact", "Comfortable" };
        Border monitorMemoryCard, monitorNetworkCard;
        StackPanel dashboardRoot;
        Border dashboardEditor;
        Button dashboardEditButton;
        DashboardCardPanel dashboardCards;
        string[] shownDashboardOrder;
        DashboardCard[] dashboardCardSlots;
        string arrangedDashboardDesign;
        DashboardLayoutPreference arrangedDashboardPreference;

        sealed class DashboardCard
        {
            public string Key, Label;
            public Border View;
            public Panel Home;
            public int HomeIndex;
            public Thickness HomeMargin;
        }

        DashboardLayoutPreference DashboardPreference
        {
            get
            {
                DashboardLayoutPreference value;
                return settings.DashboardLayouts != null
                    && settings.DashboardLayouts.TryGetValue(DashboardDesign(settings.MonitoringLayout), out value)
                    && value != null ? value : DefaultDashboardPreference;
            }
        }

        bool DashboardGpuFirst { get { return DashboardPreference.GpuFirst ?? settings.DashboardGpuFirst; } }
        bool ShowDashboardTrends { get { return !(DashboardPreference.HideTrends ?? settings.HideDashboardTrends); } }
        bool DashboardUsesCompactDensity
        {
            get
            {
                string density = DashboardPreference.Density;
                return density == "Compact" || (density != "Comfortable" && monitorAutoDense);
            }
        }

        void ConfigureDashboardCards(StackPanel root)
        {
            dashboardRoot = root;
            dashboardCards = new DashboardCardPanel { FullWidthCards = new UIElement[] { tracePanel, monitorAppsCard } };
            dashboardCardSlots = new[]
            {
                RegisterDashboardCard("Cpu", "CPU", monitorCpuCard),
                RegisterDashboardCard("Gpu", "GPU", monitorGpuCard),
                RegisterDashboardCard("Trace", "Processor chart and summaries", tracePanel),
                RegisterDashboardCard("Metric1", "Metric slot 1", monitorPowerCard),
                RegisterDashboardCard("Metric2", "Metric slot 2", monitorWaterCard),
                RegisterDashboardCard("Memory", "Memory", monitorMemoryCard),
                RegisterDashboardCard("Network", "Network", monitorNetworkCard),
                RegisterDashboardCard("Storage", "Storage", monitorStorageCard),
                RegisterDashboardCard("Apps", "Top apps", monitorAppsCard),
            };
            root.Children.Add(dashboardCards);
        }

        static DashboardCard RegisterDashboardCard(string key, string label, Border view)
        {
            var home = (Panel)view.Parent;
            return new DashboardCard { Key = key, Label = label, View = view, Home = home,
                HomeIndex = home.Children.IndexOf(view), HomeMargin = view.Margin };
        }

        string[] DefaultDashboardCardOrder()
        {
            var processors = IsTraceMonitoring ? new[] { "Trace" }
                : DashboardGpuFirst ? new[] { "Gpu", "Cpu" } : new[] { "Cpu", "Gpu" };
            return processors.Concat(new[] { "Metric1", "Metric2", "Memory", "Network", "Storage", "Apps" }).ToArray();
        }

        string[] DashboardCardOrder(string[] saved)
        {
            var defaults = DefaultDashboardCardOrder();
            return saved == null ? defaults : saved.Where(defaults.Contains).Concat(defaults).Distinct().ToArray();
        }

        void ArrangeDashboardCards()
        {
            if (dashboardCards == null)
                return;
            var design = DashboardDesign(settings.MonitoringLayout);
            var preference = DashboardPreference;
            if (design == arrangedDashboardDesign && preference == arrangedDashboardPreference)
                return;
            arrangedDashboardDesign = design;
            arrangedDashboardPreference = preference;
            var order = DashboardCardOrder(preference.Cards);
            bool custom = !order.SequenceEqual(DefaultDashboardCardOrder());
            if (custom && shownDashboardOrder != null && shownDashboardOrder.SequenceEqual(order))
                return;

            foreach (var card in dashboardCardSlots)
            {
                if (card.View.Parent != dashboardCards)
                    continue;
                dashboardCards.Children.Remove(card.View);
                int index = card.HomeIndex + (card.Home == dashboardRoot && dashboardEditor != null ? 1 : 0);
                card.Home.Children.Insert(Math.Min(index, card.Home.Children.Count), card.View);
                card.View.Margin = card.HomeMargin;
            }
            if (traceModes.Parent == traceScope)
            {
                traceScope.Children.Remove(traceModes);
                dashboardHeadingLeft.Children.Add(traceModes);
                traceModes.Margin = new Thickness(12, 0, 0, 0);
            }
            shownDashboardOrder = null;
            if (!custom)
                return;
            foreach (var key in order)
            {
                var card = dashboardCardSlots.First(slot => slot.Key == key);
                card.Home.Children.Remove(card.View);
                dashboardCards.Children.Add(card.View);
            }
            if (IsTraceMonitoring)
            {
                dashboardHeadingLeft.Children.Remove(traceModes);
                traceScope.Children.Insert(0, traceModes);
                traceModes.Margin = new Thickness(0, 0, 0, 6);
            }
            shownDashboardOrder = order;
        }

        void StyleArrangedDashboardCards()
        {
            if (shownDashboardOrder == null)
                return;
            processorPanel.Visibility = secondaryPanel.Visibility = monitorEnvironment.Visibility = Visibility.Collapsed;
            dashboardCards.Gap = monitorDense ? 7 : 12;
            dashboardCards.Margin = new Thickness(0, 0, 8, 0);
            foreach (Border card in dashboardCards.Children)
            {
                card.Margin = new Thickness(0);
                if (IsEditorialMonitoring)
                {
                    card.Background = ThemeBrush("SurfaceBrush");
                    card.CornerRadius = new CornerRadius(10);
                    card.Padding = new Thickness(12, monitorDense ? 7 : 12, 12, monitorDense ? 7 : 12);
                }
            }
        }

        void UpdateDashboardSceneHeader()
        {
            if (window == null)
                return;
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
            bool gpuFirst = DashboardGpuFirst;
            var first = gpuFirst ? monitorGpuCard : monitorCpuCard;
            var second = gpuFirst ? monitorCpuCard : monitorGpuCard;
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

        void SetDashboardLayout(DashboardLayoutPreference value, bool recordUndo)
        {
            string design = DashboardDesign(settings.MonitoringLayout);
            if (recordUndo)
                dashboardUndo[design] = DashboardPreference;
            if (settings.DashboardLayouts == null)
                settings.DashboardLayouts = new Dictionary<string, DashboardLayoutPreference>();
            settings.DashboardLayouts[design] = value;
            ApplyMonitorDensity(DashboardUsesCompactDensity);
            SaveSettings();
        }

        void OpenDashboardOptions(Button anchor)
        {
            if (dashboardEditor != null)
            {
                dashboardEditor.BringIntoView();
                return;
            }
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var arrange = new MenuItem { Header = "Arrange cards and density…" };
            arrange.Click += (s, e) => window.Dispatcher.BeginInvoke(new Action(OpenDashboardEditor));
            menu.Items.Add(arrange);
            var current = DashboardPreference;
            if (IsTraceMonitoring)
            {
                var order = new MenuItem { Header = "GPU summary first", IsCheckable = true, IsChecked = DashboardGpuFirst };
                order.Click += (s, e) => SetDashboardLayout(new DashboardLayoutPreference
                {
                    Cards = current.Cards, Density = current.Density, GpuFirst = order.IsChecked, HideTrends = current.HideTrends,
                }, true);
                menu.Items.Add(order);
            }
            var trends = new MenuItem { Header = "Show metric sparklines", IsCheckable = true, IsChecked = ShowDashboardTrends };
            trends.Click += (s, e) => SetDashboardLayout(new DashboardLayoutPreference
            {
                Cards = current.Cards, Density = current.Density, GpuFirst = current.GpuFirst, HideTrends = !trends.IsChecked,
            }, true);
            menu.Items.Add(trends);
            for (int i = 0; i < slotPickers.Length; i++)
            {
                int slot = i;
                var metric = new MenuItem { Header = "Choose metric " + (slot + 1) };
                metric.Click += (s, e) => window.Dispatcher.BeginInvoke(new Action(() => ShowSlotPicker(slot)));
                menu.Items.Add(metric);
            }
            menu.Items.Add(new Separator());
            string design = DashboardDesign(settings.MonitoringLayout);
            var undo = new MenuItem { Header = "Undo layout change", IsEnabled = dashboardUndo.ContainsKey(design) };
            undo.Click += (s, e) =>
            {
                DashboardLayoutPreference previous;
                if (dashboardUndo.TryGetValue(design, out previous))
                {
                    dashboardUndo.Remove(design);
                    SetDashboardLayout(previous, false);
                }
            };
            menu.Items.Add(undo);
            anchor.ContextMenu = menu;
            menu.IsOpen = true;
        }

        void OpenDashboardEditor()
        {
            if (dashboardEditor != null)
            {
                dashboardEditor.BringIntoView();
                return;
            }
            var current = DashboardPreference;
            var order = DashboardCardOrder(current.Cards).ToList();
            var content = new StackPanel();
            var rows = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            var density = new ComboBox { ItemsSource = DashboardDensityOptions, Width = 135,
                SelectedItem = DashboardDensityOptions.Contains(current.Density) ? current.Density : "Automatic" };
            AutomationProperties.SetName(density, "Dashboard density");
            content.Children.Add(QuickHeader(MonitorLabel("Dashboard density", 13), density));
            content.Children.Add(rows);
            var reset = new Button { Content = "Restore defaults" };
            var cancel = new Button { Content = "Cancel", Margin = new Thickness(6, 0, 0, 0) };
            var apply = new Button { Content = "Save layout", Margin = new Thickness(6, 0, 0, 0),
                Background = ThemeBrush("SelectionBrush") };
            content.Children.Add(QuickHeader(reset, QuickRow(cancel, apply)));
            Action<string, int> draw = null;
            draw = (focusKey, direction) =>
            {
                rows.Children.Clear();
                for (int i = 0; i < order.Count; i++)
                {
                    int index = i;
                    string key = order[i];
                    string label = dashboardCardSlots.First(card => card.Key == key).Label;
                    var up = new Button { Content = "↑", IsEnabled = index > 0, MinWidth = 34, Padding = new Thickness(6, 3, 6, 3) };
                    var down = new Button { Content = "↓", IsEnabled = index + 1 < order.Count,
                        MinWidth = 34, Padding = up.Padding, Margin = new Thickness(5, 0, 0, 0) };
                    AutomationProperties.SetName(up, "Move " + label + " up");
                    AutomationProperties.SetName(down, "Move " + label + " down");
                    up.ToolTip = "Move " + label + " up";
                    down.ToolTip = "Move " + label + " down";
                    Action<int> move = step =>
                    {
                        order.RemoveAt(index);
                        order.Insert(index + step, key);
                        draw(key, step);
                    };
                    up.Click += (s, e) => move(-1);
                    down.Click += (s, e) => move(1);
                    var name = MonitorLabel(label, 12);
                    name.VerticalAlignment = VerticalAlignment.Center;
                    var row = QuickHeader(name, QuickRow(up, down));
                    row.Margin = new Thickness(0, 2, 0, 2);
                    rows.Children.Add(row);
                    if (focusKey == key)
                        (direction < 0 && up.IsEnabled || !down.IsEnabled ? up : down).Focus();
                }
            };
            reset.Click += (s, e) =>
            {
                order = DefaultDashboardCardOrder().ToList();
                density.SelectedIndex = 0;
                draw(null, 0);
            };
            cancel.Click += (s, e) => CloseDashboardEditor();
            apply.Click += (s, e) =>
            {
                SetDashboardLayout(new DashboardLayoutPreference
                {
                    Cards = order.SequenceEqual(DefaultDashboardCardOrder()) ? null : order.ToArray(),
                    Density = density.SelectedIndex > 0 ? (string)density.SelectedItem : null,
                    GpuFirst = current.GpuFirst,
                    HideTrends = current.HideTrends,
                }, true);
                CloseDashboardEditor();
            };
            dashboardEditor = new Border
            {
                Child = content, Background = ThemeBrush("SurfaceBrush"), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 10),
            };
            dashboardEditor.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    CloseDashboardEditor();
                    e.Handled = true;
                }
            };
            dashboardRoot.Children.Insert(dashboardRoot.Children.IndexOf(monitoringHeadingRow) + 1, dashboardEditor);
            draw(null, 0);
            density.Focus();
        }

        void CloseDashboardEditor(bool restoreFocus = true)
        {
            if (dashboardEditor == null)
                return;
            dashboardRoot.Children.Remove(dashboardEditor);
            dashboardEditor = null;
            if (restoreFocus)
                dashboardEditButton.Focus();
        }
    }

    sealed class DashboardCardPanel : Panel
    {
        public UIElement[] FullWidthCards;
        double gap;
        public double Gap
        {
            get { return gap; }
            set
            {
                if (gap == value)
                    return;
                gap = value;
                InvalidateMeasure();
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            return LayoutCards(availableSize.Width, false);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            LayoutCards(finalSize.Width, true);
            return finalSize;
        }

        Size LayoutCards(double width, bool arrange)
        {
            var cards = InternalChildren.Cast<UIElement>().Where(card => card.Visibility != Visibility.Collapsed).ToArray();
            double y = 0, desiredWidth = 0;
            for (int i = 0; i < cards.Length;)
            {
                var first = cards[i++];
                UIElement second = null;
                if (width >= 700 && !Double.IsInfinity(width) && i < cards.Length
                    && !FullWidthCards.Contains(first) && !FullWidthCards.Contains(cards[i]))
                    second = cards[i++];
                double cell = second == null ? width : (width - Gap) / 2;
                if (!arrange)
                {
                    first.Measure(new Size(cell, Double.PositiveInfinity));
                    if (second != null)
                        second.Measure(new Size(cell, Double.PositiveInfinity));
                }
                double row = Math.Max(first.DesiredSize.Height, second == null ? 0 : second.DesiredSize.Height);
                if (arrange)
                {
                    first.Arrange(new Rect(0, y, cell, row));
                    if (second != null)
                        second.Arrange(new Rect(cell + Gap, y, cell, row));
                }
                desiredWidth = Math.Max(desiredWidth, second == null ? first.DesiredSize.Width : width);
                y += row + (i < cards.Length ? Gap : 0);
            }
            return new Size(desiredWidth, y);
        }
    }
}
