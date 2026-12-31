using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed partial class App
    {
        static void DisplayLayoutCheck(bool good, string message)
        {
            if (!good)
                throw new Exception(message);
        }

        sealed class DisplayInventoryFixture : IDisplayBackend
        {
            public List<DisplayScreen> Screens;
            public List<DisplayScreen> Read()
            {
                if (Screens == null)
                    throw new IOException("Fixture unavailable");
                return Screens;
            }
            public DisplayBackup Capture() { throw new NotSupportedException(); }
            public void Validate(string id, DisplayMode mode) { throw new NotSupportedException(); }
            public void Apply(string id, DisplayMode mode) { throw new NotSupportedException(); }
            public void SetHdr(string id, bool enabled) { throw new NotSupportedException(); }
            public void Restore(DisplayBackup backup) { throw new NotSupportedException(); }
        }

        void ReadDisplayFixture()
        {
            var frame = new DispatcherFrame();
            window.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await ReadDisplays(); }
                finally { frame.Continue = false; }
            }));
            Dispatcher.PushFrame(frame);
        }

        public static void VerifyDisplayLayout(string directory)
        {
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureDisplays();
            app.ConfigureShell();
            app.RenderDisplaySelection();
            DisplayLayoutCheck(!app.displayChoice.IsEnabled && !app.displayModeChoice.IsEnabled
                && !app.displayTry.IsEnabled && app.displayRefresh.IsEnabled,
                "Empty display pickers must stay disabled while Refresh remains available");
            var fixture = new DisplayScreen
            {
                Id = "fixture-monitor",
                Name = "ASUS ROG Swift PG34WCDN",
                DeviceName = "DISPLAY1",
                Current = new DisplayMode
                {
                    Width = 3440,
                    Height = 1440,
                    Hertz = 360,
                },
                HdrEnabled = false,
                HdrSupported = true,
            };
            fixture.Modes.Add(fixture.Current);
            fixture.Modes.Add(
                new DisplayMode
                {
                    Width = 3440,
                    Height = 1440,
                    Hertz = 240,
                }
            );
            app.SetDisplayInventory(new List<DisplayScreen> { fixture }, fixture.Id);
            DisplayLayoutCheck(app.displayChoice.IsEnabled && app.displayModeChoice.IsEnabled
                && app.displayTry.IsEnabled && Equals(app.displayChoice.ToolTip, fixture.ToString()),
                "Populated display pickers must recover and expose the full display name");
            app.NavigateAdditionalPage("DisplaysNav", app.displaysPage);
            var backend = new DisplayInventoryFixture();
            app.displayBackend = backend;
            app.ReadDisplayFixture();
            DisplayLayoutCheck(app.displayInventory.Count == 0 && app.SelectedDisplay == null
                && !app.displayChoice.IsEnabled && !app.displayTry.IsEnabled && !app.displayHdr.IsEnabled
                && app.displayRefresh.IsEnabled, "Failed enumeration left stale display actions");
            backend.Screens = new List<DisplayScreen>();
            app.ReadDisplayFixture();
            DisplayLayoutCheck(app.SelectedDisplay == null && !app.displayModeChoice.IsEnabled,
                "An empty inventory should have no display modes");
            backend.Screens.Add(fixture);
            backend.Screens.Insert(0, new DisplayScreen
            {
                Id = "other", DeviceName = "DISPLAY2", Name = "Other", Current = fixture.Current,
            });
            fixture.HdrEnabled = null;
            app.ReadDisplayFixture();
            DisplayLayoutCheck(app.SelectedDisplay == fixture && app.displayTry.IsEnabled
                && !app.displayHdr.IsEnabled && !app.displayHdrNote.Text.Contains("HDR is off"),
                "Unknown HDR state must not be presented as off");
            fixture.HdrEnabled = false;
            fixture.HdrBlocked = true;
            app.RenderDisplaySelection();
            DisplayLayoutCheck(!app.displayHdr.IsEnabled, "Policy-blocked HDR must be disabled");
            fixture.HdrBlocked = false;
            app.RenderDisplaySelection();
            DisplayLayoutCheck(app.displayHdr.IsEnabled && app.displayHdr.IsChecked == false,
                "Supported HDR must recover in the off state");
            app.BuildTrayQuick();
            var quickHdr = app.Quick<Button>("QuickMainHdr");
            var profile = new DisplayProfile
            {
                DisplayId = fixture.Id, Width = 3440, Height = 1440, Hertz = 240, Hdr = true,
            };
            var apply = new Button { Tag = profile };
            app.quickDisplayProfiles.Children.Add(apply);
            app.SetQuickDisplayCapabilities(backend.Screens, "DISPLAY2");
            DisplayLayoutCheck(!quickHdr.IsEnabled && apply.IsEnabled,
                "A supported secondary display must not enable main HDR");
            fixture.HdrSupported = false;
            app.RenderDisplaySelection();
            app.SetQuickDisplayCapabilities(backend.Screens, "DISPLAY1");
            DisplayLayoutCheck(!app.displayHdr.IsEnabled && !quickHdr.IsEnabled && !apply.IsEnabled,
                "Unsupported HDR must disable the toggle and incompatible profile");
            fixture.HdrSupported = true;
            backend.Screens[0].DeviceName = fixture.DeviceName;
            app.RenderDisplaySelection();
            app.SetQuickDisplayCapabilities(backend.Screens, "DISPLAY1");
            DisplayLayoutCheck(!app.displayTry.IsEnabled && !app.displayHdr.IsEnabled
                && !quickHdr.IsEnabled && !apply.IsEnabled, "Mirrored displays cannot be changed independently");
            backend.Screens[0].DeviceName = "DISPLAY2";
            profile.Hertz = 999;
            app.RenderDisplaySelection();
            app.SetQuickDisplayCapabilities(backend.Screens, "DISPLAY1");
            DisplayLayoutCheck(app.displayTry.IsEnabled && quickHdr.IsEnabled && !apply.IsEnabled,
                "Reconnected screen must only enable advertised modes");
            app.quickWindow.Close();
            app.displayStatus.Text = "Fixture readings. No device changes.";
            foreach (int width in new[] { 720, 960, 1280 })
            {
                int height = width == 720 ? 480 : 720;
                app.UpdateShellLayout(width, height);
                var content = (FrameworkElement)app.window.Content;
                var rootPanel = content as Panel;
                if (rootPanel != null)
                    rootPanel.Background = app.window.Background;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                DisplayLayoutCheck(app.displaysPage.ActualWidth > 400, "Display page is too narrow");
                DisplayLayoutCheck(
                    app.displayChoice.ActualWidth <= app.displaysPage.ActualWidth,
                    "Display picker overflows"
                );
                if (directory != null)
                {
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(directory, "displays-" + width + ".png")))
                        encoder.Save(file);
                }
            }
            app.displayConfirm.Visibility = Visibility.Visible;
            app.displayCountdown.Text = "Keep this mode? Reverting in 15s";
            app.displaysPage.ScrollToTop();
            app.UpdateShellLayout(720, 480);
            var root = (FrameworkElement)app.window.Content;
            root.Measure(new Size(720, 480));
            root.Arrange(new Rect(0, 0, 720, 480));
            root.UpdateLayout();
            var bounds = app
                .displayConfirm.TransformToAncestor(app.displaysPage)
                .TransformBounds(new Rect(app.displayConfirm.RenderSize));
            DisplayLayoutCheck(
                bounds.Top >= 0 && bounds.Bottom <= app.displaysPage.ActualHeight,
                "Confirmation must be visible without scrolling at minimum window size"
            );
            DisplayLayoutCheck(
                !app.window.IsVisible && !app.displayTimer.IsEnabled,
                "Layout tests must not show windows or start timers"
            );
            app.DisposeDisplays();
            app.window.Close();
        }
    }
}

public static class DisplayLayoutTests
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            string directory = args.FirstOrDefault();
            if (directory != null)
                Directory.CreateDirectory(directory);
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            EmberRGB.App.VerifyDisplayLayout(directory);
            application.Shutdown();
            Console.WriteLine(
                "Display layout checks passed: compact/wide layout, bounded picker, visible rollback confirmation, no window or device writes."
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
