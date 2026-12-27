using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly Dictionary<string, Border> deviceColourSwatches = new Dictionary<string, Border>();

        UIElement DeviceColourHeading(string deviceName)
        {
            var line = new DockPanel();
            var dot = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeBrush("StrongOutlineBrush"),
                Margin = new Thickness(6, 0, 0, 0),
            };
            deviceColourSwatches.Add(deviceName, dot);
            DockPanel.SetDock(dot, Dock.Right);
            line.Children.Add(dot);
            line.Children.Add(
                new TextBlock
                {
                    Text = FriendlyName(deviceName),
                    FontWeight = FontWeights.Medium,
                    FontSize = 14,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }
            );
            return line;
        }

        void RefreshDeviceColours(AuraZone[] selected)
        {
            foreach (var device in deviceColourSwatches)
            {
                var colour = ZoneColour.Summarize(zones.Keys.Where(zone => zone.DeviceName == device.Key));
                var dot = device.Value;
                var previous = dot.Background as SolidColorBrush;
                if (colour.Hex == null)
                    dot.Background = Brushes.Transparent;
                else if (previous == null || previous.Color.ToString().Remove(1, 2) != colour.Hex)
                    dot.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour.Hex));
                string description = colour.Hex == null ? colour.Label : "Current colour " + colour.Hex;
                dot.ToolTip = description;
                deviceChecks[device.Key].ToolTip = device.Key + " · " + description;
                AutomationProperties.SetHelpText(deviceChecks[device.Key], description);
            }
            var summary = Find<TextBlock>("SelectedColourStatus");
            var combined = ZoneColour.Summarize(selected);
            summary.Text =
                selected.Length == 0 ? ""
                : combined.Hex == null ? combined.Label
                : "Current colour " + combined.Hex;
            summary.Visibility = selected.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("CopyDeviceColour").IsEnabled = !busy && CopySources(selected).Any();
        }

        IEnumerable<KeyValuePair<string, ZoneColour>> CopySources(AuraZone[] selected)
        {
            if (aura == null || selected.Length == 0)
                yield break;
            foreach (var device in zones.Keys.GroupBy(zone => zone.DeviceName))
            {
                if (!selected.Any(zone => zone.DeviceName != device.Key))
                    continue;
                var colour = ZoneColour.Summarize(device);
                if (colour.Hex != null)
                    yield return new KeyValuePair<string, ZoneColour>(device.Key, colour);
            }
        }

        void OpenCopyColourMenu()
        {
            var anchor = Find<Button>("CopyDeviceColour");
            var menu = new ContextMenu
            {
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom,
                Background = ThemeBrush("SurfaceBrush"),
                Foreground = window.Foreground,
            };
            var selected = zones
                .Where(pair => pair.Value.IsChecked == true)
                .Select(pair => pair.Key)
                .ToArray();
            foreach (var source in CopySources(selected))
            {
                var item = new MenuItem
                {
                    Header = FriendlyName(source.Key) + "  ·  " + source.Value.Hex,
                    Foreground = window.Foreground,
                };
                string device = source.Key;
                item.Click += (sender, args) => CopyDeviceColour(device);
                menu.Items.Add(item);
            }
            if (menu.Items.Count > 0)
            {
                anchor.ContextMenu = menu;
                menu.IsOpen = true;
            }
        }

        void CopyDeviceColour(string source)
        {
            if (aura == null || busy || quitting || exitDraining)
                return;
            var colour = ZoneColour.Summarize(zones.Keys.Where(zone => zone.DeviceName == source));
            var targets = zones
                .Where(pair => pair.Value.IsChecked == true && pair.Key.DeviceName != source)
                .Select(pair => pair.Key.Key)
                .ToList();
            if (colour.Hex == null || targets.Count == 0)
                return;

            // Readback RGB already includes output brightness. Sending it unscaled
            // keeps the copied colour from being dimmed a second time.
            CancelRestore();
            uxSync = true;
            try
            {
                draftOff = false;
                activePreset = null;
                Find<RadioButton>("StaticMode").IsChecked = true;
                Find<TextBox>("Hex").Text = colour.Hex;
                Find<Slider>("Brightness").Value = 100;
            }
            finally
            {
                uxSync = false;
            }
            RefreshPresets();
            liveLightingEdits.Enqueue(
                new LightingPreset
                {
                    Name = "My lighting",
                    Colour = colour.Hex,
                    Brightness = 100,
                    Mode = 1,
                    Zones = targets,
                }
            );
            liveLightingTimer.Start();
            State(
                "Copying colour",
                "Applying " + FriendlyName(source) + "’s colour to the other selected devices."
            );
            SelectionChanged();
        }

        void ClearDeviceColourReadouts()
        {
            deviceColourSwatches.Clear();
        }
    }
}
