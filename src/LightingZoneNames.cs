using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        FrameworkElement LightingZoneRow(AuraZone zone, CheckBox selection)
        {
            string original = DiscoveredZoneName(zone);
            selection.ContentTemplate = (DataTemplate)window.FindResource("LightingZoneLabel");
            Action updateTip = () => selection.ToolTip = Equals(selection.Content, original)
                ? original : selection.Content + " · " + original;
            updateTip();
            var rename = new Button
            {
                Content = "Rename",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Name " + original,
                FontSize = 11,
                Padding = new Thickness(6, 2, 6, 2),
                Background = Brushes.Transparent,
            };
            AutomationProperties.SetName(rename, "Rename " + original);
            var row = new StackPanel();
            row.Children.Add(QuickHeader(selection, rename));
            rename.Click += (sender, args) =>
            {
                if (row.Children.Count > 1)
                    return;
                var name = new TextBox { MaxLength = 40, Text = settings.LightingZoneName(zone.Key, "") };
                AutomationProperties.SetName(name, "Custom name for " + original);
                var hint = new TextBlock
                {
                    Text = "Leave blank to use " + original + ".",
                    FontSize = 11, Foreground = ThemeBrush("MutedBrush"), TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 5),
                };
                var save = new Button { Content = "Save", Padding = new Thickness(8, 3, 8, 3) };
                var cancel = new Button { Content = "Cancel", Padding = new Thickness(8, 3, 8, 3) };
                var editor = new StackPanel { Margin = new Thickness(8, 5, 0, 8) };
                editor.Children.Add(name);
                editor.Children.Add(hint);
                editor.Children.Add(QuickRow(save, cancel));
                Action close = () => { row.Children.Remove(editor); rename.Focus(); };
                Action commit = () =>
                {
                    if (!settings.RenameLightingZone(zone.Key, name.Text))
                    {
                        hint.Text = "Use up to 40 characters on one line.";
                        return;
                    }
                    selection.Content = settings.LightingZoneName(zone.Key, original);
                    updateTip();
                    SaveSettings();
                    close();
                };
                save.Click += (s, e) => commit();
                cancel.Click += (s, e) => close();
                editor.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter && name.IsKeyboardFocused)
                    {
                        e.Handled = true;
                        commit();
                    }
                    else if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        close();
                    }
                };
                row.Children.Add(editor);
                name.Focus();
                name.SelectAll();
            };
            return row;
        }
    }
}
