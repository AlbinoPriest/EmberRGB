using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        static readonly string[] StandardQuickSections = { "scenes", "lighting", "ambient", "mouse", "displays" };
        static readonly string[] WideQuickSections = { "scenes", "mouse", "displays", "lighting", "ambient" };
        StackPanel quickLayoutEditor;
        bool quickSectionsArranged;

        string[] DefaultQuickSections()
        {
            return QuickPanelDesign == TraceDesign ? WideQuickSections : StandardQuickSections;
        }

        string[] ActiveQuickSections()
        {
            string[] saved;
            if (settings.QuickPanelSections == null
                || !settings.QuickPanelSections.TryGetValue(QuickPanelDesign, out saved) || saved == null)
                return DefaultQuickSections();
            var valid = saved.Where(key => StandardQuickSections.Contains(key)).Distinct().ToArray();
            return valid.Any(key => QuickSection(key) != null) ? valid : DefaultQuickSections();
        }

        FrameworkElement QuickSection(string key)
        {
            switch (key)
            {
                case "scenes": return quickSceneCard;
                case "lighting": return quickDeviceCard;
                case "ambient": return quickAmbientCard;
                case "mouse": return quickMouseCard;
                case "displays": return quickDisplay;
                default: return null;
            }
        }

        static string QuickSectionLabel(string key)
        {
            switch (key)
            {
                case "scenes": return "Scenes";
                case "lighting": return "Device lighting";
                case "ambient": return "Ambient lighting";
                case "mouse": return "Mouse";
                default: return "Displays";
            }
        }

        void ToggleQuickLayoutEditor()
        {
            if (quickLayoutEditor != null)
            {
                CloseQuickLayoutEditor();
                return;
            }
            string design = QuickPanelDesign;
            var active = ActiveQuickSections();
            var order = active.Concat(DefaultQuickSections().Except(active))
                .Where(key => QuickSection(key) != null).ToList();
            var enabled = new HashSet<string>(active, StringComparer.Ordinal);
            var heading = QuickText("Edit " + design + " panel", 15);
            heading.FontWeight = FontWeights.SemiBold;
            var hint = QuickText("Choose what appears and move sections into order.", 11);
            hint.Foreground = ThemeBrush("MutedBrush");
            hint.Margin = new Thickness(0, 4, 0, 10);
            var rows = new StackPanel();
            var save = new Button { Content = "Save layout", Padding = new Thickness(9, 4, 9, 4) };
            var reset = new Button { Content = "Reset", Padding = new Thickness(8, 4, 8, 4) };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(8, 4, 8, 4) };
            Action<string, int> draw = null;
            draw = (focused, direction) =>
            {
                rows.Children.Clear();
                Button focusTarget = null;
                for (int i = 0; i < order.Count; i++)
                {
                    string key = order[i];
                    string label = QuickSectionLabel(key);
                    var check = new CheckBox { Content = label, IsChecked = enabled.Contains(key) };
                    check.Click += (s, e) =>
                    {
                        if (check.IsChecked == true) enabled.Add(key); else enabled.Remove(key);
                        save.IsEnabled = order.Any(enabled.Contains);
                    };
                    int index = i;
                    var up = new Button { Content = "↑", IsEnabled = i > 0, Padding = new Thickness(7, 3, 7, 3) };
                    var down = new Button { Content = "↓", IsEnabled = i + 1 < order.Count, Padding = new Thickness(7, 3, 7, 3) };
                    AutomationProperties.SetName(up, "Move " + label + " up");
                    AutomationProperties.SetName(down, "Move " + label + " down");
                    Action<int> move = delta =>
                    {
                        order.RemoveAt(index);
                        order.Insert(index + delta, key);
                        draw(key, delta);
                    };
                    up.Click += (s, e) => move(-1);
                    down.Click += (s, e) => move(1);
                    rows.Children.Add(QuickHeader(check, QuickRow(up, down)));
                    if (key == focused)
                        focusTarget = direction < 0 && up.IsEnabled || !down.IsEnabled ? up : down;
                }
                save.IsEnabled = order.Any(enabled.Contains);
                if (focusTarget != null)
                    focusTarget.Focus();
            };
            reset.Click += (s, e) =>
            {
                order = DefaultQuickSections().Where(key => QuickSection(key) != null).ToList();
                enabled = new HashSet<string>(order, StringComparer.Ordinal);
                draw(null, 0);
            };
            save.Click += (s, e) =>
            {
                if (settings.QuickPanelSections == null)
                    settings.QuickPanelSections = new Dictionary<string, string[]>(StringComparer.Ordinal);
                settings.QuickPanelSections[design] = order.Where(enabled.Contains).ToArray();
                SaveSettings();
                ArrangeQuickPanel(quickWide, true);
                CloseQuickLayoutEditor();
                if (quickWindow.IsVisible)
                    PlayDesignEntrance(quickColumns, 0, 5, 245, startOpacity: .72);
            };
            cancel.Click += (s, e) => CloseQuickLayoutEditor();
            quickLayoutEditor = new StackPanel { Margin = new Thickness(4) };
            quickLayoutEditor.Children.Add(heading);
            quickLayoutEditor.Children.Add(hint);
            quickLayoutEditor.Children.Add(rows);
            var actions = QuickHeader(QuickRow(reset, cancel), save);
            actions.Margin = new Thickness(0, 12, 0, 0);
            quickLayoutEditor.Children.Add(actions);
            var body = (StackPanel)Quick<ScrollViewer>("QuickBody").Content;
            quickColumns.Visibility = Visibility.Collapsed;
            body.Children.Insert(0, quickLayoutEditor);
            draw(null, 0);
            PlayDesignEntrance(quickLayoutEditor, 0, 5, 220, startOpacity: .72);
            reset.Focus();
        }

        void CloseQuickLayoutEditor(bool restoreFocus = true)
        {
            if (quickLayoutEditor == null)
                return;
            var body = (Panel)quickLayoutEditor.Parent;
            body.Children.Remove(quickLayoutEditor);
            quickLayoutEditor = null;
            quickColumns.Visibility = Visibility.Visible;
            if (restoreFocus)
                Quick<Button>("QuickEditLayout").Focus();
        }
    }
}
