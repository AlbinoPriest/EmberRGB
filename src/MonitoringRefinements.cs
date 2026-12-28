using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB
{
    public sealed class MonitorLink
    {
        public string Name,
            Type;
        public long BitsPerSecond;
        internal string WifiBand;
        internal int? WifiSignalQuality;
    }

    public sealed partial class App
    {
        NetworkLinkIcon monitorLinkIcon;
        TextBlock monitorRamSpeed,
            monitorVram;
        FrameworkElement monitorVramRow;

        void AddMemorySpeed(Panel parent)
        {
            monitorRamSpeed = MonitorLabel("", 11);
            monitorRamSpeed.Foreground = MonitorMuted;
            monitorRamSpeed.HorizontalAlignment = HorizontalAlignment.Center;
            monitorRamSpeed.Margin = new Thickness(0, 5, 0, 0);
            monitorRamSpeed.Visibility = Visibility.Collapsed;
            parent.Children.Add(MemoryReadingRow("Speed", monitorRamSpeed));
        }

        UIElement ProcessorGauge(string key)
        {
            var gauge = MonitorGauge(key, 100);
            if (key != "Gpu")
                return gauge;
            var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            panel.Children.Add(gauge);
            monitorVram = MonitorLabel("", 11);
            monitorVram.Foreground = MonitorMuted;
            monitorVram.HorizontalAlignment = HorizontalAlignment.Center;
            monitorVram.Margin = new Thickness(0, 0, 0, 0);
            monitorVram.Visibility = Visibility.Collapsed;
            panel.Children.Add(monitorVram);
            monitorVramRow = monitorVram;
            return panel;
        }

        internal static string LinkSpeed(long bits)
        {
            return bits >= 1000000000 ? (bits / 1000000000.0).ToString("0.#") + " Gbps"
                : bits >= 1000000 ? (bits / 1000000.0).ToString("0.#") + " Mbps"
                : bits > 0 ? (bits / 1000.0).ToString("0.#") + " Kbps"
                : "Speed unavailable";
        }

        internal static string LinkCaption(IList<MonitorLink> links)
        {
            if (links == null || links.Count == 0)
                return "No active Ethernet / Wi-Fi link";
            if (links.Count > 1)
            {
                var bands = links.Where(l => l.Type == "Wi-Fi" && !String.IsNullOrEmpty(l.WifiBand))
                    .Select(l => l.WifiBand).Distinct().ToArray();
                return links.Count + (bands.Length == 0 ? " active links · combined traffic"
                    : " links · Wi-Fi " + String.Join(" / ", bands));
            }
            return DescribeLink(links[0], false);
        }

        internal static string DescribeLink(MonitorLink link, bool detailed)
        {
            string caption = link.Type;
            if (link.Type == "Wi-Fi" && !String.IsNullOrEmpty(link.WifiBand))
                caption += " · " + link.WifiBand;
            caption += " · " + (link.BitsPerSecond > 0 ? LinkSpeed(link.BitsPerSecond) + " link" : "Link speed unavailable");
            if (detailed && link.Type == "Wi-Fi" && link.WifiSignalQuality.HasValue)
                caption += " · " + link.WifiSignalQuality.Value + "% signal quality";
            if (detailed && !String.IsNullOrEmpty(link.Name) && !String.Equals(link.Name, link.Type, StringComparison.OrdinalIgnoreCase))
                caption = link.Name + " · " + caption;
            return caption;
        }

        void RenderMonitoringRefinements(MonitorSnapshot sample)
        {
            bool configured = sample.MemoryDataRateSource == "Firmware configuration";
            string caption = configured ? "Configured" : "Speed";
            monitorRamSpeed.Visibility = sample.MemoryDataRate.HasValue
                ? Visibility.Visible
                : Visibility.Collapsed;
            memoryRowCaptions[1].Visibility =
                sample.MemoryDataRate.HasValue && IsEditorialMonitoring
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            MonitorText(memoryRowCaptions[1], caption);
            MonitorText(
                monitorRamSpeed,
                sample.MemoryDataRate.HasValue
                    ? (IsEditorialMonitoring ? "" : caption + "  ")
                        + sample.MemoryDataRate.Value.ToString("0")
                        + " MT/s"
                    : ""
            );
            monitorRamSpeed.ToolTip = sample.MemoryDataRateSource;
            bool vram =
                ShowProcessorMetric("GpuVram")
                && sample.GpuMemoryAllocated.HasValue
                && sample.GpuMemoryTotal.HasValue
                && sample.GpuMemoryTotal > 0;
            monitorVramRow.Visibility =
                vram && !IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
            editorialVramRow.Visibility =
                vram && IsEditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
            MonitorText(
                editorialVram,
                vram
                    ? (sample.GpuMemoryAllocated.Value / 1073741824).ToString("0.#")
                        + " / "
                        + (sample.GpuMemoryTotal.Value / 1073741824).ToString("0.#")
                        + " GiB"
                    : ""
            );
            MonitorText(monitorVram, vram ? "VRAM  " + editorialVram.Text : "");
            monitorVram.ToolTip =
                "Allocated and total dedicated video memory reported by the GPU sensor source. Shared system memory is shown separately in System specs.";
            monitorLinkIcon.Kind =
                sample.Links.Count == 0 ? NetworkLinkKind.Offline
                : sample.Links.Select(l => l.Type).Distinct().Count() > 1 ? NetworkLinkKind.Mixed
                : sample.Links[0].Type == "Wi-Fi" ? NetworkLinkKind.Wifi
                : NetworkLinkKind.Ethernet;
            monitorLinkIcon.Opacity = sample.Links.Count == 0 ? 0.5 : 1;
            MonitorText(monitorNetworkNote, LinkCaption(sample.Links));
            monitorNetworkNote.ToolTip =
                sample.Links.Count == 0
                    ? "Only active physical Ethernet and Wi-Fi adapters contribute to these totals."
                    : String.Join(
                        "\n",
                        sample.Links.Select(l => DescribeLink(l, true))
                    )
                        + "\nNegotiated link speed is not your internet plan or current transfer rate. Traffic below is combined across these links.";
        }

        static string SensorExplanation(string key)
        {
            switch (key)
            {
                case "CpuClock":
                    return "Highest measured regular core clock in this sample. Hybrid CPUs can report P-core and E-core clocks separately.";
                case "CpuAverageClock":
                    return "Average of the measured core clocks in this sample.";
                case "CpuEClock":
                    return "Fastest regular E-core clock in this sample; separate from P-core frequency.";
                case "GpuHotspot":
                    return "Hottest measured point on the GPU die, normally warmer than the main GPU temperature.";
                case "GpuMemoryClock":
                    return "GPU memory clock reported in MHz. This is not the effective memory data rate.";
                case "CpuTemperature":
                    return "CPU package temperature from the sensor provider.";
                case "GpuTemperature":
                    return "GPU temperature from the sensor provider. Hotspot appears separately.";
                default:
                    return null;
            }
        }
    }
}
