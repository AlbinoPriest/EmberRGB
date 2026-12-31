using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        sealed class FixtureTrayLighting : ILighting
        {
            public string Firmware { get { return "fixture"; } }
            public List<AuraZone> Zones { get; private set; }
            public bool HardwareEffects { get { return false; } }

            public FixtureTrayLighting()
            {
                Zones = new List<AuraZone>
                {
                    new AuraZone { Key = "one", Name = "One", DeviceName = "Fixture" },
                    new AuraZone { Key = "two", Name = "Two", DeviceName = "Fixture" },
                };
            }

            public Task DiscoverAsync() { throw new InvalidOperationException("Hardware discovery"); }
            public Task ApplyAsync(IEnumerable<AuraZone> targets, byte red, byte green, byte blue, int mode)
            {
                throw new InvalidOperationException("Hardware write");
            }
            public void Dispose() { }
        }

        static void VerifyTrayWithoutMainWindow()
        {
            var preset = new LightingPreset
            {
                Name = "Fixture", Colour = "#884422", Brightness = 42, Mode = 1,
                Zones = new List<string> { "two" },
            };
            var app = new App { settings = new Settings { Last = preset }, aura = new FixtureTrayLighting() };
            app.settings.Scenes = new List<SceneProfile>
            {
                new SceneProfile { Name = "Evening", AmbientMode = "screen" },
            };
            app.settings.RenameLightingZone("two", "Saved alias");
            app.BuildTrayQuick();
            try
            {
                CheckQuick(app.quickSceneTiles.Count == 1
                    && app.quickIllustratedScene == app.settings.Scenes[0]
                    && app.quickSceneSetup.Visibility == Visibility.Collapsed,
                    "First open must build shortcuts and artwork from saved scenes");
                CheckQuick(ReferenceEquals(app.quickDeviceColours.Values.First().Style,
                    app.quickAmbientColours.Values.First().Style),
                    "Both colour rows should use the shared swatch template");
                app.LoadPreset(preset);
                app.UpdateTrayQuick();
                CheckQuick(app.window == null && app.quickBrightness.IsEnabled
                    && app.quickBrightness.Value == 42 && app.quickBrightnessValue.Text == "42%"
                    && app.ReadPreset().Zones.SequenceEqual(new[] { "two" }),
                    "Tray-only state must use saved brightness and verified zone selection");
                app.SelectQuickDeviceColour("#DDAABB");
                CheckQuick(app.ReadPreset().Colour == "#DDAABB" && preset.Colour == "#884422",
                    "Editing a tray draft must not mutate the saved preset");
                app.RenderAmbient(new Reply
                {
                    Ok = true, ProcessId = 42, GuardsProcessId = true, Running = true,
                    Settings = new Options { Mode = "screen" },
                });
                CheckQuick(app.window == null && app.Quick<Button>("QuickAmbientToggle").IsEnabled,
                    "Ambient status must update the tray before the main window exists");
                app.ReportSceneResult(new SceneProfile { Name = "Fixture" }, new SceneResult
                {
                    Unavailable = { "Fixture lighting" },
                });
                CheckQuick(app.quickSceneResult.IsVisible == false
                    && app.quickSceneResult.Visibility == Visibility.Visible
                    && app.quickSceneResult.Text.Contains("Fixture lighting"),
                    "Scene feedback must reach the tray without a Scenes page");
                app.InvalidateMouse();
                app.Disconnect();
                CheckQuick(app.window == null && !app.quickBrightness.IsEnabled
                    && !app.Quick<Button>("QuickOff").IsEnabled, "Disconnect must clear tray controls without an editor");
            }
            finally
            {
                app.quickWindow.Close();
            }
        }

        static void CheckQuick(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        static void FlushQuickBindings()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(
                DispatcherPriority.ContextIdle,
                new Action(() => frame.Continue = false)
            );
            Dispatcher.PushFrame(frame);
        }

        static bool HasQuickSlider(DependencyObject node)
        {
            if (node is Slider)
                return true;
            foreach (var child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject && HasQuickSlider((DependencyObject)child))
                    return true;
            return false;
        }

        void VerifyQuickBrightness()
        {
            var source = Find<Slider>("Brightness");
            double original = source.Value;
            var target = new CheckBox { IsChecked = true };
            zones.Add(new AuraZone(), target);
            RefreshQuickBrightness();
            CheckQuick(!quickBrightness.IsEnabled && quickBrightnessValue.Text == "—",
                "A disconnected target must not show the draft percentage");
            using (var hub = new LightingHub())
            {
                aura = hub;
                source.Value = 0;
                RefreshQuickBrightness();
                CheckQuick(quickBrightness.IsEnabled && quickBrightnessValue.Text == "0%",
                    "Zero brightness is a valid selection");
                draftOff = true;
                RefreshQuickBrightness();
                CheckQuick(!quickBrightness.IsEnabled && quickBrightnessValue.Text == "Off",
                    "Off remains distinct from zero");
                target.IsChecked = false;
                RefreshQuickBrightness();
                CheckQuick(!quickBrightness.IsEnabled && quickBrightnessValue.Text == "—",
                    "No selection must not report Off");
                aura = null;
            }
            zones.Clear();
            draftOff = false;
            source.Value = original;
            RefreshQuickBrightness();
        }

        // Opt in explicitly because WPF keyboard focus requires an active window.
        void VerifyQuickEditorFocus()
        {
            foreach (string design in new[] { HaloDesign, FolioDesign, TraceDesign })
            {
                settings.QuickPanelLayout = design;
                ApplyQuickPanelDesign();
                quickWindow.Show();
                var scroll = Quick<ScrollViewer>("QuickBody");
                scroll.MaxHeight = 220;
                Quick<Button>("QuickEditLayout").Focus();
                ToggleQuickLayoutEditor();
                FlushQuickBindings();
                var first = Keyboard.FocusedElement as CheckBox;
                CheckQuick(first != null && quickLayoutEditor.IsAncestorOf(first)
                    && Equals(first.Content, "Scenes"), design + " should focus the first section");
                double top = first.TranslatePoint(new Point(), scroll).Y;
                CheckQuick(top >= 0 && top + first.ActualHeight <= scroll.ActualHeight,
                    design + " should keep the focused section in view");
                CloseQuickLayoutEditor();
                CheckQuick(Quick<Button>("QuickEditLayout").IsKeyboardFocused,
                    design + " should return focus to Edit");
                quickWindow.Hide();
            }
        }

        void VerifyDesignCombinations()
        {
            CheckQuick(DashboardDesign("Classic") == HaloDesign && DashboardDesign("Editorial") == FolioDesign,
                "Legacy theme selections resolve to the equivalent new designs");
            var scene = Quick<ComboBox>("QuickScenes");
            var colors = Quick<WrapPanel>("QuickDeviceColours");
            foreach (string dashboard in new[] { HaloDesign, FolioDesign, TraceDesign })
            foreach (string trayDesign in new[] { HaloDesign, FolioDesign, TraceDesign })
            {
                settings.MonitoringLayout = dashboard;
                settings.QuickPanelLayout = trayDesign;
                shellLayout = -1;
                UpdateShellLayout(900, 650);
                ApplyQuickPanelDesign();
                CheckQuick((tracePanel.Visibility == Visibility.Visible) == (dashboard == TraceDesign),
                    "Trace history follows only the dashboard design");
                CheckQuick((processorPanel.Visibility == Visibility.Collapsed) == (dashboard == TraceDesign),
                    "Trace replaces the original processor cards with integrated summaries");
                CheckQuick(quickWide == (trayDesign == TraceDesign), "Tray layout follows only the tray design");
                CheckQuick(Quick<ComboBox>("QuickScenes") == scene && Quick<WrapPanel>("QuickDeviceColours") == colors,
                    "Changing designs preserves the live tray controls");
                if (quickWide)
                {
                    CheckQuick(quickLeft.Children.Count == 1 && quickLeft.Children[0] == quickSceneCard
                        && quickDeviceCard.Parent == quickRight && quickDisplay.Parent == quickRight,
                        "Wide Trace gives the desk its own column");
                    ArrangeQuickPanel(false);
                    CheckQuick(quickDeviceCard.Parent == quickLeft && quickLive.Visibility == Visibility.Collapsed,
                        "Trace folds to one column on narrow displays");
                    ArrangeQuickPanel(true);
                }
                var surface = (FrameworkElement)quickWindow.Content;
                surface.Measure(new Size(quickWindow.Width, 900));
                surface.Arrange(new Rect(0, 0, quickWindow.Width, surface.DesiredSize.Height));
                CheckQuick(surface.DesiredSize.Width <= quickWindow.Width && surface.DesiredSize.Height < 650,
                    "Quick design fits a normal desktop work area");
            }
            var time = DateTime.UtcNow;
            detailHistories["CpuTemperature"].Add(time, 48);
            detailHistories["GpuTemperature"].Add(time, 39);
            SetTraceMetric(1);
            traceCpu.InspectAtFraction(1, false);
            CheckQuick(traceCpu.InspectionText.Contains("48") && traceCpu.InspectionText.Contains("39"),
                "Trace inspects both recorded temperature readings");
            detailHistories["GpuTemperature"].Add(time.AddSeconds(2), null);
            traceCpu.Refresh();
            CheckQuick(traceCpu.InspectionText.Contains("GPU  —"), "Trace preserves unavailable readings");
            settings.QuickPanelLayout = HaloDesign;
            settings.QuickPanelSections = new System.Collections.Generic.Dictionary<string, string[]>
            {
                { HaloDesign, new[] { "ambient", "lighting", "ambient", "unknown" } },
            };
            ApplyQuickPanelDesign();
            CheckQuick(quickLeft.Children.Count == 2 && quickLeft.Children[0] == quickAmbientCard
                && quickDeviceCard.Parent == quickLeft && quickMouseCard.Parent == null,
                "Saved tray order and visibility apply without duplicating sections");
            ToggleQuickLayoutEditor();
            CheckQuick(quickLayoutEditor != null && quickColumns.Visibility == Visibility.Collapsed,
                "Tray layout editor opens in the existing popup and isolates its editing controls");
            CloseQuickLayoutEditor(false);
            settings.QuickPanelLayout = FolioDesign;
            ApplyQuickPanelDesign();
            CheckQuick(quickLeft.Children[0] == quickSceneCard && quickMouseCard.Parent == quickLeft,
                "Tray layout preferences stay independent for each design");
            settings.QuickPanelLayout = TraceDesign;
            settings.QuickPanelSections[TraceDesign] = new[] { "ambient", "scenes", "mouse" };
            ApplyQuickPanelDesign();
            CheckQuick(quickRight.Children.Count == 1 && quickRight.Children[0] == quickSceneCard
                && quickLeft.Children[0] == quickAmbientCard && quickLeft.Children[1] == quickMouseCard,
                "Trace moves the scene column when a control precedes it and keeps control order");
            ArrangeQuickPanel(false);
            CheckQuick(quickLeft.Children[1] == quickSceneCard, "Compact Trace keeps the exact saved order");
            settings.QuickPanelSections[TraceDesign] = new[] { "displays", "ambient" };
            ApplyQuickPanelDesign();
            CheckQuick(!quickWide && quickLeft.Children[0] == quickDisplay && quickRight.Children.Count == 0,
                "Trace uses a compact panel when scenes are hidden");
            settings.QuickPanelSections = null;
            settings.MonitoringLayout = settings.QuickPanelLayout = null;
            ApplyQuickPanelDesign();
        }

        public static void VerifyTrayConstruction(string preview = null, string design = null, bool keyboard = false)
        {
            if (!keyboard)
                VerifyTrayWithoutMainWindow();
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureDisplays();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.BuildTrayQuick();
            if (keyboard)
            {
                app.VerifyQuickEditorFocus();
                app.quickWindow.Close();
                app.window.Close();
                return;
            }
            app.VerifyDesignCombinations();
            app.VerifyQuickBrightness();
            app.UpdateTrayQuick();
            FlushQuickBindings();
            foreach (
                string name in new[]
                {
                    "QuickClose",
                    "QuickBody",
                    "QuickScenes",
                    "QuickSceneRun",
                    "QuickTargets",
                    "QuickDeviceColours",
                    "QuickOff",
                    "QuickPresets",
                    "QuickAmbientStatic",
                    "QuickAmbientScreen",
                    "QuickAmbientColours",
                    "QuickMouseBattery",
                    "QuickMousePolling",
                    "QuickMouseRefresh",
                    "QuickMainHdr",
                    "QuickDisplaysOpen",
                    "QuickOpen",
                    "QuickQuit",
                }
            )
                CheckQuick(app.quickWindow.FindName(name) != null, "Missing popup control: " + name);
            CheckQuick(
                !app.quickWindow.IsVisible && !app.window.IsVisible,
                "Construction must not show windows"
            );
            CheckQuick(HasQuickSlider(app.quickWindow) && app.Quick<Slider>("QuickBrightness") != null,
                "The popup contains a live brightness slider for selected devices");
            CheckQuick(
                !app.Quick<WrapPanel>("QuickDeviceColours").IsEnabled
                    && !app.Quick<Button>("QuickAmbientToggle").IsEnabled,
                "Unavailable lighting actions stay disabled"
            );
            CheckQuick(
                app.quickDeviceColours.Count == 5 && app.quickAmbientColours.Count == 5,
                "Five curated swatches in each lighting card"
            );
            app.settings.Presets.Add(
                new LightingPreset
                {
                    Name = "Green",
                    Colour = "#00FF00",
                    Brightness = 50,
                    Mode = 1,
                }
            );
            app.PopulateQuickPresets();
            CheckQuick(
                app.Quick<WrapPanel>("QuickPresets").Children.Count == 1,
                "Presets populate inside the device card"
            );
            CheckQuick(
                app.Quick<ScrollViewer>("QuickPresetArea").Visibility == Visibility.Visible,
                "Quick Panel keeps saved presets visible"
            );
            CheckQuick(
                app.quickScenePickerRow.Visibility == Visibility.Collapsed
                    && app.quickSceneSetup.Visibility == Visibility.Visible
                    && app.quickSceneArtwork.Children.Count == 1,
                "Without saved scenes the tray shows an illustration and setup action"
            );
            var evening = new SceneProfile { Name = "Evening", AmbientMode = "screen" };
            app.settings.Scenes = new System.Collections.Generic.List<SceneProfile>
            {
                new SceneProfile { Name = "Empty scene" },
                evening,
                new SceneProfile { Name = "Gaming", AmbientMode = "screen" },
            };
            app.activeScene = evening.Name;
            app.RefreshQuickScenes();
            var scenePicker = app.Quick<ComboBox>("QuickScenes");
            CheckQuick(
                app.Quick<Border>("QuickSceneCard").Visibility == Visibility.Visible
                    && scenePicker.Items.Count == 2
                    && ((ComboBoxItem)scenePicker.SelectedItem).Content.ToString() == "Evening ✓"
                    && Object.ReferenceEquals(((ComboBoxItem)scenePicker.SelectedItem).Tag, evening),
                "Quick Panel shows the active scene and keeps it available to reapply"
            );
            foreach (var sceneDesign in new[] { HaloDesign, FolioDesign, TraceDesign })
            {
                app.settings.QuickPanelLayout = sceneDesign;
                app.ApplyQuickPanelDesign();
                CheckQuick(app.quickSceneArtwork.Visibility == Visibility.Visible
                    && app.quickSceneArtwork.Children.Count == (sceneDesign == FolioDesign ? 2 : 1),
                    "The artwork shows only real, runnable scenes");
                app.busy = true;
                app.UpdateQuickSceneAction();
                CheckQuick(app.quickSceneTiles.All(tile => !tile.IsEnabled), "Scene artwork obeys busy gating");
                app.busy = false;
                app.UpdateQuickSceneAction();
            }
            app.settings.QuickPanelLayout = design;
            app.ApplyQuickPanelDesign();
            scenePicker.SelectedIndex = 1;
            CheckQuick(
                app.activeScene == evening.Name && !app.sceneOperating && app.Quick<Button>("QuickSceneRun").IsEnabled,
                "Changing the scene selection enables Run without applying the scene"
            );
            app.Find<Slider>("Brightness").Value = 67;
            app.draftOff = true;
            app.SelectQuickDeviceColour("#F39485");
            CheckQuick(
                !app.draftOff
                    && app.Find<RadioButton>("StaticMode").IsChecked == true
                    && app.Find<TextBox>("Hex").Text == "#F39485"
                    && app.Find<Slider>("Brightness").Value == 67,
                "Quick colour clears Off and keeps brightness"
            );
            var original = new Options
            {
                Mode = "screen",
                Colour = "#FF541F",
                Monitor = "fixture",
                Brightness = 55,
                Smoothing = 45,
                Rate = 20,
                Top = 41,
                Side = 15,
                Reverse = true,
                OffOnExit = true,
                StartWithWindows = true,
            };
            var selected = QuickAmbientOptions(original, "static", "#8cbfff");
            CheckQuick(
                selected.Mode == "static"
                    && selected.Colour == "#8CBFFF"
                    && selected.Brightness == 55
                    && selected.Top == 41
                    && selected.Reverse
                    && selected.StartWithWindows
                    && original.Mode == "screen"
                    && original.Colour == "#FF541F",
                "Ambient quick change preserves unrelated live settings and does not mutate its input"
            );
            app.RenderAmbient(
                new Reply
                {
                    Ok = true,
                    GuardsProcessId = true,
                    ProcessId = 37,
                    Title = "Running",
                    Detail = "Fixture",
                    Running = true,
                    SettingsKey = "fixture",
                    Settings = original,
                    Displays = new[]
                    {
                        new Display { Id = "fixture", Name = "Test display" },
                    },
                }
            );
            app.pointing = new PointingInventory(
                new[]
                {
                    new PointingDevice
                    {
                        Name = "Logitech fixture",
                        Instance = "USB\\fixture",
                        Transport = "USB",
                    },
                }
            );
            app.RenderWindowsPointers(app.pointing, null);
            app.MouseDraft();
            CheckQuick(
                app.Find<TextBlock>("MouseModel").Text == "Logitech fixture"
                    && app.Quick<TextBlock>("QuickMouseModel").Text == "Logitech fixture"
                    && app.Find<Border>("MouseControls").Visibility == Visibility.Collapsed
                    && app.Quick<ComboBox>("QuickMousePolling").Visibility == Visibility.Collapsed
                    && app.Quick<StackPanel>("QuickBatteryPanel").Visibility == Visibility.Collapsed,
                "Generic device name and controls on the page and in Quick Access"
            );
            app.quickPointer = new PointerTelemetry { Name = "Logitech fixture", Source = "Logitech HID++", Percent = 65 };
            app.UpdateTrayQuick();
            CheckQuick(
                app.Quick<StackPanel>("QuickBatteryPanel").Visibility == Visibility.Visible
                    && app.Quick<TextBlock>("QuickMouseBattery").Text == "65%"
                    && app.Quick<ComboBox>("QuickMousePolling").Visibility == Visibility.Collapsed,
                "Tray displays generic battery without exposing Viper-only controls"
            );
            app.quickPointer.Percent = 0;
            app.UpdateTrayQuick();
            CheckQuick(app.Quick<TextBlock>("QuickMouseBattery").Text == "0%"
                && !app.Quick<ComboBox>("QuickMousePolling").IsEnabled,
                "A measured zero on a read-only pointer is not a missing battery");
            app.RenderMouse(new MouseState { Polling = 1000, DpiX = 800, DpiY = 800, IdleSeconds = 120 });
            CheckQuick(app.Quick<TextBlock>("QuickMouseBattery").Text == "—"
                && app.Quick<ComboBox>("QuickMousePolling").IsEnabled,
                "A returning receiver must not inherit another pointer's battery");
            app.quickPointer = new PointerTelemetry { Name = "Previous pointer", Percent = 65 };
            app.pointing = new PointingInventory(new PointingDevice[0]);
            app.RenderWindowsPointers(app.pointing, null);
            app.MouseDraft();
            CheckQuick(app.Quick<TextBlock>("QuickMouseBattery").Text == "—"
                && app.Quick<StackPanel>("QuickBatteryPanel").Visibility == Visibility.Collapsed
                && !app.Quick<ComboBox>("QuickMousePolling").IsEnabled,
                "Empty inventory must clear stale telemetry and polling");
            app.quickMouse = new QuickMouseState
            {
                Polling = 8000,
                BatteryRaw = 187,
                ChargeKnown = true,
            };
            app.UpdateTrayQuick();
            CheckQuick(
                app.Quick<Button>("QuickAmbientToggle").IsEnabled
                    && app.Quick<Button>("QuickAmbientToggle").ToolTip.ToString() == "Pause ambient lighting",
                "Live ambient state enables Pause"
            );
            CheckQuick(
                app.Quick<TextBlock>("QuickMouseBattery").Text == "73%"
                    && app.Quick<Border>("QuickMouseBatteryFill").Width > 0,
                "Battery percentage and fill"
            );
            CheckQuick(
                app.Quick<ComboBox>("QuickMousePolling").Items.Count == 6
                    && app.Quick<ComboBox>("QuickMousePolling").IsEnabled
                    && (int)((ComboBoxItem)app.Quick<ComboBox>("QuickMousePolling").SelectedItem).Tag == 8000,
                "Polling controls available from known mouse state"
            );
            app.busy = true;
            app.SelectionChanged();
            app.AmbientDraft();
            CheckQuick(
                !app.Quick<Button>("QuickAmbientToggle").IsEnabled
                    && !app.Quick<Button>("QuickQuit").IsEnabled
                    && !scenePicker.IsEnabled
                    && !app.Quick<Button>("QuickSceneRun").IsEnabled
                    && !app.Quick<ComboBox>("QuickMousePolling").IsEnabled,
                "Actions disabled during operation"
            );
            app.busy = false;
            app.SelectionChanged();
            app.AmbientDraft();
            app.InvalidateMouse();
            CheckQuick(
                app.Quick<TextBlock>("QuickMouseBattery").Text == "—"
                    && !app.Quick<ComboBox>("QuickMousePolling").IsEnabled,
                "Reconnect invalidates quick mouse state"
            );
            int width = (int)app.quickWindow.Width;
            app.quickWindow.Measure(new Size(width, 900));
            app.quickWindow.Arrange(new Rect(0, 0, width, app.quickWindow.DesiredSize.Height));
            FlushQuickBindings();
            CheckQuick(!app.quickWindow.IsVisible && !app.window.IsVisible, "Layout must not show windows");
            CheckQuick(
                app.quickWindow.DesiredSize.Height < 650,
                "Quick Panel fits a normal desktop work area without excessive height"
            );
            if (preview != null)
            {
                app.quickMouse = new QuickMouseState
                {
                    Polling = 8000,
                    BatteryRaw = 187,
                    ChargeKnown = true,
                };
                app.Find<TextBlock>("SelectionSummary").Text = "3 devices selected";
                app.Find<TextBox>("Hex").Text = "#FF7A25";
                app.UpdateTrayQuick();
                app.Quick<WrapPanel>("QuickDeviceColours").IsEnabled = true;
                app.Quick<Button>("QuickOff").IsEnabled = true;
                var root = (FrameworkElement)app.quickWindow.Content;
                root.SetValue(
                    System.Windows.Documents.TextElement.ForegroundProperty,
                    app.quickWindow.Foreground
                );
                root.SetValue(
                    System.Windows.Documents.TextElement.FontFamilyProperty,
                    app.quickWindow.FontFamily
                );
                app.quickWindow.Content = null;
                root.Resources.MergedDictionaries.Add(app.quickWindow.Resources);
                root.Measure(new Size(width, Double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
                root.UpdateLayout();
                int height = (int)Math.Ceiling(root.ActualHeight);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var output = File.Create(preview))
                    encoder.Save(output);
            }
            app.quickWindow.Close();
            app.window.Close();
        }
    }
}

class TrayQuickTests
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (args.Length == 1 && args[0] == "--keyboard")
            {
                EmberRGB.App.VerifyTrayConstruction(keyboard: true);
                application.Shutdown();
                Console.WriteLine("PASS: Quick Panel editor keyboard focus and return in all three designs.");
                return 0;
            }
            EmberRGB.App.VerifyTrayConstruction(args.Length > 0 ? args[0] : null, args.Length > 1 ? args[1] : null);
            application.Shutdown();
            Console.WriteLine(
                "PASS: hidden popup construction, live brightness, integrated presets, colour setting isolation, ambient modes, battery, polling and busy/reconnect gating; no windows shown or hardware accessed."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
