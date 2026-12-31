using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        void WireMonitorDetails(
            Border card,
            string key,
            bool showIndicator = true,
            Func<string> target = null
        )
        {
            card.Focusable = true;
            card.Cursor = Cursors.Hand;
            card.ToolTip =
                (
                    key == "Cpu" ? "CPU busy time across all logical processors. "
                    : key == "Gpu" ? "Load on the displayed graphics adapter. "
                    : ""
                )
                + "Open "
                + (key == "Memory" ? "memory" : key.ToLowerInvariant())
                + " details";
            card.BorderThickness = new Thickness(1);
            card.BorderBrush = Brushes.Transparent;
            var hover = ThemeBrush("CardHoverBrush");
            var focus = ThemeBrush("AccentBrush");
            Action update = () =>
                card.BorderBrush =
                    card.IsKeyboardFocused ? focus
                    : card.IsMouseOver ? hover
                    : Brushes.Transparent;
            var lift = new TranslateTransform();
            card.RenderTransform = lift;
            card.MouseEnter += (s, e) =>
            {
                update();
                if (DesignMotionEnabled && !IsEditorialMonitoring)
                    AnimateDashboardOffset(lift, -2, 145);
            };
            card.MouseLeave += (s, e) =>
            {
                update();
                if (DesignMotionEnabled)
                    AnimateDashboardOffset(lift, 0, 170);
            };
            card.GotKeyboardFocus += (s, e) => update();
            card.LostKeyboardFocus += (s, e) => update();
            if (showIndicator && key != "Power" && key != "Coolant")
            {
                var contents = card.Child;
                card.Child = null;
                var layer = new Grid();
                layer.Children.Add(contents);
                layer.Children.Add(
                    new TextBlock
                    {
                        Text = "↗",
                        FontSize = 13,
                        Foreground = MonitorMuted,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        IsHitTestVisible = false,
                        ToolTip = "View details",
                    }
                );
                card.Child = layer;
            }
            System.Windows.Automation.AutomationProperties.SetName(
                card,
                (key == "Memory" ? "Memory" : key) + " details"
            );
            card.MouseLeftButtonUp += (s, e) =>
            {
                if (IsEmbeddedAction(e.OriginalSource as DependencyObject, card))
                    return;
                e.Handled = true;
                OpenMonitoringDetail(target == null ? key : target());
            };
            card.KeyDown += (s, e) =>
            {
                if (e.OriginalSource == card && (e.Key == Key.Enter || e.Key == Key.Space))
                {
                    e.Handled = true;
                    OpenMonitoringDetail(target == null ? key : target());
                }
            };
        }

        static bool IsEmbeddedAction(DependencyObject source, DependencyObject stop)
        {
            for (var current = source; current != null && current != stop; )
            {
                if (current is ButtonBase || current is ScrollBar)
                    return true;
                current =
                    current is Visual
                        ? VisualTreeHelper.GetParent(current)
                        : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        Grid pressedProcessRow;
        AppUsage pressedProcess;

        void BeginProcessClick(Grid row)
        {
            pressedProcessRow = row;
            pressedProcess = row.Tag as AppUsage;
        }

        AppUsage FinishProcessClick(Grid row)
        {
            var selected = pressedProcessRow == row ? pressedProcess : null;
            pressedProcessRow = null;
            pressedProcess = null;
            return selected;
        }

        void WireProcessDetails(Grid row)
        {
            row.Background = Brushes.Transparent;
            row.Focusable = true;
            row.Cursor = Cursors.Hand;
            row.ToolTip = "Open app/process details";
            row.MouseLeftButtonDown += (s, e) => BeginProcessClick(row);
            row.MouseLeave += (s, e) =>
            {
                if (pressedProcessRow == row)
                    FinishProcessClick(row);
            };
            row.MouseLeftButtonUp += (s, e) =>
            {
                var selected = FinishProcessClick(row);
                if (selected != null)
                {
                    e.Handled = true;
                    OpenProcessDetail(selected);
                }
            };
            row.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space)
                {
                    var selected = row.Tag as AppUsage;
                    if (selected != null)
                    {
                        e.Handled = true;
                        OpenProcessDetail(selected);
                    }
                }
            };
            var hover = ThemeBrush("SoftSelectionBrush");
            Action update = () =>
                row.Background = row.IsKeyboardFocusWithin || row.IsMouseOver ? hover : Brushes.Transparent;
            row.MouseEnter += (s, e) => update();
            row.MouseLeave += (s, e) => update();
            row.GotKeyboardFocus += (s, e) => update();
            row.LostKeyboardFocus += (s, e) => update();
        }

        void RenderEnvironment(MonitorSnapshot sample)
        {
            monitorText["CpuPower"].Visibility =
                sample.CpuPower.HasValue && ShowProcessorMetric("CpuPower")
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            monitorText["GpuPower"].Visibility =
                sample.GpuPower.HasValue && ShowProcessorMetric("GpuPower")
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            MonitorText(
                monitorText["CpuPower"],
                sample.CpuPower.HasValue ? "· " + sample.CpuPower.Value.ToString("0") + " W" : "—"
            );
            MonitorText(
                monitorText["GpuPower"],
                sample.GpuPower.HasValue ? "· " + sample.GpuPower.Value.ToString("0") + " W" : "—"
            );

            RenderDashboardSlots(sample);
        }
    }
}
