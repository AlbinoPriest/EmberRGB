using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace EmberRGB
{
    public sealed partial class App
    {
        const string CustomAppearance = "Custom";
        static readonly string[] customColourLabels =
        {
            "Background",
            "Sidebar and title bar",
            "Cards",
            "Text",
            "Accent",
        };
        RadioButton[] appearanceOptions;
        TextBox[] customColourFields;
        StackPanel customAppearanceEditor;
        TextBlock appearanceFeedback;
        bool syncingAppearance;

        void ConfigureAppearance()
        {
            var page = (StackPanel)Find<ScrollViewer>("SettingsPage").Content;
            var content = new StackPanel();
            content.Children.Add(
                new TextBlock
                {
                    Text = "Appearance",
                    FontSize = 16,
                    FontWeight = FontWeights.Medium,
                }
            );
            var options = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            appearanceOptions = new RadioButton[AppearancePalette.Curated.Length + 1];
            for (int i = 0; i < appearanceOptions.Length; i++)
            {
                var palette = i < AppearancePalette.Curated.Length ? AppearancePalette.Curated[i] : null;
                var name = palette == null ? CustomAppearance : palette.Name;
                var button = new RadioButton
                {
                    GroupName = "AppearancePalette",
                    Tag = name,
                    Margin = new Thickness(0, 0, 8, 8),
                };
                AutomationProperties.SetName(button, name + " colour scheme");
                var label = new StackPanel();
                if (palette != null)
                {
                    var swatches = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Margin = new Thickness(0, 0, 0, 5),
                    };
                    foreach (
                        var colour in new[]
                        {
                            palette.Background,
                            palette.Chrome,
                            palette.Card,
                            palette.Accent,
                        }
                    )
                    {
                        swatches.Children.Add(
                            new Border
                            {
                                Background = new SolidColorBrush(colour),
                                BorderBrush = ThemeBrush("OutlineBrush"),
                                BorderThickness = new Thickness(1),
                                CornerRadius = new CornerRadius(3),
                                Width = 15,
                                Height = 12,
                                Margin = new Thickness(0, 0, 3, 0),
                            }
                        );
                    }
                    label.Children.Add(swatches);
                }
                label.Children.Add(new TextBlock { Text = name });
                button.Content = label;
                button.Checked += (s, e) =>
                {
                    if (syncingAppearance)
                        return;
                    appearanceFeedback.Text = "";
                    if (palette == null)
                    {
                        ShowCustomAppearance();
                    }
                    else
                    {
                        customAppearanceEditor.Visibility = Visibility.Collapsed;
                        settings.Appearance = palette.Name;
                        ApplyAppearance(palette);
                        SaveSettings();
                    }
                };
                options.Children.Add(button);
                appearanceOptions[i] = button;
            }
            content.Children.Add(options);

            customAppearanceEditor = new StackPanel
            {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed,
            };
            customColourFields = new TextBox[customColourLabels.Length];
            var fields = new WrapPanel();
            for (int i = 0; i < customColourFields.Length; i++)
            {
                var label = customColourLabels[i];
                var field = new TextBox { Width = 98, MaxLength = 7 };
                AutomationProperties.SetName(field, label + " hex colour");
                customColourFields[i] = field;
                var column = new StackPanel { Margin = new Thickness(0, 0, 12, 10) };
                column.Children.Add(
                    new TextBlock
                    {
                        Text = label,
                        Foreground = ThemeBrush("MutedBrush"),
                        FontSize = 12,
                        Margin = new Thickness(0, 0, 0, 5),
                    }
                );
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(field);
                var picker = new Button
                {
                    Content = "Pick…",
                    Margin = new Thickness(5, 0, 0, 0),
                    Padding = new Thickness(8, 4, 8, 4),
                };
                AutomationProperties.SetName(picker, "Pick " + label.ToLowerInvariant() + " colour");
                picker.Click += (s, e) => PickAppearanceColour(field);
                row.Children.Add(picker);
                column.Children.Add(row);
                fields.Children.Add(column);
            }
            customAppearanceEditor.Children.Add(fields);
            var saveCustom = new Button
            {
                Content = "Apply custom palette",
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = ThemeBrush("AccentBrush"),
                Foreground = ThemeBrush("OnAccentBrush"),
            };
            saveCustom.Click += (s, e) => SaveCustomAppearance();
            customAppearanceEditor.Children.Add(saveCustom);
            content.Children.Add(customAppearanceEditor);

            appearanceFeedback = new TextBlock
            {
                Foreground = ThemeBrush("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
            };
            AutomationProperties.SetLiveSetting(appearanceFeedback, AutomationLiveSetting.Polite);
            content.Children.Add(appearanceFeedback);
            AddMonitoringLayoutSetting(content);
            page.Children.Insert(
                1,
                new Border
                {
                    Child = content,
                    Style = (Style)window.FindResource("Card"),
                    Margin = new Thickness(0, 14, 0, 0),
                }
            );

            var current = AppearancePalette.Resolve(settings);
            SelectAppearance(current.Name);
            if (current.Name == CustomAppearance)
                ShowCustomAppearance();
        }

        void SelectAppearance(string name)
        {
            syncingAppearance = true;
            appearanceOptions.First(option => (string)option.Tag == name).IsChecked = true;
            syncingAppearance = false;
        }

        void ShowCustomAppearance()
        {
            AppearancePalette saved;
            string error;
            var colors = AppearancePalette.TryCustom(settings.AppearanceColors, out saved, out error)
                ? saved.EditableColors()
                : AppearancePalette.Resolve(settings).EditableColors();
            for (int i = 0; i < colors.Length; i++)
                customColourFields[i].Text = colors[i];
            customAppearanceEditor.Visibility = Visibility.Visible;
        }

        void SaveCustomAppearance()
        {
            var values = customColourFields.Select(field => field.Text.Trim().ToUpperInvariant()).ToArray();
            AppearancePalette palette;
            string error;
            if (!AppearancePalette.TryCustom(values, out palette, out error))
            {
                appearanceFeedback.Text = error;
                return;
            }

            settings.Appearance = CustomAppearance;
            settings.AppearanceColors = values;
            ApplyAppearance(palette);
            SaveSettings();
            appearanceFeedback.Text = "Custom palette applied.";
        }

        void PickAppearanceColour(TextBox field)
        {
            using (var dialog = new Forms.ColorDialog { FullOpen = true })
            {
                try
                {
                    var current = (Color)ColorConverter.ConvertFromString(field.Text);
                    dialog.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
                }
                catch (FormatException) { }
                if (
                    dialog.ShowDialog(new AppearanceDialogOwner(new WindowInteropHelper(window).Handle))
                    == Forms.DialogResult.OK
                )
                {
                    field.Text = String.Format(
                        "#{0:X2}{1:X2}{2:X2}",
                        dialog.Color.R,
                        dialog.Color.G,
                        dialog.Color.B
                    );
                }
            }
        }

        sealed class AppearanceDialogOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }

            internal AppearanceDialogOwner(IntPtr handle)
            {
                Handle = handle;
            }
        }
    }
}
