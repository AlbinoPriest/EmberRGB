using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AmbientLite.Control;
using Forms = System.Windows.Forms;

namespace EmberRGB
{
    public sealed partial class App
    {
        Window quickWindow;
        DispatcherTimer quickClickDelay;
        DateTime ignoreQuickUntil;
        bool quickReading,
            quickBuilt;
        System.Drawing.Point quickAnchor;
        QuickMouseState quickMouse;
        string quickMouseError;
        readonly Dictionary<string, Button> quickDeviceColours = new Dictionary<string, Button>(),
            quickAmbientColours = new Dictionary<string, Button>();
        bool quickMouseSync;
        static readonly string[] QuickColourNames = { "Coral", "Candlelight", "Sage", "Mist", "Lavender" };
        static readonly string[] QuickColourHex = { "#F39485", "#FFD5A0", "#A6C6AD", "#A7C8DE", "#B7A6D9" };

        T Quick<T>(string name)
            where T : class
        {
            return quickWindow.FindName(name) as T;
        }

        T QuickName<T>(T element, string name)
            where T : FrameworkElement
        {
            element.Name = name;
            quickWindow.RegisterName(name, element);
            return element;
        }

        TextBlock QuickText(string text, int size = 12)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                TextWrapping = TextWrapping.Wrap,
            };
        }

        TextBlock QuickNote(string name)
        {
            return QuickName(
                new TextBlock
                {
                    FontSize = 11,
                    Foreground = ThemeBrush("MutedBrush"),
                    Margin = new Thickness(0, 5, 0, 10),
                    TextWrapping = TextWrapping.Wrap,
                },
                name
            );
        }

        Button QuickButton(string name, string text, Action action)
        {
            var b = QuickName(
                new Button
                {
                    Content = text,
                    Padding = new Thickness(12, 8, 12, 8),
                    FontSize = 12,
                    Background = Brushes.Transparent,
                },
                name
            );
            b.Click += (s, e) => action();
            return b;
        }

        Border QuickCard(UIElement child)
        {
            return new Border
            {
                Background = ThemeBrush("SurfaceBrush"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10),
                Child = child,
            };
        }

        StackPanel QuickRow(params UIElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var item in items)
                row.Children.Add(item);
            return row;
        }

        Grid QuickHeader(UIElement left, UIElement right)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(left);
            Grid.SetColumn(right, 1);
            row.Children.Add(right);
            return row;
        }

        Button QuickIcon(string name, string glyph, string label, Action action)
        {
            var b = QuickButton(name, glyph, action);
            b.FontFamily = new FontFamily("Segoe MDL2 Assets");
            b.Width = 30;
            b.Height = 30;
            b.Padding = new Thickness(0);
            b.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            return b;
        }

        WrapPanel QuickColours(
            string name,
            Dictionary<string, Button> buttons,
            Func<string, Task> choose,
            bool isAmbient
        )
        {
            var row = QuickName(new WrapPanel { Margin = new Thickness(0, 0, 0, 9) }, name);
            for (int i = 0; i < QuickColourNames.Length; i++)
            {
                string hex = QuickColourHex[i],
                    label = QuickColourNames[i];
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 23,
                    Height = 23,
                    Fill = (Brush)new BrushConverter().ConvertFromString(hex),
                };
                var button = new Button
                {
                    Content = dot,
                    Width = 34,
                    Height = 34,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 7, 0),
                    Background = Brushes.Transparent,
                    ToolTip =
                        label
                        + " · "
                        + hex
                        + (isAmbient ? "\nApply in static mode" : "\nApply to selected devices"),
                };
                button.Style = (Style)
                    System.Windows.Markup.XamlReader.Parse(
                        @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Setter Property='BorderThickness' Value='1'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='Ring' CornerRadius='17' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Ring' Property='BorderBrush' Value='{DynamicResource TextBrush}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Ring' Property='BorderBrush' Value='{DynamicResource TextBrush}'/><Setter TargetName='Ring' Property='BorderThickness' Value='2'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>"
                    );
                System.Windows.Automation.AutomationProperties.SetName(
                    button,
                    "Apply " + label + (isAmbient ? " to ambient lighting" : " to selected devices")
                );
                button.Click += async (s, e) => await choose(hex);
                buttons.Add(hex, button);
                row.Children.Add(button);
            }
            return row;
        }

        void SetupTrayQuick()
        {
            quickClickDelay = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime),
            };
            quickClickDelay.Tick += (s, e) =>
            {
                quickClickDelay.Stop();
                ToggleTrayQuick();
            };
            tray.MouseClick += (s, e) =>
                window.Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (DateTime.UtcNow < ignoreQuickUntil)
                            return;
                        if (e.Button == Forms.MouseButtons.Right)
                        {
                            quickClickDelay.Stop();
                            ToggleTrayQuick();
                        }
                        else if (e.Button == Forms.MouseButtons.Left)
                        {
                            quickClickDelay.Stop();
                            quickClickDelay.Start();
                        }
                    })
                );
            tray.MouseDoubleClick += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                    window.Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            ignoreQuickUntil = DateTime.UtcNow.AddMilliseconds(
                                Forms.SystemInformation.DoubleClickTime
                            );
                            quickClickDelay.Stop();
                            Show();
                        })
                    );
            };
            window.Closed += (s, e) =>
            {
                quickClickDelay.Stop();
                if (quickWindow != null)
                    quickWindow.Close();
            };
        }

        void HideTrayQuick()
        {
            if (quickWindow != null)
                quickWindow.Hide();
        }

        void ToggleTrayQuick()
        {
            if (quickWindow != null && quickWindow.IsVisible)
                HideTrayQuick();
            else
                OpenTrayQuick();
        }

        void BuildTrayQuick()
        {
            quickWindow = new Window
            {
                Title = "EmberRGB quick access",
                Width = 374,
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Foreground = ThemeBrush("TextBrush"),
                FontFamily = new FontFamily("Segoe UI"),
                ShowInTaskbar = false,
                Topmost = true,
                UseLayoutRounding = true,
            };
            NameScope.SetNameScope(quickWindow, new NameScope());
            quickWindow.Resources.MergedDictionaries.Add(window.Resources);
            quickWindow.Deactivated += (s, e) => HideTrayQuick();
            quickWindow.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    HideTrayQuick();
                    e.Handled = true;
                }
            };
            quickWindow.SizeChanged += (s, e) =>
            {
                if (quickWindow.IsVisible)
                    PlaceTrayQuick();
            };
            var grid = new Grid();
            for (int i = 0; i < 3; i++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var brand = QuickRow(
                new Image
                {
                    Width = 27,
                    Height = 27,
                    Source = AppIcon.Mark(ThemeBrush("AccentBrush")),
                    Margin = new Thickness(0, 0, 9, 0),
                },
                new TextBlock
                {
                    Text = "EmberRGB",
                    FontFamily = new FontFamily("Georgia"),
                    FontSize = 16,
                    FontWeight = FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            );
            var heading = QuickHeader(
                brand,
                QuickIcon("QuickClose", "\uE8BB", "Close quick access", HideTrayQuick)
            );
            heading.Margin = new Thickness(0, 0, 0, 16);
            grid.Children.Add(heading);
            var body = new StackPanel();
            var scroll = QuickName(
                new ScrollViewer
                {
                    Style = (Style)window.FindResource(typeof(ScrollViewer)),
                    Content = body,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    MaxHeight = 560,
                },
                "QuickBody"
            );
            Grid.SetRow(scroll, 1);
            grid.Children.Add(scroll);

            var lighting = new StackPanel();
            lighting.Children.Add(
                QuickHeader(
                    QuickText("Device lighting", 14),
                    QuickIcon("QuickOff", "\uE7E8", "Turn off selected devices", async () => await ApplyOff())
                )
            );
            lighting.Children.Add(QuickNote("QuickTargets"));
            lighting.Children.Add(
                QuickColours("QuickDeviceColours", quickDeviceColours, QuickDeviceColour, false)
            );
            lighting.Children.Add(
                QuickName(
                    new ScrollViewer
                    {
                        Style = (Style)window.FindResource(typeof(ScrollViewer)),
                        Content = QuickName(new WrapPanel(), "QuickPresets"),
                        MaxHeight = 74,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    },
                    "QuickPresetArea"
                )
            );
            body.Children.Add(QuickName(QuickCard(lighting), "QuickDeviceCard"));
            var sceneControls = new StackPanel();
            sceneControls.Children.Add(QuickText("Scenes", 14));
            quickScenes = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            sceneControls.Children.Add(quickScenes);
            quickSceneCard = QuickCard(sceneControls);
            body.Children.Add(quickSceneCard);
            RefreshQuickScenes();
            if (quickScenes.Children.Count == 0)
                quickSceneCard.Visibility = Visibility.Collapsed;
            var ambientPanel = new StackPanel();
            ambientPanel.Children.Add(
                QuickHeader(
                    QuickText("Ambient lighting", 14),
                    QuickIcon(
                        "QuickAmbientToggle",
                        "\uE7E8",
                        "Pause ambient lighting",
                        async () => await QuickAmbientPlayback()
                    )
                )
            );
            ambientPanel.Children.Add(QuickNote("QuickAmbientStatus"));
            var solid = QuickButton(
                "QuickAmbientStatic",
                "Static",
                async () => await QuickAmbientChange("static", null)
            );
            var screen = QuickButton(
                "QuickAmbientScreen",
                "Screen sync",
                async () => await QuickAmbientChange("screen", null)
            );
            var modes = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            modes.ColumnDefinitions.Add(new ColumnDefinition());
            modes.ColumnDefinitions.Add(new ColumnDefinition());
            solid.Margin = new Thickness(5, 0, 0, 0);
            Grid.SetColumn(solid, 1);
            modes.Children.Add(screen);
            modes.Children.Add(solid);
            ambientPanel.Children.Add(modes);
            ambientPanel.Children.Add(
                QuickColours(
                    "QuickAmbientColours",
                    quickAmbientColours,
                    hex => QuickAmbientChange("static", hex),
                    true
                )
            );
            body.Children.Add(QuickCard(ambientPanel));
            var mousePanel = new StackPanel();
            var mouseHeader = new Grid();
            mouseHeader.ColumnDefinitions.Add(new ColumnDefinition());
            mouseHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mouseTitle = QuickName(QuickText("Pointing devices", 14), "QuickMouseModel");
            mouseTitle.TextTrimming = TextTrimming.CharacterEllipsis;
            mouseHeader.Children.Add(mouseTitle);
            var battery = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var icon = new Grid
            {
                Width = 28,
                Height = 14,
                Margin = new Thickness(0, 0, 7, 0),
            };
            icon.Children.Add(
                new Border
                {
                    BorderThickness = new Thickness(1),
                    BorderBrush = ThemeBrush("MutedBrush"),
                    CornerRadius = new CornerRadius(3),
                    Width = 25,
                    Height = 13,
                    HorizontalAlignment = HorizontalAlignment.Left,
                }
            );
            icon.Children.Add(
                QuickName(
                    new Border
                    {
                        Width = 0,
                        Height = 7,
                        CornerRadius = new CornerRadius(1),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(3, 0, 0, 0),
                        Background = ThemeBrush("AccentBrush"),
                    },
                    "QuickMouseBatteryFill"
                )
            );
            icon.Children.Add(
                new Border
                {
                    Width = 2,
                    Height = 5,
                    Background = ThemeBrush("MutedBrush"),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    CornerRadius = new CornerRadius(1),
                }
            );
            battery.Children.Add(icon);
            battery.Children.Add(QuickName(QuickText("—", 12), "QuickMouseBattery"));
            Grid.SetColumn(battery, 1);
            mouseHeader.Children.Add(QuickName(battery, "QuickBatteryPanel"));
            mousePanel.Children.Add(mouseHeader);
            var mouseInfo = new StackPanel();
            mouseInfo.Children.Add(QuickNote("QuickMouseStatus"));
            var polling = QuickName(
                new ComboBox
                {
                    Width = 106,
                    FontSize = 12,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(9, 7, 9, 7),
                },
                "QuickMousePolling"
            );
            polling.Style = (Style)
                System.Windows.Markup.XamlReader.Parse(
                    @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'><Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='Background' Value='{DynamicResource TrayFieldBrush}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid><ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='{DynamicResource TrayFieldBrush}' BorderBrush='{DynamicResource FieldOutlineBrush}' BorderThickness='1' CornerRadius='8'><TextBlock Text='⌄' Foreground='{DynamicResource TextBrush}' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,9,0'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton><ContentPresenter Content='{TemplateBinding SelectionBoxItem}' Margin='10,8,24,8' IsHitTestVisible='False'/><Popup Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Border Background='{DynamicResource TrayFieldBrush}' BorderBrush='{DynamicResource FieldOutlineBrush}' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='106'><ItemsPresenter/></Border></Popup></Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter Property='Background' Value='{DynamicResource SelectionBrush}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter><Setter Property='ItemContainerStyle'><Setter.Value><Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='Padding' Value='9,7'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='Surface' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Surface' Property='Background' Value='{DynamicResource SelectionBrush}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='Surface' Property='Background' Value='{DynamicResource SelectionBrush}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter></Style>"
                );
            foreach (int rate in RazerProtocol.PollingRates)
                polling.Items.Add(new ComboBoxItem { Content = rate + " Hz", Tag = rate });
            System.Windows.Automation.AutomationProperties.SetName(polling, "Mouse polling rate");
            polling.SelectionChanged += async (s, e) =>
            {
                var item = polling.SelectedItem as ComboBoxItem;
                if (!quickMouseSync && item != null)
                    await QuickSetPolling((int)item.Tag);
            };
            var refresh = QuickIcon(
                "QuickMouseRefresh",
                "\uE72C",
                "Refresh connected pointing devices",
                async () => await QuickRefreshMouse()
            );
            refresh.Margin = new Thickness(5, 0, 0, 0);
            var mouseControls = QuickHeader(mouseInfo, QuickRow(polling, refresh));
            mouseControls.Margin = new Thickness(0, 10, 0, 0);
            mousePanel.Children.Add(mouseControls);
            body.Children.Add(mousePanel);

            BuildDisplayQuick(body);
            var footer = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            var openApp = QuickButton("QuickOpen", "Open EmberRGB", Show);
            openApp.HorizontalAlignment = HorizontalAlignment.Left;
            footer.Children.Add(openApp);
            var quit = QuickButton(
                "QuickQuit",
                "Quit",
                () =>
                {
                    HideTrayQuick();
                    Quit();
                }
            );
            quit.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Children.Add(quit);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);
            body.Children.Add(QuickNote("QuickLightingHint"));
            quickWindow.Content = new Border
            {
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeBrush("TrayOutlineBrush"),
                Background = ThemeBrush("CanvasBrush"),
                Padding = new Thickness(18),
                Child = grid,
            };
            quickBuilt = true;
        }

        void PopulateQuickPresets()
        {
            var presets = Quick<WrapPanel>("QuickPresets");
            presets.Children.Clear();
            foreach (var preset in settings.Presets)
            {
                var chosen = preset;
                var label = QuickRow(
                    new System.Windows.Shapes.Ellipse
                    {
                        Width = 9,
                        Height = 9,
                        Fill = (Brush)new BrushConverter().ConvertFromString(preset.Colour),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0),
                    },
                    new TextBlock
                    {
                        Text = preset.Name,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 220,
                    }
                );
                var b = new Button
                {
                    Content = label,
                    MaxWidth = 290,
                    FontSize = 11,
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 7, 6),
                    Background = Brushes.Transparent,
                    ToolTip = preset.Name + " · Apply to its saved devices",
                };
                System.Windows.Automation.AutomationProperties.SetName(b, "Apply preset " + preset.Name);
                b.Click += async (s, e) =>
                {
                    if (busy)
                        return;
                    if (aura == null)
                        await Connect(false);
                    if (aura != null)
                    {
                        LoadPreset(chosen);
                        await Apply(false);
                    }
                    UpdateTrayQuick();
                };
                presets.Children.Add(b);
            }
            if (presets.Children.Count == 0)
                presets.Children.Add(QuickText("Save presets in the full app.", 11));
        }

        void SelectQuickDeviceColour(string hex)
        {
            draftOff = false;
            Find<RadioButton>("StaticMode").IsChecked = true;
            Find<TextBox>("Hex").Text = hex;
            DraftChanged();
        }

        async Task QuickDeviceColour(string hex)
        {
            if (busy || aura == null)
                return;
            SelectQuickDeviceColour(hex);
            await Apply(false);
        }

        internal static Options QuickAmbientOptions(Options current, string mode, string colour)
        {
            if (mode != "screen" && mode != "static")
                throw new ArgumentException("Unknown ambient mode.");
            var options = Wire.Decode<Options>(Wire.Encode(current));
            options.Mode = mode;
            if (colour != null)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(colour, "^#[0-9a-fA-F]{6}$"))
                    throw new ArgumentException("Invalid quick colour.");
                options.Colour = colour.ToUpperInvariant();
            }
            return options;
        }

        async Task QuickAmbientChange(string mode, string colour)
        {
            if (ambient == null || ambientMissingMonitor != null || !await operation.WaitAsync(0))
                return;
            CancelAmbientLive();
            try
            {
                busy = true;
                SelectionChanged();
                AmbientDraft();
                var current = await AmbientCall("status");
                var reply = await AmbientMonitorCall(
                    "apply",
                    current,
                    QuickAmbientOptions(current.Settings, mode, colour)
                );
                if (!reply.Running)
                    reply = await AmbientReady(await AmbientCall("start"));
                RenderAmbient(reply);
                AmbientUserIntent("start");
            }
            catch (AmbientMonitorUnavailableException error)
            {
                ShowMissingAmbientMonitor(error);
            }
            catch (Exception e)
            {
                ambient = null;
                Find<TextBlock>("AmbientDetail").Text =
                    e.GetBaseException().Message + " Refresh before repeating a change.";
            }
            finally
            {
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
                UpdateTrayQuick();
            }
        }

        async Task QuickAmbientPlayback()
        {
            if (ambient == null || ambientMissingMonitor != null || !await operation.WaitAsync(0))
                return;
            CancelAmbientLive();
            try
            {
                busy = true;
                SelectionChanged();
                AmbientDraft();
                var current = await AmbientCall("status");
                string action = current.Running ? "pause" : "start";
                AmbientUserIntent(action);
                RenderAmbient(await AmbientReady(await AmbientCall(action)));
            }
            catch (Exception e)
            {
                ambient = null;
                Find<TextBlock>("AmbientDetail").Text = e.GetBaseException().Message;
            }
            finally
            {
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
            }
        }

        async Task ReadQuickMouse()
        {
            int generation = mouseGeneration;
            try
            {
                var inventory = await ReadPointing(generation);
                if (!inventory.HasReceiver && inventory.Error == null)
                {
                    quickMouse = null;
                    quickMouseError = null;
                    ForgetHeaderBattery();
                    return;
                }
                var state = await Task.Run(() =>
                {
                    using (var mouse = new RazerMouse())
                        return mouse.ReadQuickState();
                });
                if (generation != mouseGeneration)
                    return;
                quickMouse = state;
                quickMouseError = null;
                PublishHeaderBattery(state.BatteryRaw, state.ChargeKnown && state.Charging);
            }
            catch (Exception e)
            {
                if (generation == mouseGeneration)
                {
                    quickMouse = null;
                    quickMouseError = e.GetBaseException().Message;
                    MarkHeaderBatteryUnavailable();
                }
            }
        }

        async Task QuickRefreshMouse()
        {
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                pointingRead = null;
                quickReading = true;
                busy = true;
                SelectionChanged();
                AmbientDraft();
                await ReadQuickMouse();
            }
            finally
            {
                quickReading = false;
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
                UpdateTrayQuick();
            }
        }

        async Task QuickSetPolling(int rate)
        {
            if (quickMouse == null || !await operation.WaitAsync(0))
                return;
            int generation = mouseGeneration;
            int displayedRate = quickMouse.Polling;
            var pendingMouse = mousePending;
            CancelPendingMouseChange();
            try
            {
                busy = true;
                SelectionChanged();
                AmbientDraft();
                quickMouse = await Task.Run(() =>
                {
                    using (var mouse = new RazerMouse())
                    {
                        var current = mouse.ReadQuickState();
                        if (current.Polling != displayedRate && current.Polling != rate)
                            throw new IOException(
                                "Mouse polling changed since Quick access opened. Refresh before changing it."
                            );
                        if (current.Polling != rate)
                            mouse.SetPolling(rate);
                        var confirmed = mouse.ReadQuickState();
                        if (confirmed.Polling != rate)
                            throw new IOException("Polling readback did not match.");
                        return confirmed;
                    }
                });
                quickMouseError = null;
                if (generation != mouseGeneration)
                    throw new IOException("Devices changed. Refresh the mouse.");
                if (mouseState != null)
                {
                    mouseState.Polling = quickMouse.Polling;
                    mouseState.BatteryRaw = quickMouse.BatteryRaw;
                    mouseState.Charging = quickMouse.Charging;
                    mouseState.ChargeKnown = quickMouse.ChargeKnown;
                    bool priorMouseSync = mouseSync;
                    mouseSync = true;
                    try
                    {
                        mouseRates[rate].IsChecked = true;
                    }
                    finally
                    {
                        mouseSync = priorMouseSync;
                    }
                    Find<TextBlock>("MouseBattery").Text =
                        quickMouse.BatteryRaw < 0 ? "—" : quickMouse.BatteryPercent + "%";
                    MouseDraft();
                }
                if (pendingMouse != null && mouseState != null)
                {
                    pendingMouse.Polling = rate;
                    if (!pendingMouse.Matches(mouseState))
                    {
                        mousePending = pendingMouse;
                        mouseLiveTimer.Start();
                    }
                }
            }
            catch (Exception e)
            {
                quickMouse = null;
                quickMouseError = e.GetBaseException().Message;
                mouseState = null;
                MarkHeaderBatteryUnavailable();
                Find<TextBlock>("MouseBattery").Text = "—";
                Find<TextBlock>("MouseStatus").Text = "Refresh to check the current polling setting.";
            }
            finally
            {
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
                MouseDraft();
                UpdateTrayQuick();
            }
        }

        async Task ReadQuickAmbient()
        {
            if (ambientMissingMonitor != null)
                return;
            try
            {
                bool preserve = false;
                if (ambientBaseline != null)
                    try
                    {
                        preserve = AmbientChanged(AmbientOptions());
                    }
                    catch
                    {
                        preserve = true;
                    }
                var reply = await AmbientCall("status");
                if (reply.Companion && (ambient == null || reply.ProcessId != ambient.ProcessId))
                    reply = await RestoreAmbientMonitor(reply);
                RenderAmbient(reply, !preserve);
            }
            catch (AmbientMonitorUnavailableException error)
            {
                ShowMissingAmbientMonitor(error);
                AmbientDraft();
            }
            catch (AmbientMonitorSnapshotException error)
            {
                ambient = error.Current;
                QueueAmbientDisplayRecovery();
            }
            catch (Exception)
            {
                ambient = null;
                AmbientDraft();
            }
        }

        async void OpenTrayQuick()
        {
            try
            {
                await ShowTrayQuick();
            }
            catch (Exception e)
            {
                HideTrayQuick();
                if (!quickBuilt)
                {
                    if (quickWindow != null)
                        quickWindow.Close();
                    quickWindow = null;
                }
                State("Quick access couldn't open", e.GetBaseException().Message);
            }
        }

        async Task ShowTrayQuick()
        {
            if (quitting)
                return;
            if (quickWindow == null)
                BuildTrayQuick();
            quickAnchor = Forms.Cursor.Position;
            PopulateQuickPresets();
            UpdateTrayQuick();
            quickWindow.Opacity = 0;
            quickWindow.Show();
            quickWindow.UpdateLayout();
            PlaceTrayQuick();
            quickWindow.Opacity = 1;
            quickWindow.Activate();
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                quickReading = true;
                busy = true;
                SelectionChanged();
                AmbientDraft();
                await Task.WhenAll(ReadQuickAmbient(), ReadQuickMouse());
            }
            finally
            {
                quickReading = false;
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
                UpdateTrayQuick();
            }
        }

        void QuickChoice(Button button, bool selected)
        {
            button.BorderBrush = ThemeBrush(selected ? "AccentBrush" : "TrackBrush");
            button.Background = selected ? ThemeBrush("SelectionBrush") : Brushes.Transparent;
        }

        void UpdateTrayQuick()
        {
            if (quickWindow == null || !quickBuilt)
                return;
            Quick<TextBlock>("QuickTargets").Text = Find<TextBlock>("SelectionSummary").Text;
            Quick<WrapPanel>("QuickDeviceColours").IsEnabled =
                !busy && aura != null && zones.Values.Any(z => z.IsChecked == true);
            foreach (var item in quickDeviceColours)
                QuickChoice(
                    item.Value,
                    !draftOff
                        && Find<RadioButton>("StaticMode").IsChecked == true
                        && String.Equals(
                            Find<TextBox>("Hex").Text,
                            item.Key,
                            StringComparison.OrdinalIgnoreCase
                        )
                );
            Quick<Button>("QuickOff").IsEnabled = Find<Button>("OffButton").IsEnabled;
            Quick<WrapPanel>("QuickPresets").IsEnabled = !busy;
            Quick<TextBlock>("QuickLightingHint").Text =
                quickReading ? "Refreshing quick controls…"
                : busy ? "Finishing your changes…"
                : "Changes apply instantly · Current brightness is kept.";
            Quick<TextBlock>("QuickAmbientStatus").Text =
                ambient == null
                    ? "Open Ambient lighting in EmberRGB to connect."
                    : (ambient.Running ? "Running · " : "Paused · ")
                        + (ambient.Settings.Mode == "static" ? "Static colour" : "Screen sync");
            foreach (string name in new[] { "QuickAmbientStatic", "QuickAmbientScreen" })
                Quick<Button>(name).IsEnabled = CanControlAmbient(ambient) && !busy;
            QuickChoice(
                Quick<Button>("QuickAmbientStatic"),
                ambient != null && ambient.Settings.Mode == "static"
            );
            QuickChoice(
                Quick<Button>("QuickAmbientScreen"),
                ambient != null && ambient.Settings.Mode == "screen"
            );
            Quick<WrapPanel>("QuickAmbientColours").IsEnabled = CanControlAmbient(ambient) && !busy;
            foreach (var item in quickAmbientColours)
                QuickChoice(
                    item.Value,
                    ambient != null
                        && ambient.Settings.Mode == "static"
                        && String.Equals(
                            ambient.Settings.Colour,
                            item.Key,
                            StringComparison.OrdinalIgnoreCase
                        )
                );
            Quick<Button>("QuickAmbientToggle").IsEnabled = CanControlAmbient(ambient) && !busy;
            QuickChoice(Quick<Button>("QuickAmbientToggle"), ambient != null && ambient.Running);
            string playback =
                ambient != null && ambient.Running ? "Pause ambient lighting" : "Start ambient lighting";
            Quick<Button>("QuickAmbientToggle").ToolTip = playback;
            System.Windows.Automation.AutomationProperties.SetName(
                Quick<Button>("QuickAmbientToggle"),
                playback
            );
            var mouseTitle = Quick<TextBlock>("QuickMouseModel");
            mouseTitle.Text =
                quickMouse != null ? MouseAdapterModel.WirelessName
                : pointing == null ? "Pointing devices"
                : pointing.Heading;
            mouseTitle.ToolTip = pointing == null ? null : pointing.Details;
            int? osBattery =
                pointing != null && pointing.Devices.Length == 1 ? pointing.Devices[0].WindowsBattery : null;
            Quick<StackPanel>("QuickBatteryPanel").Visibility =
                quickMouse != null || osBattery.HasValue ? Visibility.Visible : Visibility.Collapsed;
            bool knownBattery = quickMouse != null && quickMouse.BatteryRaw >= 0;
            Quick<TextBlock>("QuickMouseBattery").Text =
                knownBattery
                    ? quickMouse.BatteryPercent
                        + "%"
                        + (quickMouse.ChargeKnown && quickMouse.Charging ? " · charging" : "")
                : osBattery.HasValue ? osBattery.Value + "%"
                : "—";
            Quick<Border>("QuickMouseBatteryFill").Width =
                knownBattery ? 19.0 * quickMouse.BatteryRaw / 255
                : osBattery.HasValue ? 19.0 * osBattery.Value / 100
                : 0;
            Quick<TextBlock>("QuickMouseStatus").Text =
                quickReading ? "Reading mouse…"
                : quickMouse == null
                    ? (
                        quickMouseError
                        ?? (
                            pointing == null ? "Refresh to identify devices."
                            : pointing.Devices.Length == 0 ? "No connected pointing devices reported."
                            : "Windows pointer speed is available on the Mouse page."
                        )
                    )
                : "Polling rate";
            var polling = Quick<ComboBox>("QuickMousePolling");
            polling.Visibility = quickMouse == null ? Visibility.Collapsed : Visibility.Visible;
            quickMouseSync = true;
            try
            {
                polling.IsEnabled = !busy && quickMouse != null;
                polling.SelectedItem =
                    quickMouse == null
                        ? null
                        : polling
                            .Items.Cast<ComboBoxItem>()
                            .FirstOrDefault(i => (int)i.Tag == quickMouse.Polling);
            }
            finally
            {
                quickMouseSync = false;
            }
            Quick<Button>("QuickMouseRefresh").IsEnabled = !busy;
            Quick<Button>("QuickQuit").IsEnabled = !busy;
        }

        void PlaceTrayQuick()
        {
            var source = PresentationSource.FromVisual(quickWindow);
            if (source == null || source.CompositionTarget == null)
                return;
            var transform = source.CompositionTarget.TransformFromDevice;
            var area = Forms.Screen.FromPoint(quickAnchor).WorkingArea;
            Point p = transform.Transform(new Point(quickAnchor.X, quickAnchor.Y)),
                a = transform.Transform(new Point(area.Left, area.Top)),
                b = transform.Transform(new Point(area.Right, area.Bottom));
            quickWindow.MaxHeight = Math.Max(180, b.Y - a.Y - 16);
            Quick<ScrollViewer>("QuickBody").MaxHeight = Math.Max(60, quickWindow.MaxHeight - 140);
            double w = quickWindow.ActualWidth,
                h = quickWindow.ActualHeight;
            quickWindow.Left = Math.Max(a.X + 8, Math.Min(p.X - w + 24, b.X - w - 8));
            double y = p.Y - h - 12;
            if (y < a.Y + 8)
                y = p.Y + 12;
            quickWindow.Top = Math.Max(a.Y + 8, Math.Min(y, b.Y - h - 8));
        }
    }
}
