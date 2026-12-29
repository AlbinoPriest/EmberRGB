using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EmberRGB
{
    public sealed partial class App
    {
        static void DisplayLayoutCheck(bool good, string message)
        {
            if (!good)
                throw new Exception(message);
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
            app.displaySync = true;
            app.displayChoice.ItemsSource = new[] { fixture };
            app.displayChoice.SelectedItem = fixture;
            app.displaySync = false;
            app.RenderDisplaySelection();
            DisplayLayoutCheck(app.displayChoice.IsEnabled && app.displayModeChoice.IsEnabled
                && app.displayTry.IsEnabled && Equals(app.displayChoice.ToolTip, fixture.ToString()),
                "Populated display pickers must recover and expose the full display name");
            app.NavigateAdditionalPage("DisplaysNav", app.displaysPage);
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
