using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EmberRGB
{
    public sealed partial class App
    {
        ScrollViewer monitorProcessScroller;

        void ProcessCardMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (monitoringPage == null)
                return;
            int lines = SystemParameters.WheelScrollLines;
            double distance = lines < 0 ? monitoringPage.ViewportHeight : System.Math.Max(1, lines) * 18;
            monitoringPage.ScrollToVerticalOffset(monitoringPage.VerticalOffset - e.Delta / 120.0 * distance);
            e.Handled = true;
        }

        double monitorContentWidth;

        Border MonitorCardWithLeader(StackPanel body, string key)
        {
            var leader = monitorLeaderRows[key];
            body.Children.Remove(leader);
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(body);
            Grid.SetRow(leader, 1);
            grid.Children.Add(leader);
            var rule = MonitorRule(1, VerticalAlignment.Top);
            Grid.SetRow(rule, 1);
            leaderRules.Add(rule);
            grid.Children.Add(rule);
            return MonitorCard(grid);
        }

        void AlignEnvironmentCards()
        {
            int count = 0;
            foreach (UIElement child in monitorEnvironment.Children)
                if (child.Visibility == Visibility.Visible)
                    count++;
            monitorEnvironment.Columns = System.Math.Max(
                1,
                System.Math.Min(count, monitorContentWidth < 760 ? 2 : 4)
            );
            foreach (FrameworkElement child in monitorEnvironment.Children)
                child.Margin = new Thickness(6, 0, 6, count > monitorEnvironment.Columns ? 6 : 0);
        }

        void ApplyMonitorDensity(bool dense)
        {
            monitorDense = dense;
            if (monitorNetworkRates == null)
                return;
            bool editorial = settings.MonitoringLayout == EditorialMonitoring;
            StyleMonitoringCards(editorial);
            foreach (var card in monitorCards)
                card.Padding = dense
                    ? new Thickness(12, 8, 12, 8)
                    : new Thickness(monitorContentWidth < 900 ? 12 : 16);
            foreach (var card in new[] { monitorPowerCard, monitorWaterCard })
                card.Padding = new Thickness(12, 7, 12, 7);
            foreach (var pair in monitorGaugeHosts)
            {
                bool compactGauge = pair.Key == "Memory" || pair.Key == "StorageUsed";
                int size = compactGauge ? (dense ? 88 : 96) : (dense ? 100 : 112);
                pair.Value.Width = pair.Value.Height = size;
                monitorMeters[pair.Key].Width = monitorMeters[pair.Key].Height = size;
                monitorText[pair.Key].FontSize = compactGauge ? 22 : 24;
                monitorGaugeLabels[pair.Key].Width = monitorGaugeLabels[pair.Key].Height = size - 28;
                monitorGaugeLabels[pair.Key].VerticalAlignment = VerticalAlignment.Center;
            }
            AlignEnvironmentCards();
            foreach (string key in new[] { "Cpu", "Gpu" })
            foreach (
                string suffix in key == "Cpu"
                    ? new[] { "Temperature", "Clock", "EClock", "AverageClock", "Fan" }
                    : new[] { "Temperature", "Hotspot", "Clock", "MemoryClock", "Fan" }
            )
            {
                var meter = monitorMeters[key + suffix];
                if (key != "Gpu" || suffix != "Fan")
                    meter.Visibility = editorial ? Visibility.Collapsed : Visibility.Visible;
                meter.Height = dense ? 3 : 5;
                meter.Margin = new Thickness(
                    0,
                    dense ? 2 : 5,
                    0,
                    suffix == "Fan" ? 0
                        : dense ? 5
                        : 10
                );
            }
            foreach (var leader in monitorLeaderRows.Values)
                leader.Margin = new Thickness(0, dense ? 6 : 10, 0, 0);
            monitorNetworkNote.Visibility = Visibility.Visible;
            monitorNetworkNote.Margin = new Thickness(0, dense ? 3 : 4, 0, dense ? 2 : 6);
            monitorNetworkNote.TextTrimming = TextTrimming.CharacterEllipsis;
            for (int i = 0; i < 2; i++)
            {
                var block = monitorNetworkRates.Children[i];
                Grid.SetColumn(block, 0);
                Grid.SetRow(block, i);
                ((FrameworkElement)block).Margin = new Thickness(0, 0, 0, 10);
            }
            monitorText["Download"].FontSize = monitorText["Upload"].FontSize = 20;
            secondaryPanel.Margin = new Thickness(0, dense ? 6 : 14, 0, dense ? 6 : 14);
            monitorEnvironment.Margin = new Thickness(-6, dense ? 8 : 12, -6, 0);
            monitorNetworkRates.Margin = new Thickness(0, 10, 0, 0);
            foreach (var key in new[] { "SystemPower", "Coolant" })
            {
                monitorText[key].HorizontalAlignment = editorial
                    ? HorizontalAlignment.Right
                    : HorizontalAlignment.Left;
                monitorText[key].FontSize = editorial ? 12 : 16;
                monitorText[key].Margin = editorial ? new Thickness(0) : new Thickness(12, 0, 0, 0);
            }
            if (editorial)
                ApplyEditorialDensity();
            else
                foreach (var row in monitorProcessorRows.Values)
                {
                    var readings = (StackPanel)row.Children[1];
                    readings.Margin = new Thickness(10, 6, 0, 0);
                    foreach (FrameworkElement item in readings.Children)
                        if (!(item is MonitorMeter))
                            item.Margin = new Thickness(0);
                }
            UpdateOptionalMonitorRows();
            networkDetailsButton.Margin = new Thickness(0, dense ? 5 : 10, 0, 0);
            foreach (var row in processRows)
            {
                row.Root.MinHeight = 18;
                row.Root.Margin = new Thickness(0, dense || editorial ? 1 : 3, 0, dense || editorial ? 1 : 3);
            }
            foreach (var row in driveRows)
            {
                row.Meter.Height = editorial ? 3 : 5;
                row.Meter.Margin = new Thickness(0, dense || editorial ? 3 : 5, 0, 3);
                row.Free.Margin = new Thickness(0, 0, 0, dense || editorial ? 0 : 5);
            }
        }
    }
}
