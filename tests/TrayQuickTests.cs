using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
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

        public static void VerifyTrayConstruction(string preview = null)
        {
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureDisplays();
            app.BuildTrayQuick();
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
            CheckQuick(!HasQuickSlider(app.quickWindow), "Popup must not contain brightness sliders");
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
                app.Quick<Border>("QuickSceneCard").Visibility == Visibility.Collapsed,
                "Quick Panel hides the scene row when there are no saved scenes"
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
            app.quickPointer = null;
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
            EmberRGB.App.VerifyTrayConstruction(args.Length == 1 ? args[0] : null);
            application.Shutdown();
            Console.WriteLine(
                "PASS: hidden popup construction, no brightness sliders, integrated presets, colour setting isolation, ambient modes, battery, polling and busy/reconnect gating; no windows shown or hardware accessed."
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
