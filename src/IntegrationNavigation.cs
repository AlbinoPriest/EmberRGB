using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB
{
    public sealed partial class App
    {
        static readonly string[] NavigationIds =
        {
            "MonitoringNav",
            "SpecsNav",
            "DisplaysNav",
            "LightingNav",
            "AmbientNav",
            "MouseNav",
            "ScenesNav",
            "HomeAssistantNav",
            "SettingsNav",
        };
        readonly Dictionary<string, FrameworkElement> additionalPages =
            new Dictionary<string, FrameworkElement>();

        static SidebarIconKind NavigationIcon(string name)
        {
            switch (name)
            {
                case "MonitoringNav":
                    return SidebarIconKind.Monitoring;
                case "SpecsNav":
                    return SidebarIconKind.Specs;
                case "DisplaysNav":
                    return SidebarIconKind.Displays;
                case "LightingNav":
                    return SidebarIconKind.Lighting;
                case "AmbientNav":
                    return SidebarIconKind.Ambient;
                case "MouseNav":
                    return SidebarIconKind.Mouse;
                case "ScenesNav":
                    return SidebarIconKind.Scenes;
                case "HomeAssistantNav":
                    return SidebarIconKind.HomeAssistant;
                default:
                    return SidebarIconKind.Preferences;
            }
        }

        void NavigateAdditionalPage(string nav, FrameworkElement page)
        {
            HideMonitoring();
            HideAmbient();
            foreach (string name in new[] { "LightingScroll", "SettingsPage", "MousePage" })
                Find<ScrollViewer>(name).Visibility = Visibility.Collapsed;
            Find<Grid>("LightingPage").Visibility = Visibility.Collapsed;
            foreach (string name in new[] { "LightingStatus", "ApplyBar", "MouseApplyBar" })
                Find<Border>(name).Visibility = Visibility.Collapsed;
            additionalPages[nav] = page;
            Navigation(nav);
            page.Visibility = Visibility.Visible;
            Find<TextBlock>("PageTitle").Text =
                nav == "DisplaysNav" ? "Your screens, set your way." : "Connected to your home.";
        }

        void HideAdditionalPages(string active)
        {
            foreach (var entry in additionalPages)
                if (entry.Key != active)
                    entry.Value.Visibility = Visibility.Collapsed;
        }
    }
}
