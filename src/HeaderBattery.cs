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
        string headerBatteryName = MouseAdapterModel.WirelessName;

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
                PointerTelemetry telemetry = null;
                int raw = await Task.Run(() =>
                {
                    try
                    {
                        using (var mouse = new RazerMouse())
                            return (int)mouse.Read(MouseQuery.Battery)[1];
                    }
                    catch (MouseReceiverMissingException)
                    {
                        telemetry = PointerTelemetry.Read(WindowsPointingDevices.Read(), false);
                        return -1;
                    }
                });
                if (generation == mouseGeneration && !quitting)
                {
                    if (raw < 0)
                        PublishPointerBattery(telemetry);
                    else
                        PublishHeaderBattery(raw, false);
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
            PublishPercent(MouseAdapterModel.WirelessName, (int)Math.Round(raw * 100.0 / 255), charging);
        }

        void PublishPointerBattery(PointerTelemetry telemetry)
        {
            if (telemetry == null || !telemetry.Percent.HasValue)
                ForgetHeaderBattery();
            else
                PublishPercent(telemetry.Name, telemetry.Percent.Value, telemetry.Charging);
        }

        void PublishPercent(string name, int percent, bool charging)
        {
            headerBatteryName = name;
            headerBatteryPercent = percent;
            headerBatteryReadAt = DateTime.UtcNow;
            var label = Find<TextBlock>("HeaderMouseBattery");
            if (label == null)
                return;
            var percentage = Find<System.Windows.Documents.Run>("HeaderMousePercentage");
            label.Visibility = System.Windows.Visibility.Visible;
            Find<System.Windows.Documents.Run>("HeaderMouseName").Text =
                (name.Length > 24 ? name.Substring(0, 23) + "…" : name) + " · ";
            percentage.Text = headerBatteryPercent + "%";
            label.ToolTip =
                headerBatteryName + " battery"
                + (charging ? " · Charging" : "")
                + " · Updated at "
                + DateTime.Now.ToString("t");
            System.Windows.Automation.AutomationProperties.SetName(
                label,
                headerBatteryName + " battery " + percentage.Text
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
                    ? headerBatteryName + " battery unavailable"
                    : headerBatteryName + " battery · Last read at "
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
