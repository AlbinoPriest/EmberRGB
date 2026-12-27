using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        internal static void VerifyAppearance(Window fixture)
        {
            var app = new App { window = fixture, settings = new Settings() };
            app.InitializeAppearance();
            app.ConfigureAppearance();
            var accent = app.ThemeBrush("AccentBrush") as SolidColorBrush;
            foreach (var palette in AppearancePalette.Curated)
            {
                app.ApplyAppearance(palette);
                if (
                    ((SolidColorBrush)fixture.Background).Color != palette.Background
                    || accent.Color != palette.Accent
                )
                    throw new Exception(
                        "Live palette did not reach the window and shared accent: " + palette.Name
                    );
            }
            app.ApplyAppearance(AppearancePalette.Curated[0]);
            if (accent.Color != AppearancePalette.Curated[0].Accent)
                throw new Exception("Original accent did not restore");

            var custom = AppearancePalette.Curated[2].EditableColors();
            custom[4] = "#FFC089";
            var serializer = new DataContractJsonSerializer(typeof(Settings));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(
                    stream,
                    new Settings { Appearance = "Custom", AppearanceColors = custom }
                );
                stream.Position = 0;
                var reloaded = (Settings)serializer.ReadObject(stream);
                var palette = AppearancePalette.Resolve(reloaded);
                if (palette.Name != "Custom" || palette.Accent != Color.FromRgb(255, 192, 137))
                    throw new Exception("Custom palette did not survive settings serialization");
                reloaded.AppearanceColors[3] = reloaded.AppearanceColors[0];
                if (AppearancePalette.Resolve(reloaded).Name != "Original")
                    throw new Exception("Unreadable settings must fall back to Original");
            }
        }
    }
}

static class ThemeTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void Layout(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    [STAThread]
    static int Main()
    {
        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Window window;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                window = (Window)XamlReader.Load(stream);
            var text = new TextBox { Text = "800", Style = (Style)window.FindResource(typeof(TextBox)) };
            text.Measure(new Size(100, 100));
            Check(text.DesiredSize.Height <= 38, "Single-line input padding is doubled");
            var expansion = new Expander
            {
                Header = "More settings",
                Content = new TextBlock { Text = "Useful details", Height = 50 },
                Style = (Style)window.FindResource(typeof(Expander)),
            };
            Layout(expansion, 240, 90);
            var toggle = (ToggleButton)expansion.Template.FindName("HeaderToggle", expansion);
            toggle.IsChecked = true;
            Layout(expansion, 240, 90);
            Check(expansion.IsExpanded, "Expander header no longer opens content");
            toggle.IsChecked = false;
            Check(!expansion.IsExpanded, "Expander header no longer closes content");
            var items = new StackPanel();
            for (int i = 0; i < 20; i++)
                items.Children.Add(new Border { Height = 30 });
            var viewer = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = items,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Layout(viewer, 200, 120);
            viewer.ScrollToVerticalOffset(90);
            viewer.UpdateLayout();
            Check(
                viewer.VerticalOffset > 0 && viewer.ScrollableHeight > 0,
                "Vertical scrolling stopped working"
            );
            var vertical = (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);
            vertical.ApplyTemplate();
            Check(
                vertical.Template.FindName("PART_Track", vertical) is Track,
                "Vertical scrollbar track is absent"
            );
            var horizontalViewer = new ScrollViewer
            {
                Style = viewer.Style,
                Content = new Border { Width = 700, Height = 30 },
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Layout(horizontalViewer, 200, 70);
            var horizontal = (ScrollBar)
                horizontalViewer.Template.FindName("PART_HorizontalScrollBar", horizontalViewer);
            ScrollBar.ScrollToHorizontalOffsetCommand.Execute(100.0, horizontal);
            horizontalViewer.UpdateLayout();
            Check(
                horizontalViewer.HorizontalOffset > 0 && horizontal.ActualWidth > 100,
                "Horizontal scrolling or its drag target is broken"
            );
            var combo = new ComboBox { Style = (Style)window.FindResource(typeof(ComboBox)) };
            combo.Items.Add("First");
            combo.Items.Add("Second");
            combo.SelectedIndex = 1;
            Layout(combo, 200, 36);
            Check(
                combo.SelectionBoxItem.ToString() == "Second"
                    && combo.Template.FindName("PART_Popup", combo) != null,
                "Dropdown selection or popup contract is broken"
            );
            App.VerifyAppearance(window);
            Check(!window.IsVisible, "Theme checks must not show windows");
            window.Close();
            application.Shutdown();
            Console.WriteLine(
                "PASS: theme controls, live palette switching, original reset, custom persistence and contrast fallback; no windows shown."
            );
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
