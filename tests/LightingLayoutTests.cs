using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        sealed class LayoutLighting : ILighting
        {
            public List<AuraZone> Zones { get; private set; }
            public string Firmware
            {
                get { return "Fixture"; }
            }
            public bool HardwareEffects
            {
                get { return false; }
            }

            public LayoutLighting()
            {
                Zones = new List<AuraZone>();
                foreach (
                    string device in new[]
                    {
                        "GMMK Pro ISO",
                        "G.Skill DDR5 Â· 0x71",
                        "G.Skill DDR5 Â· 0x73",
                        "ROG Maximus Z690 Hero",
                    }
                )
                    for (int i = 0; i < (device.Contains("Hero") ? 5 : 1); i++)
                        Zones.Add(
                            new AuraZone
                            {
                                DeviceName = device,
                                Name = i == 0 ? "Motherboard lighting" : "ARGB header " + i,
                                Key = device + ":" + i,
                                Count = 1,
                            }
                        );
            }

            public Task DiscoverAsync()
            {
                return Task.FromResult(true);
            }

            public Task ApplyAsync(IEnumerable<AuraZone> zones, byte r, byte g, byte b, int mode)
            {
                throw new Exception("Layout test must never write lighting");
            }

            public void Dispose() { }
        }

        public static void VerifyLightingLayout(string directory)
        {
            if (
                !new RgbDevice { Name = "" }.Incomplete
                || new RgbDevice { Name = "ROG Maximus Z690 Hero" }.Incomplete
            )
                throw new Exception("Incomplete backend inventory must be distinguished from a named device");
            var app = new App { settings = new Settings() };
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureShell();
            app.wheel = new ColourWheel();
            app.Find<ContentControl>("WheelHost").Content = app.wheel;
            app.AddColours();
            app.aura = new LayoutLighting();
            app.uxSync = true;
            app.RenderDevices(null);
            var zone = app.aura.Zones[0];
            string id = zone.Key;
            if (!app.settings.RenameLightingZone(id, "  Radiator fans  ")
                || app.settings.RenameLightingZone(id, new string('x', 41)))
                throw new Exception("Lighting names must trim whitespace and reject overlong labels.");
            var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Settings));
            using (var stream = new System.IO.MemoryStream())
            {
                serializer.WriteObject(stream, app.settings);
                stream.Position = 0;
                app.settings = (Settings)serializer.ReadObject(stream);
            }
            app.RenderDevices(new[] { id });
            if (zone.Key != id || !Equals(app.zones[zone].Content, "Radiator fans") || app.zones[zone].IsChecked != true)
                throw new Exception("Renaming must survive reload and preserve the original device selection.");
            app.settings.RenameLightingZone(id, "");
            app.RenderDevices(null);
            if (!Equals(app.zones[zone].Content, DiscoveredZoneName(zone)))
                throw new Exception("Clearing a custom name must restore the discovered label.");
            app.uxSync = false;
            app.uxReady = true;
            app.SelectionChanged();
            app.Page(false);
            var lastZone = app.zones[app.aura.Zones.Last()];
            var device = (StackPanel)app.deviceChecks[app.aura.Zones.Last().DeviceName].Parent;
            ((Expander)device.Children[1]).IsExpanded = true;
            lastZone.Content = new string('W', 40);
            var root = (FrameworkElement)app.window.Content;
            root.Resources.MergedDictionaries.Add(app.window.Resources);
            root.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, app.window.Foreground);
            root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, app.window.FontFamily);
            ((Panel)root).Background = app.window.Background;
            app.window.Content = null;
            foreach (int width in new[] { 720, 960, 1014, 1240 })
            foreach (bool expanded in new[] { false, true })
            {
                int height = width == 720 ? 480 : 650;
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(width, height);
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
                if (width == 720 && (lastZone.ActualHeight < lastZone.FontSize * 2
                    || lastZone.ActualHeight > app.Find<ScrollViewer>("DeviceScroll").ViewportHeight))
                    throw new Exception("Long zone names must wrap and fit the device viewport");
                var devices = app.Find<Grid>("LightingDevices");
                var controls = app.Find<ScrollViewer>("LightingControlsScroll");
                var left = devices.TransformToAncestor(root).TransformBounds(new Rect(devices.RenderSize));
                var right = controls.TransformToAncestor(root).TransformBounds(new Rect(controls.RenderSize));
                if (right.Left < left.Right + 8 || Math.Abs(right.Top - left.Top) > 1 || right.Right > width)
                    throw new Exception(
                        "Lighting columns stacked or escaped the viewport at "
                            + width
                            + " expanded="
                            + expanded
                    );
                var hex = app.Find<TextBox>("Hex");
                var hexBounds = hex.TransformToAncestor(root).TransformBounds(new Rect(hex.RenderSize));
                if (hexBounds.Right > right.Right - 10)
                    throw new Exception("Hex input is clipped at " + width + " expanded=" + expanded);
                if (
                    app.Find<Button>("ApplyButton").Visibility != Visibility.Collapsed
                    || app.liveLightingEdits.HasChanges
                )
                    throw new Exception("Layout must preserve live-control/no-write behavior");
                if (
                    width == 720
                    && (
                        controls.ScrollableHeight <= 0
                        || app.Find<ScrollViewer>("DeviceScroll").ScrollableHeight <= 0
                    )
                )
                    throw new Exception("Small windows must keep both columns scrollable");
                if (directory != null)
                {
                    Directory.CreateDirectory(directory);
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (
                        var file = File.Create(
                            Path.Combine(
                                directory,
                                "lighting-" + width + (expanded ? "-expanded" : "-rail") + ".png"
                            )
                        )
                    )
                        png.Save(file);
                }
            }
            app.window.Content = root;
            app.window.Close();
        }
    }
}

static class LightingLayoutTests
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.VerifyLightingLayout(args.Length > 0 ? args[0] : null);
            application.Shutdown();
            Console.WriteLine(
                "PASS: original two-column lighting layout at 720/960/1014/1240 px with both sidebar states, bounded inputs and independent scrolling; no hardware writes or settings changes."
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
