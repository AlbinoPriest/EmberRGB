using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EmberRGB
{
    public sealed partial class App
    {
        internal static bool DesignMotionEnabled
        {
            get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
        }


        static void AnimateDashboardOffset(TranslateTransform offset, double end, int milliseconds)
        {
            double from = offset.Y;
            offset.BeginAnimation(TranslateTransform.YProperty, null);
            offset.Y = end;
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, end,
                TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            });
        }

        static void PlayDesignEntrance(FrameworkElement element, double x, double y, int milliseconds, int delay = 0, double startOpacity = .30)
        {
            if (!DesignMotionEnabled)
                return;
            var duration = TimeSpan.FromMilliseconds(milliseconds);
            var begin = TimeSpan.FromMilliseconds(delay);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var offset = new TranslateTransform(x, y);
            element.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(x, 0, duration) { BeginTime = begin, EasingFunction = ease });
            offset.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(y, 0, duration) { BeginTime = begin, EasingFunction = ease });
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(startOpacity, 1, duration)
            {
                BeginTime = begin,
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop,
            });
        }

        void RefreshQuickBrightness()
        {
            if (quickBrightness == null)
                return;
            double level = Find<System.Windows.Controls.Slider>("Brightness").Value;
            quickBrightnessSync = true;
            try
            {
                quickBrightness.Value = level;
                bool hasTarget = aura != null && zones.Values.Any(zone => zone.IsChecked == true);
                quickBrightness.IsEnabled = hasTarget && (!busy || liveLightingWriting) && !draftOff;
                quickBrightnessValue.Text = !hasTarget ? "—" : draftOff ? "Off" : ((int)level) + "%";
            }
            finally { quickBrightnessSync = false; }

            var text = Find<System.Windows.Controls.TextBox>("Hex").Text.Trim();
            uint rgb;
            var color = !draftOff && text.Length == 7 && text[0] == '#'
                && UInt32.TryParse(text.Substring(1), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out rgb)
                ? Color.FromArgb((byte)(level * .34), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
                : Colors.Transparent;
            if (quickSceneAccentTarget == color)
                return;
            quickSceneAccentTarget = color;
            Color previous = quickSceneAccent.Color;
            quickSceneAccent.BeginAnimation(SolidColorBrush.ColorProperty, null);
            quickSceneAccent.Color = color;
            if (quickWindow.IsVisible && DesignMotionEnabled)
                quickSceneAccent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(
                    previous, color, TimeSpan.FromMilliseconds(145)) { FillBehavior = FillBehavior.Stop });
        }

        void RefreshQuickTelemetry()
        {
            if (quickLive == null || !quickWide || quickWindow == null || !quickWindow.IsVisible)
                return;
            var sample = monitorLast;
            bool fresh = sample != null && DateTime.UtcNow - lastDetailSample < TimeSpan.FromSeconds(10);
            quickLive.Text = fresh
                ? "CPU " + QuickReading(sample.CpuTemperature, "°C") + "    GPU "
                    + QuickReading(sample.GpuTemperature, "°C") + "    PSU " + QuickReading(sample.PsuPowerOut, " W")
                : "Open Monitoring for live readings";
        }

        static string QuickReading(double? reading, string unit)
        {
            return reading.HasValue ? reading.Value.ToString("0") + unit : "—";
        }
    }
}
