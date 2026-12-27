using System;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly DispatcherTimer headerBatteryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(2),
        };
        DateTime headerBatteryReadAt;
        int headerBatteryPercent = -1;

        void ConfigureHeaderBattery()
        {
            headerBatteryTimer.Tick += async (s, e) => await RefreshHeaderBattery();
            window.IsVisibleChanged += async (s, e) =>
            {
                if (!window.IsVisible || exitDraining)
                {
                    headerBatteryTimer.Stop();
                    return;
                }
                headerBatteryTimer.Start();
                if (DateTime.UtcNow - headerBatteryReadAt >= TimeSpan.FromMinutes(2))
                    await RefreshHeaderBattery();
            };
        }

        async Task RefreshHeaderBattery()
        {
            if (
                quitting
                || exitDraining
                || !window.IsVisible
                || window.WindowState == System.Windows.WindowState.Minimized
                || !await operation.WaitAsync(0)
            )
                return;
            int generation = mouseGeneration;
            try
            {
                int raw = await Task.Run(() =>
                {
                    using (var mouse = new RazerMouse())
                        return mouse.Read(MouseQuery.Battery)[1];
                });
                if (generation == mouseGeneration && !quitting)
                    PublishHeaderBattery(raw, false);
            }
            catch (MouseReceiverMissingException)
            {
                if (generation == mouseGeneration && !quitting)
                {
                    headerBatteryTimer.Stop();
                    ForgetHeaderBattery();
                }
            }
            catch (Exception)
            {
                if (generation == mouseGeneration && !quitting)
                    MarkHeaderBatteryUnavailable();
            }
            finally
            {
                operation.Release();
            }
        }

        void PublishHeaderBattery(int raw, bool charging)
        {
            if (raw < 0 || raw > 255)
            {
                MarkHeaderBatteryUnavailable();
                return;
            }
            headerBatteryPercent = (int)Math.Round(raw * 100.0 / 255);
            headerBatteryReadAt = DateTime.UtcNow;
            var label = Find<TextBlock>("HeaderMouseBattery");
            if (label == null)
                return;
            var percentage = Find<System.Windows.Documents.Run>("HeaderMousePercentage");
            label.Visibility = System.Windows.Visibility.Visible;
            Find<System.Windows.Documents.Run>("HeaderMouseName").Text =
                MouseAdapterModel.WirelessName + " · ";
            percentage.Text = headerBatteryPercent + "%";
            label.ToolTip =
                "Viper V3 Pro battery"
                + (charging ? " · Charging" : "")
                + " · Updated at "
                + DateTime.Now.ToString("t");
            System.Windows.Automation.AutomationProperties.SetName(
                label,
                "Viper V3 Pro battery " + percentage.Text
            );
            System.Windows.Automation.AutomationProperties.SetHelpText(label, (string)label.ToolTip);
        }

        void ForgetHeaderBattery()
        {
            headerBatteryPercent = -1;
            headerBatteryReadAt = DateTime.MinValue;
            MarkHeaderBatteryUnavailable();
        }

        void MarkHeaderBatteryUnavailable()
        {
            var label = Find<TextBlock>("HeaderMouseBattery");
            if (label == null)
                return;
            var tip =
                headerBatteryPercent < 0
                    ? "Viper V3 Pro battery unavailable"
                    : "Viper V3 Pro battery · Last read at "
                        + headerBatteryReadAt.ToLocalTime().ToString("t")
                        + " · Mouse asleep or unavailable";
            label.Visibility =
                headerBatteryPercent < 0
                    ? System.Windows.Visibility.Collapsed
                    : System.Windows.Visibility.Visible;
            if (headerBatteryPercent >= 0)
                Find<System.Windows.Documents.Run>("HeaderMousePercentage").Text =
                    "~" + headerBatteryPercent + "%";
            System.Windows.Automation.AutomationProperties.SetName(label, tip);
            label.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetHelpText(label, tip);
        }
    }
}
