using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        Reply ambient;
        Options ambientBaseline;
        string ambientKey;
        bool ambientSync;
        Process ambientOwned;
        ScrollViewer ambientPage;
        Border ambientBar;
        ColourWheel ambientWheel;
        readonly Dictionary<string, RadioButton> ambientDisplays = new Dictionary<string, RadioButton>();

        T AmbientName<T>(T item, string name)
            where T : FrameworkElement
        {
            item.Name = name;
            window.RegisterName(name, item);
            return item;
        }

        TextBlock AmbientText(string text, int size = 12)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                FontWeight = size >= 17 ? FontWeights.SemiBold : FontWeights.Normal,
            };
        }

        StackPanel AmbientStack()
        {
            return new StackPanel();
        }

        Border AmbientCard(UIElement child)
        {
            return new Border
            {
                Style = (Style)window.FindResource("Card"),
                Child = child,
                Margin = new Thickness(0, 0, 0, 16),
            };
        }

        Button AmbientButton(string name, string label, Action action)
        {
            var b = AmbientName(new Button { Content = label, Margin = new Thickness(0, 0, 8, 0) }, name);
            b.Click += (s, e) => action();
            return b;
        }

        TextBox AmbientInput(string name, string label, Panel parent, int width = 100)
        {
            var p = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 6),
            };
            p.Children.Add(
                new TextBlock
                {
                    Text = label,
                    Width = 130,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            );
            var b = AmbientName(new TextBox { Width = width, MaxLength = 128 }, name);
            b.TextChanged += (s, e) => AmbientEdited();
            p.Children.Add(b);
            parent.Children.Add(p);
            return b;
        }

        CheckBox AmbientCheck(string name, string label, Panel parent)
        {
            var c = AmbientName(new CheckBox { Content = label }, name);
            c.Click += (s, e) => AmbientEdited();
            parent.Children.Add(c);
            return c;
        }

        void AmbientSlider(string name, string label, int min, int max, Panel parent)
        {
            var p = AmbientStack();
            var row = new Grid();
            row.Children.Add(AmbientText(label));
            row.Children.Add(
                AmbientName(new TextBlock { HorizontalAlignment = HorizontalAlignment.Right }, name + "Label")
            );
            p.Children.Add(row);
            var slider = AmbientName(
                new Slider
                {
                    Minimum = min,
                    Maximum = max,
                    TickFrequency = 1,
                    Margin = new Thickness(0, 0, 0, 16),
                },
                name
            );
            slider.ValueChanged += (s, e) => AmbientEdited();
            p.Children.Add(slider);
            parent.Children.Add(p);
        }

        void ConfigureAmbient()
        {
            var root = Find<Grid>("ContentRoot");
            var body = AmbientStack();
            ambientPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = body,
                Visibility = Visibility.Collapsed,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(ambientPage, 2);
            root.Children.Add(ambientPage);
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var words = AmbientStack();
            words.Children.Add(
                AmbientName(AmbientText("Your screen, beyond the edges.", 20), "AmbientTitle")
            );
            words.Children.Add(
                AmbientName(
                    AmbientText("Connect AmbientLite to control your monitor strip here."),
                    "AmbientDetail"
                )
            );
            ambientChooseMonitor = AmbientButton(
                "AmbientChooseMonitor",
                "Choose capture monitor…",
                async () => await ChooseReplacementMonitor()
            );
            ambientChooseMonitor.HorizontalAlignment = HorizontalAlignment.Left;
            ambientChooseMonitor.Visibility = Visibility.Collapsed;
            words.Children.Add(ambientChooseMonitor);
            header.Children.Add(words);
            var connect = AmbientButton(
                "AmbientConnect",
                "Connect AmbientLite",
                async () => await ReconnectAmbient()
            );
            connect.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(connect, 1);
            header.Children.Add(connect);
            body.Children.Add(AmbientCard(header));
            var controls = AmbientName(AmbientStack(), "AmbientInputs");
            var modes = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 18),
            };
            foreach (string mode in new[] { "Screen", "Static" })
            {
                var button = AmbientName(
                    new RadioButton
                    {
                        Content = mode == "Screen" ? "Screen sync" : "Static colour",
                        GroupName = "AmbientMode",
                        Style = (Style)window.FindResource(typeof(RadioButton)),
                    },
                    "Ambient" + mode
                );
                button.Checked += (s, e) => AmbientEdited();
                modes.Children.Add(button);
            }
            controls.Children.Add(modes);
            controls.Children.Add(AmbientText("Brightness", 17));
            AmbientSlider("AmbientBrightness", "Overall glow", 0, 100, controls);
            var screen = AmbientName(AmbientStack(), "AmbientScreenControls");
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var a = AmbientStack();
            a.Margin = new Thickness(0, 0, 22, 0);
            var b = AmbientStack();
            AmbientSlider("AmbientSmoothing", "Smoothing", 0, 95, a);
            AmbientSlider("AmbientRate", "Refresh rate", 5, 60, b);
            grid.Children.Add(a);
            Grid.SetColumn(b, 1);
            grid.Children.Add(b);
            screen.Children.Add(grid);
            AmbientSlider("AmbientWarmth", "Warmth", 0, 100, screen);
            screen.Children.Add(
                AmbientText(
                    "Neutral keeps the sampled colours. Move right for less blue and a warmer glow.",
                    11
                )
            );
            controls.Children.Add(screen);
            var colour = AmbientName(
                new Grid { Margin = new Thickness(0, 4, 0, 10) },
                "AmbientColourControls"
            );
            colour.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });
            colour.ColumnDefinitions.Add(new ColumnDefinition());
            ambientWheel = new ColourWheel();
            var host = new Viewbox
            {
                Child = ambientWheel,
                Width = 170,
                Height = 170,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            colour.Children.Add(host);
            var right = AmbientStack();
            Grid.SetColumn(right, 1);
            colour.Children.Add(right);
            right.Children.Add(AmbientText("Pick a steady glow", 17));
            var swatches = new WrapPanel();
            right.Children.Add(swatches);
            string[] names =
            {
                "Candle",
                "Soft white",
                "Coral",
                "Rose",
                "Lavender",
                "Blue hour",
                "Sea glass",
                "Daylight",
            };
            string[] hex =
            {
                "#FFC885",
                "#FFF1DA",
                "#FF9A88",
                "#FFA3C7",
                "#C7B0FF",
                "#8CBFFF",
                "#85FFD8",
                "#E5F2FF",
            };
            for (int i = 0; i < names.Length; i++)
            {
                string chosen = hex[i];
                var preset = new Button
                {
                    Content = names[i],
                    FontSize = 11,
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 7, 7),
                };
                preset.Click += (s, e) => Find<TextBox>("AmbientHex").Text = chosen;
                swatches.Children.Add(preset);
            }
            AmbientInput("AmbientHex", "Hex colour", right, 110);
            ambientWheel.ColourChanged += c =>
            {
                if (!ambientSync)
                    Find<TextBox>("AmbientHex").Text =
                        "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            };
            controls.Children.Add(colour);
            body.Children.Add(AmbientCard(controls));
            var advanced = AmbientStack();
            var layout = AmbientName(AmbientStack(), "AmbientLayout");
            layout.Children.Add(AmbientText("Monitor", 16));
            layout.Children.Add(AmbientName(new WrapPanel(), "AmbientDisplays"));
            AmbientInput("AmbientTop", "Top LEDs", layout);
            AmbientInput("AmbientSide", "LEDs per side", layout);
            AmbientCheck("AmbientReverse", "Reverse strip direction", layout);
            AmbientCheck("AmbientCompatibility", "Compatibility capture", layout);
            layout.Children.Add(
                AmbientText("Pause lighting before changing the display, layout or capture method.")
            );
            advanced.Children.Add(layout);
            advanced.Children.Add(AmbientText("Startup & closing", 16));
            AmbientCheck("AmbientOffExit", "Turn strip off when AmbientLite exits", advanced);
            AmbientCheck("AmbientTray", "Open AmbientLite in the tray when run standalone", advanced);
            AmbientCheck("AmbientStart", "Start lighting when AmbientLite starts with Windows", advanced);
            AmbientCheck("AmbientWindows", "Start AmbientLite with Windows", advanced);
            var launch = AmbientCheck("AmbientWithEmber", "Launch AmbientLite with EmberRGB", advanced);
            launch.IsChecked = settings.AmbientOnLaunch;
            launch.Click += (s, e) =>
            {
                settings.AmbientOnLaunch = launch.IsChecked == true;
                SaveSettings();
            };
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 14, 0, 0),
            };
            actions.Children.Add(
                AmbientButton("AmbientTest", "Test strip", async () => await AmbientCommand("test"))
            );
            actions.Children.Add(
                AmbientButton(
                    "AmbientShow",
                    "Open standalone window",
                    async () => await AmbientCommand("show")
                )
            );
            advanced.Children.Add(actions);
            body.Children.Add(
                new Expander
                {
                    Header = "Screen, strip setup & startup",
                    Content = AmbientCard(advanced),
                    Foreground = ThemeBrush("TextBrush"),
                    Margin = new Thickness(0, 0, 0, 12),
                }
            );
            ConfigureCapturePreview(body, header, connect);
            body.Children.Add(
                AmbientText(
                    "Powered by AmbientLite. One capture pipeline, with no network service or account.",
                    11
                )
            );
            var footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 3; i++)
                footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var note = AmbientStack();
            note.Children.Add(AmbientName(AmbientText("Connect your ambient lighting"), "AmbientSummary"));
            note.Children.Add(AmbientName(AmbientText("Changes update automatically.", 11), "AmbientHint"));
            footer.Children.Add(note);
            string[] ids = { "AmbientOff", "AmbientToggle", "AmbientApply" };
            string[] titles = { "Turn off", "Start lighting", "Apply settings" };
            Action[] handlers =
            {
                async () => await AmbientCommand("off"),
                async () => await AmbientCommand(ambient != null && ambient.Running ? "pause" : "start"),
                async () => await AmbientCommand("apply"),
            };
            for (int i = 0; i < 3; i++)
            {
                var button = AmbientButton(ids[i], titles[i], handlers[i]);
                button.Height = 42;
                button.Padding = new Thickness(15, 0, 15, 0);
                button.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(button, i + 1);
                if (i == 2)
                {
                    button.Background = ThemeBrush("AccentBrush");
                    button.Foreground = ThemeBrush("OnAccentBrush");
                }
                footer.Children.Add(button);
            }
            Find<TextBlock>("AmbientDetail").Foreground = (Brush)window.FindResource("MutedBrush");
            Find<TextBlock>("AmbientHint").Foreground = (Brush)window.FindResource("MutedBrush");
            Find<TextBlock>("AmbientSummary").FontSize = 13;
            Find<TextBlock>("AmbientSummary").FontWeight = FontWeights.Medium;
            ambientBar = new Border
            {
                Background = ThemeBrush("SurfaceBrush"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18, 14, 18, 14),
                Margin = new Thickness(0, 16, 0, 0),
                Child = footer,
                Visibility = Visibility.Collapsed,
            };
            Grid.SetRow(ambientBar, 3);
            root.Children.Add(ambientBar);
            Find<Button>("AmbientNav").Click += async (s, e) =>
            {
                HideMonitoring();
                Find<Grid>("LightingPage").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("LightingScroll").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("MousePage").Visibility = Visibility.Collapsed;
                Find<ScrollViewer>("SettingsPage").Visibility = Visibility.Collapsed;
                Find<Border>("LightingStatus").Visibility = Visibility.Collapsed;
                Find<Border>("ApplyBar").Visibility = Visibility.Collapsed;
                Find<Border>("MouseApplyBar").Visibility = Visibility.Collapsed;
                ambientPage.Visibility = ambientBar.Visibility = Visibility.Visible;
                Navigation("AmbientNav");
                Find<TextBlock>("PageTitle").Text = "A little beyond the screen.";
                if (ambient == null && ambientMissingMonitor == null)
                    await RefreshAmbient(false);
            };
            AmbientDraft();
        }

        void HideAmbient()
        {
            if (ambientPage != null)
                ambientPage.Visibility = ambientBar.Visibility = Visibility.Collapsed;
        }

        Options AmbientOptions()
        {
            int top,
                side;
            if (
                !Int32.TryParse(Find<TextBox>("AmbientTop").Text, out top)
                || !Int32.TryParse(Find<TextBox>("AmbientSide").Text, out side)
            )
                throw new ArgumentException("Use whole numbers for the strip layout.");
            string hex = Find<TextBox>("AmbientHex").Text.Trim();
            if (
                !System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")
                || top < 1
                || side < 1
                || top + 2L * side > 254
            )
                throw new ArgumentException("Check the colour and LED counts (254 LEDs maximum).");
            return new Options
            {
                Mode = Find<RadioButton>("AmbientStatic").IsChecked == true ? "static" : "screen",
                Colour = hex.ToUpperInvariant(),
                Monitor = ambientDisplays
                    .Where(p => p.Value.IsChecked == true)
                    .Select(p => p.Key)
                    .FirstOrDefault(),
                Brightness = (int)Find<Slider>("AmbientBrightness").Value,
                Smoothing = (int)Find<Slider>("AmbientSmoothing").Value,
                Warmth =
                    ambientBaseline != null && ambientBaseline.Warmth.HasValue
                        ? (int?)Find<Slider>("AmbientWarmth").Value
                        : null,
                IgnoreBlackBars =
                    ambientBaseline != null && ambientBaseline.IgnoreBlackBars.HasValue
                        ? (bool?)(captureBlackBars.IsChecked == true)
                        : null,
                HdrToneMapping =
                    ambientBaseline != null && ambientBaseline.HdrToneMapping.HasValue
                        ? (bool?)(captureHdr.IsChecked == true)
                        : null,
                Rate = (int)Find<Slider>("AmbientRate").Value,
                Top = top,
                Side = side,
                Reverse = Find<CheckBox>("AmbientReverse").IsChecked == true,
                Compatibility = Find<CheckBox>("AmbientCompatibility").IsChecked == true,
                OffOnExit = Find<CheckBox>("AmbientOffExit").IsChecked == true,
                StartInTray = Find<CheckBox>("AmbientTray").IsChecked == true,
                StartLighting = Find<CheckBox>("AmbientStart").IsChecked == true,
                StartWithWindows = Find<CheckBox>("AmbientWindows").IsChecked == true,
            };
        }

        bool AmbientChanged(Options options)
        {
            return ambientBaseline == null
                || !Wire.Encode(options).SequenceEqual(Wire.Encode(ambientBaseline));
        }

        string ambientDetail;

        void SetAmbientDetail(string message)
        {
            ambientDetail = message;
            var detail = Find<TextBlock>("AmbientDetail");
            if (detail != null)
                detail.Text = message;
        }

        void AmbientDraft()
        {
            if (window == null)
            {
                UpdateTrayQuick();
                return;
            }
            if (ambientSync)
                return;
            ambientChooseMonitor.Visibility =
                ambientMissingMonitor == null && !ambientNeedsStaticMonitorChoice
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            bool valid = false,
                changed = false;
            string hint = "Changes update automatically.";
            try
            {
                var o = AmbientOptions();
                valid = o.Monitor != null;
                changed = AmbientChanged(o);
                if (valid)
                    hint = changed
                        ? "Updating your ambient lighting…"
                        : "Your ambient settings are up to date.";
            }
            catch (Exception e)
            {
                hint = e.Message;
            }
            bool ready = CanControlAmbient(ambient) && (!busy || ambientLiveSending);
            Find<StackPanel>("AmbientInputs").IsEnabled = ready;
            Find<StackPanel>("AmbientLayout").IsEnabled = ready && !ambient.Running;
            Find<Button>("AmbientConnect").IsEnabled = !busy;
            Find<Button>("AmbientApply").IsEnabled = false;
            Find<Button>("AmbientApply").Visibility = Visibility.Collapsed;
            Find<Button>("AmbientToggle").IsEnabled = ready && (ambient.Running || valid);
            Find<Button>("AmbientOff").IsEnabled = ready;
            Find<Button>("AmbientTest").IsEnabled = ready && !ambient.Running;
            Find<Button>("AmbientShow").IsEnabled = ready;
            Find<Button>("AmbientToggle").Content =
                ambient != null && ambient.Running ? "Pause" : "Start lighting";
            Find<TextBlock>("AmbientSummary").Text =
                ambient == null ? "AmbientLite is not connected"
                : ambient.Running ? "Monitor strip is running"
                : "Monitor strip is paused";
            Find<TextBlock>("AmbientHint").Text =
                ambient == null ? "Connect to read your saved settings." : hint;
            bool solid = Find<RadioButton>("AmbientStatic").IsChecked == true;
            Find<Grid>("AmbientColourControls").Visibility = solid
                ? Visibility.Visible
                : Visibility.Collapsed;
            Find<StackPanel>("AmbientScreenControls").Visibility = solid
                ? Visibility.Collapsed
                : Visibility.Visible;
            foreach (string name in new[] { "AmbientBrightness", "AmbientSmoothing", "AmbientRate" })
                Find<TextBlock>(name + "Label").Text =
                    ((int)Find<Slider>(name).Value) + (name == "AmbientRate" ? " fps" : "%");
            var warmth = Find<Slider>("AmbientWarmth");
            warmth.IsEnabled = ambientBaseline != null && ambientBaseline.Warmth.HasValue;
            warmth.ToolTip = warmth.IsEnabled
                ? "Screen sync only. Static colours stay as selected."
                : "Update AmbientLite to use warmth.";
            Find<TextBlock>("AmbientWarmthLabel").Text =
                warmth.Value == 0 ? "Neutral" : ((int)warmth.Value) + "%";
            UpdateTrayQuick();
            UpdateCapturePreview();
            Color colour;
            try
            {
                colour = (Color)ColorConverter.ConvertFromString(Find<TextBox>("AmbientHex").Text);
                ambientWheel.SetColour(colour);
            }
            catch { }
        }

        void RenderAmbient(Reply reply, bool fill = true)
        {
            if (!reply.Ok)
                throw new IOException(reply.Error ?? "AmbientLite could not complete that command.");
            bool changedMode =
                ambient != null && ambient.Settings != null && ambient.Settings.Mode != reply.Settings.Mode;
            ambient = reply;
            if (reply.Settings.Mode == "screen")
                ambientNeedsStaticMonitorChoice = false;
            if (changedMode && reply.Running && ambientRecovery.Wanted)
            {
                if (reply.Settings.Mode == "screen")
                    ScheduleAmbientRecovery(30);
                else if (ambientRecoveryTimer != null)
                    ambientRecoveryTimer.Stop();
            }
            if (window == null)
            {
                if (fill)
                {
                    CancelAmbientLive();
                    ambientBaseline = reply.Settings;
                    ambientKey = reply.SettingsKey;
                }
                SetAmbientDetail(CanControlAmbient(reply) ? reply.Detail : LegacyAmbientMessage);
                UpdateTrayQuick();
                return;
            }
            ambientSync = true;
            Find<TextBlock>("AmbientTitle").Text = reply.Title;
            Find<TextBlock>("AmbientDetail").Text = CanControlAmbient(reply)
                ? reply.Detail
                : LegacyAmbientMessage;
            Find<Button>("AmbientConnect").Content = "Refresh";
            if (fill)
            {
                CancelAmbientLive();
                ambientBaseline = reply.Settings;
                ambientKey = reply.SettingsKey;
                var o = reply.Settings;
                captureBlackBars.IsChecked = o.IgnoreBlackBars == true;
                captureHdr.IsChecked = o.HdrToneMapping == true;
                Find<RadioButton>(o.Mode == "static" ? "AmbientStatic" : "AmbientScreen").IsChecked = true;
                Find<TextBox>("AmbientHex").Text = o.Colour;
                Find<TextBox>("AmbientTop").Text = o.Top.ToString();
                Find<TextBox>("AmbientSide").Text = o.Side.ToString();
                Find<Slider>("AmbientBrightness").Value = o.Brightness;
                Find<Slider>("AmbientSmoothing").Value = o.Smoothing;
                Find<Slider>("AmbientRate").Value = o.Rate;
                Find<Slider>("AmbientWarmth").Value = o.Warmth ?? 0;
                string[] names =
                {
                    "AmbientReverse",
                    "AmbientCompatibility",
                    "AmbientOffExit",
                    "AmbientTray",
                    "AmbientStart",
                    "AmbientWindows",
                };
                bool[] values =
                {
                    o.Reverse,
                    o.Compatibility,
                    o.OffOnExit,
                    o.StartInTray,
                    o.StartLighting,
                    o.StartWithWindows,
                };
                for (int i = 0; i < names.Length; i++)
                    Find<CheckBox>(names[i]).IsChecked = values[i];
                ambientDisplays.Clear();
                var panel = Find<WrapPanel>("AmbientDisplays");
                panel.Children.Clear();
                foreach (var display in reply.Displays)
                {
                    var radio = new RadioButton
                    {
                        Content = display.Name,
                        GroupName = "AmbientDisplay",
                        Style = (Style)window.FindResource(typeof(RadioButton)),
                        IsChecked = display.Id == o.Monitor,
                        Margin = new Thickness(0, 0, 8, 8),
                    };
                    radio.Checked += (s, e) => AmbientEdited();
                    ambientDisplays.Add(display.Id, radio);
                    panel.Children.Add(radio);
                }
            }
            ambientSync = false;
            AmbientDraft();
        }

        async Task<Reply> AmbientCall(string command, Options options = null)
        {
            if (command != "status")
            {
                if (options != null && ambient != null && ambient.SettingsKey != ambientKey)
                    throw new IOException("Ambient settings changed. Refresh before applying.");
                return await AmbientMonitorCall(command, ambient, options);
            }
            var request = new Request { Command = "status" };
            var reply = ambientTransport == null ? await Wire.Call(request) : await ambientTransport(request);
            if (reply == null || !reply.Ok)
                throw new IOException(reply == null ? "AmbientLite disconnected." : reply.Error);
            return reply;
        }

        async Task<Reply> AmbientReady(Reply reply)
        {
            int processId = reply.ProcessId;
            for (int i = 0; i < 10 && reply.Transitioning && reply.Running; i++)
            {
                await Task.Delay(200);
                reply = await AmbientCall("status");
                if (reply.ProcessId != processId)
                    throw new IOException("The AmbientLite process changed. Refresh the connection.");
            }
            return reply;
        }

        async Task<Reply> WaitForOwnedCompanion()
        {
            Exception last = null;
            for (int i = 0; i < 10; i++)
            {
                if (ambientOwned == null || ambientOwned.HasExited)
                    break;
                await Task.Delay(200);
                try
                {
                    var reply = await AmbientCall("status");
                    if (reply.Companion && reply.ProcessId == ambientOwned.Id)
                        return reply;
                    throw new InvalidOperationException(
                        "Another AmbientLite engine is serving the local connection."
                    );
                }
                catch (IOException e)
                {
                    last = e;
                }
                catch (TimeoutException e)
                {
                    last = e;
                }
            }
            throw new IOException(
                "The bundled AmbientLite companion did not become ready."
                    + (last == null ? "" : " " + last.Message)
            );
        }

        async Task RefreshAmbient(bool launch, bool waitForIdle = false)
        {
            CancelAmbientLive();
            if (waitForIdle)
                await operation.WaitAsync();
            else if (!await operation.WaitAsync(0))
                return;
            try
            {
                if (quitting || exitDraining)
                    return;
                busy = true;
                AmbientDraft();
                CancelAmbientLive();
                Reply reply = null;
                bool launched = false;
                try
                {
                    reply = await AmbientCall("status");
                }
                catch (TimeoutException)
                {
                    if (!launch)
                        throw;
                }
                catch (IOException)
                {
                    if (!launch)
                        throw;
                }
                if (reply == null)
                {
                    string exe = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "AmbientLite",
                        "AmbientLite.exe"
                    );
                    if (!File.Exists(exe))
                        throw new IOException(
                            "The AmbientLite companion is missing. Reinstall the complete EmberRGB package."
                        );
                    if (ambientOwned == null || ambientOwned.HasExited)
                    {
                        var existing = Process.GetProcessesByName("AmbientLite");
                        try
                        {
                            if (existing.Length != 0)
                                throw new IOException(
                                    "AmbientLite is already running without a responding control connection. Close it from its tray, then connect here."
                                );
                        }
                        finally
                        {
                            foreach (var process in existing)
                                process.Dispose();
                        }
                        if (ambientOwned != null)
                            ambientOwned.Dispose();
                        ambientOwned = Process.Start(
                            new ProcessStartInfo(exe, "--companion")
                            {
                                UseShellExecute = false,
                                CreateNoWindow = true,
                                WindowStyle = ProcessWindowStyle.Hidden,
                            }
                        );
                        launched = true;
                        ambientRecoveryLog("Ambient companion launched; pid=" + ambientOwned.Id);
                    }
                    reply = await WaitForOwnedCompanion();
                }
                reply = await AmbientReady(reply);
                if (launched && reply.Settings.StartLighting)
                    ambientResumeAfterMonitor = true;
                if (reply.Companion)
                {
                    Reply outdated = null;
                    try
                    {
                        reply = await RestoreAmbientMonitor(reply);
                    }
                    catch (AmbientMonitorSnapshotException error)
                    {
                        outdated = error.Current;
                    }
                    if (outdated != null)
                        reply = await RefreshAmbientDisplays(outdated);
                }
                ambientMissingMonitor = null;
                if (
                    reply.Companion
                    && CanControlAmbient(reply)
                    && ambientResumeAfterMonitor
                    && !reply.Running
                    && !quitting
                    && !exitDraining
                    && !ambientSuspended
                )
                    reply = await AmbientReady(await AmbientMonitorCall("start", reply));
                if (reply.Running)
                    ambientResumeAfterMonitor = false;
                RenderAmbient(reply);
                ambientRecoveryLog(
                    "Ambient connected; pid=" + reply.ProcessId + "; running=" + reply.Running
                );
            }
            catch (AmbientMonitorUnavailableException missing)
            {
                ShowMissingAmbientMonitor(missing);
            }
            catch (Exception error)
            {
                ambient = null;
                ambientRecoveryLog("Ambient connection failed: " + error.GetBaseException().Message);
                if (window != null)
                    Find<TextBlock>("AmbientTitle").Text = "Connect your monitor strip";
                SetAmbientDetail(launch
                    ? error.GetBaseException().Message
                    : "AmbientLite is not connected. Connect to use its saved screen and strip settings.");
                if (window != null)
                    Find<Button>("AmbientConnect").Content = "Connect AmbientLite";
            }
            finally
            {
                busy = false;
                SelectionChanged();
                AmbientDraft();
                operation.Release();
            }
        }

        async Task AmbientCommand(string command)
        {
            AmbientUserIntent(command);
            if (ambient == null)
            {
                if (command == "start")
                    await CheckAmbientRecovery();
                return;
            }
            CancelAmbientLive();
            await operation.WaitAsync();
            if (quitting || ambient == null)
            {
                operation.Release();
                return;
            }
            CancelAmbientLive();
            try
            {
                busy = true;
                AmbientDraft();
                if (command == "apply" || command == "start")
                {
                    var o = AmbientOptions();
                    if (AmbientChanged(o))
                        RenderAmbient(await ApplyAmbientDraft(o));
                }
                if (command != "apply")
                    RenderAmbient(
                        await AmbientReady(await AmbientCall(command)),
                        command == "test" || command == "pause" || command == "off"
                    );
            }
            catch (AmbientMonitorUnavailableException error)
            {
                ShowMissingAmbientMonitor(error);
            }
            catch (Exception e)
            {
                Find<TextBlock>("AmbientDetail").Text =
                    e.GetBaseException().Message + " Refresh before repeating a change.";
                ambient = null;
            }
            finally
            {
                busy = false;
                SelectionChanged();
                AmbientDraft();
                operation.Release();
            }
        }

        async Task CloseAmbientOwned()
        {
            CancelAmbientLive();
            if (ambientOwned == null)
                return;
            try
            {
                if (ambientOwned.HasExited)
                    return;
                var current = await Wire.Call(new Request { Command = "status" }, 2000);
                if (!CanControlAmbient(current) || !current.Companion || current.ProcessId != ambientOwned.Id)
                    return;
                await Wire.Call(new Request { Command = "quit", ExpectedProcessId = ambientOwned.Id }, 2000);
                await Task.Run(() => ambientOwned.WaitForExit(3000));
            }
            catch { }
            finally
            {
                ambientOwned.Dispose();
                ambientOwned = null;
            }
        }
    }
}
