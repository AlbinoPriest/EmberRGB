using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EmberRGB
{
    public sealed partial class App
    {
        public static void VerifyIntegrationShell(string output)
        {
            var app = new App();
            app.settings = new Settings();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(stream);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            app.ConfigureMonitoring();
            app.ConfigureMonitoringDetails();
            app.ConfigureSystemSpecs();
            app.ConfigureDisplays();
            app.ConfigureHomeAssistant();
            app.ConfigureScenes();
            app.ConfigureShell();
            var controls = new[] { "LightingNav", "AmbientNav", "MouseNav", "ScenesNav" };
            foreach (string id in controls)
                app.Find<Button>(id).Visibility = Visibility.Collapsed;
            app.UpdateSidebarGroups(false);
            if (app.Find<TextBlock>("SidebarControlsLabel").Visibility != Visibility.Collapsed
                || app.Find<Border>("SidebarDivider").Visibility != Visibility.Collapsed
                || app.Find<Border>("SidebarConnectionsDivider").Visibility != Visibility.Visible)
                throw new Exception("Empty controls group left its separator or hid the next group separator.");
            app.Find<Button>("HomeAssistantNav").Visibility = Visibility.Collapsed;
            app.UpdateSidebarGroups(true);
            if (app.Find<Border>("SidebarConnectionsDivider").Visibility != Visibility.Collapsed)
                throw new Exception("Empty connections group left a collapsed-sidebar separator.");
            app.Find<Button>("HomeAssistantNav").Visibility = Visibility.Visible;
            foreach (string id in controls)
                app.Find<Button>(id).Visibility = Visibility.Visible;
            app.UpdateSidebarGroups(false);
            if (app.Find<TextBlock>("SidebarControlsLabel").Visibility != Visibility.Visible
                || app.Find<Border>("SidebarDivider").Visibility != Visibility.Visible)
                throw new Exception("Re-enabled sidebar groups did not restore their headings.");
            if (app.haRemote.IsEnabled || app.haShutdown.IsEnabled)
                throw new Exception("Permission controls must wait for an authoritative helper snapshot");
            app.haLast = new HomeAssistantStatus
            {
                ServiceVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                Connected = true,
                State = "Connected",
                RustDesk = "Service running · connection not verified",
                Configuration = new HomeAssistantConfiguration
                {
                    Host = "broker.example.test",
                    Enabled = true,
                    AllowRustDesk = true,
                    AllowShutdown = true,
                },
            };
            app.HaRender(true);
            if (
                app.haSetup.Visibility != Visibility.Collapsed
                || app.haRepair.Visibility != Visibility.Visible
                || !app.haRemote.IsEnabled
                || app.haCancel.HorizontalAlignment != HorizontalAlignment.Left
            )
                throw new Exception("Configured Home Assistant controls lost their everyday layout");
            app.haWorking = true;
            app.HaEnable();
            if (app.haRemote.IsEnabled || app.haShutdown.IsEnabled)
                throw new Exception("Permission controls accept edits while a helper refresh is in flight");
            app.haWorking = false;
            app.HaEnable();
            var confirmed = app.haLast;
            app.haHost.Text = "unsaved-broker.example.test";
            app.HaUnknownSettings();
            if (
                app.haRemote.IsEnabled
                || app.haShutdown.IsEnabled
                || app.haRemote.IsChecked.HasValue
                || app.haHost.Text != "unsaved-broker.example.test"
            )
                throw new Exception(
                    "Unknown save outcome must disable permissions and preserve the connection draft"
                );
            app.haLast = confirmed;
            app.HaRender(true);
            var display = new DisplayScreen
            {
                Id = "fixture",
                DeviceName = @"\\.\DISPLAY1",
                Name = "ROG Swift PG34WCDN",
                Current = new DisplayMode
                {
                    Width = 3440,
                    Height = 1440,
                    Hertz = 360,
                },
                HdrSupported = true,
                HdrEnabled = false,
            };
            display.Modes.Add(display.Current);
            app.displaySync = true;
            app.displayChoice.ItemsSource = new[] { display };
            app.displayChoice.SelectedItem = display;
            app.displaySync = false;
            app.RenderDisplaySelection();
            var content = (FrameworkElement)app.window.Content;
            ((Panel)content).Background = app.window.Background;
            foreach (bool expanded in new[] { false, true })
            foreach (var size in new[] { new Size(720, 480), new Size(960, 640), new Size(1240, 800) })
            {
                app.settings.SidebarExpanded = expanded;
                app.UpdateShellLayout(size.Width, size.Height);
                foreach (string page in new[] { "DisplaysNav", "HomeAssistantNav", "ScenesNav" })
                {
                    var active =
                        page == "DisplaysNav" ? app.displaysPage
                        : page == "ScenesNav" ? app.scenesPage
                        : app.homeAssistantPage;
                    app.NavigateAdditionalPage(page, active);
                    content.Measure(size);
                    content.Arrange(new Rect(new Point(), size));
                    content.UpdateLayout();
                    foreach (string id in NavigationIds)
                    {
                        var nav = app.Find<Button>(id);
                        if (nav.ActualWidth < 40 || nav.ActualHeight < 40)
                            throw new Exception(
                                "Small navigation target: "
                                    + id
                                    + " "
                                    + nav.ActualWidth
                                    + " × "
                                    + nav.ActualHeight
                            );
                        if (((SidebarIcon)((StackPanel)nav.Content).Children[0]).IsActive != (id == page))
                            throw new Exception("Incorrect active icon: " + id);
                    }
                    if (
                        active.Visibility != Visibility.Visible
                        || app.additionalPages.Any(p =>
                            p.Key != page && p.Value.Visibility != Visibility.Collapsed
                        )
                    )
                        throw new Exception("Additional pages overlap");
                    if (output != null && (!expanded || size.Width == 1240))
                    {
                        var bitmap = new RenderTargetBitmap(
                            (int)size.Width,
                            (int)size.Height,
                            96,
                            96,
                            PixelFormats.Pbgra32
                        );
                        bitmap.Render(content);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using (
                            var file = File.Create(
                                Path.Combine(
                                    output,
                                    page
                                        + "-"
                                        + size.Width
                                        + "-"
                                        + (expanded ? "expanded" : "compact")
                                        + ".png"
                                )
                            )
                        )
                            encoder.Save(file);
                    }
                    app.MonitoringPage();
                    if (active.Visibility != Visibility.Collapsed)
                        throw new Exception("Monitoring did not dismiss " + page);
                    app.NavigateAdditionalPage(page, active);
                    app.Page(false);
                    if (active.Visibility != Visibility.Collapsed)
                        throw new Exception("Lighting did not dismiss " + page);
                }
            }
            foreach (string invalid in new[] { "", "ab", "!", "F1", null })
                if (DisplayShortcut.VirtualKey(invalid) != 0)
                    throw new Exception("Invalid shortcut accepted");
            if (DisplayShortcut.VirtualKey("9") != 57 || DisplayShortcut.VirtualKey("A") != 65)
                throw new Exception("Valid shortcut mapping lost");
            string scripts = HomeAssistantTemplates.Scripts("emberrgb/0123456789abcdef");
            foreach (
                System.Text.RegularExpressions.Match range in System.Text.RegularExpressions.Regex.Matches(
                    scripts,
                    @"range\((\d+),\s*(\d+)\)"
                )
            )
            {
                if (Int32.Parse(range.Groups[2].Value) - Int32.Parse(range.Groups[1].Value) > 100000)
                    throw new Exception(
                        "Generated request ID exceeds Home Assistant's Jinja sandbox range limit"
                    );
            }
            if (
                !scripts.Contains("confirm_shutdown | default(false) | bool")
                || !scripts.Contains("default: false")
            )
                throw new Exception("Shutdown script must require explicit confirmation");
            app.VerifySceneAmbientRoundTrip();
            var steamRoots = new[] { @"D:\SteamLibrary\steamapps\common\" };
            if (
                !SceneGameDetection.IsSteamGamePath(
                    @"D:\SteamLibrary\steamapps\common\Deadlock\game\bin\win64\deadlock.exe",
                    steamRoots
                )
                || SceneGameDetection.IsSteamGamePath(
                    @"D:\SteamLibrary\steamapps\common-old\game\game.exe",
                    steamRoots
                )
                || SceneGameDetection.IsSteamGamePath(
                    @"D:\SteamLibrary\steamapps\common\Game\CrashReporter.exe",
                    steamRoots
                )
            )
                throw new Exception("Steam game detection misclassified a library path.");
            app.BuildTrayQuick();
            if (
                app.Quick<Button>("QuickMainHdr") == null
                || app.Quick<Button>("QuickDisplaysOpen") == null
                || app.quickWindow.IsVisible
            )
                throw new Exception("Tray display controls are missing or opened during construction");
            app.VerifySceneTargets();
            app.quickWindow.Close();
            if (app.displayTimer.IsEnabled || app.monitorTimer.IsEnabled || app.window.IsVisible)
                throw new Exception("Offscreen UI test started work or displayed a window");
            app.DisposeDisplays();
            app.window.Close();
        }

        sealed class SceneLighting : ILighting
        {
            public string Firmware { get { return "fixture"; } }
            public bool HardwareEffects { get; set; }
            public List<AuraZone> Zones { get; set; }
            public readonly List<string> Writes = new List<string>();
            public string Reject;

            public void Dispose() { }
            public Task DiscoverAsync() { throw new Exception("Unexpected discovery"); }

            public Task ApplyAsync(IEnumerable<AuraZone> zones, byte red, byte green, byte blue, int mode)
            {
                string key = zones.Single().Key;
                Writes.Add(key);
                if (key == Reject)
                    throw new IOException("Write rejected");
                return Task.FromResult(true);
            }
        }

        void VerifySceneTargets()
        {
            var ids = new[] { "desk", "sleeping", "missing", "keyboard", "fault", "unknown" };
            var inventory = ids.Select(id => new AuraZone { Key = id, DeviceName = id, Name = id }).ToList();
            var fake = new SceneLighting
            {
                Zones = inventory.Where(z => z.Key != "sleeping" && z.Key != "missing").ToList(),
                Reject = "fault",
            };
            aura = fake;
            settings.RenameLightingZone("desk", "Desk strip");
            var prior = new LightingPreset { Colour = "#000000", Brightness = 100, Mode = 1 };
            LightingStateMemory.Remember(settings, LightingStateMemory.Copy(prior, ids.Take(5)));
            var desired = new LightingPreset { Colour = "#FF3300", Brightness = 80, Mode = 1 };
            var effect = LightingStateMemory.Copy(desired, new[] { "keyboard" });
            effect.Mode = 2;
            var scene = new SceneProfile
            {
                Name = "Fixture",
                Lighting = new List<LightingPreset>
                {
                    LightingStateMemory.Copy(desired, ids.Where(id => id != "keyboard")), effect,
                },
            };
            var result = new SceneResult();
            var snapshot = ReadScene(scene, result).GetAwaiter().GetResult();
            ApplySceneParts(scene, result, snapshot).GetAwaiter().GetResult();
            RememberSceneResult(scene, snapshot, result);
            ReportSceneResult(scene, result);
            if (!fake.Writes.SequenceEqual(new[] { "desk", "fault" }) || activeScene != null
                || !result.AppliedZones.SetEquals(new[] { "desk" }) || result.Unavailable.Count != 4
                || result.Failed.Count != 1 || quickSceneResult.Visibility != Visibility.Visible
                || quickSceneResult.Text != sceneStatus.Text
                || new[] { "Applied", "Desk strip", "Unavailable", "sleeping", "missing", "unsupported effect",
                    "no saved colour", "Failed", "fault", "Write rejected" }.Any(s => !sceneStatus.Text.Contains(s)))
                throw new Exception("Scene results must identify successful, missing and rejected targets.");
            var recovery = settings.PendingSceneRestore;
            if (!recovery.Lighting.SelectMany(p => p.Zones).SequenceEqual(new[] { "fault" })
                || !settings.Last.Zones.SequenceEqual(new[] { "desk" })
                || settings.DeviceStates.Any(p => p.Colour != (p.Zones.Single() == "desk" ? desired.Colour : prior.Colour)))
                throw new Exception("Only confirmed scene writes should update remembered colours.");

            fake.Reject = null;
            fake.Writes.Clear();
            var restored = new SceneResult();
            ApplySceneParts(recovery, restored).GetAwaiter().GetResult();
            if (!restored.Complete || !fake.Writes.SequenceEqual(new[] { "fault" }))
                throw new Exception("Recovery touched a successful scene target.");
            fake.Zones = inventory;
            fake.HardwareEffects = true;
            fake.Writes.Clear();
            LightingStateMemory.Remember(settings, LightingStateMemory.Copy(prior, new[] { "unknown" }));
            result = new SceneResult();
            snapshot = ReadScene(scene, result).GetAwaiter().GetResult();
            ApplySceneParts(scene, result, snapshot).GetAwaiter().GetResult();
            RememberSceneResult(scene, snapshot, result);
            ReportSceneResult(scene, result);
            if (!result.Complete || !fake.Writes.SequenceEqual(ids) || activeScene != scene.Name
                || settings.PendingSceneRestore != null || quickSceneResult.Visibility != Visibility.Collapsed
                || !scene.Lighting.SelectMany(p => p.Zones).OrderBy(k => k).SequenceEqual(ids.OrderBy(k => k)))
                throw new Exception("Reapplying after reconnect must recover the original zone IDs.");

            ambientTransport = request => Task.FromResult(new AmbientLite.Control.Reply
            {
                Ok = false, Error = "Companion asleep",
            });
            scene.AmbientMode = "screen";
            result = new SceneResult();
            snapshot = ReadScene(scene, result).GetAwaiter().GetResult();
            ApplySceneParts(scene, result, snapshot).GetAwaiter().GetResult();
            ambientTransport = null;
            if (!result.AppliedZones.SetEquals(ids) || !result.Unavailable.Single().Contains("Companion asleep")
                || result.Failed.Count != 0 || result.AmbientApplied || snapshot.AmbientMode != null)
                throw new Exception("An unavailable companion must not block or undo lighting.");
        }

        void VerifySceneAmbientRoundTrip()
        {
            var options = new AmbientLite.Control.Options
            {
                Mode = "screen",
                Colour = "#FF734D",
                Brightness = 65,
                Smoothing = 45,
                Warmth = 20,
                Rate = 40,
                Monitor = "fixture",
                Top = 41,
                Side = 15,
                HdrToneMapping = true,
                IgnoreBlackBars = true,
            };
            var reply = new AmbientLite.Control.Reply
            {
                Ok = true,
                GuardsProcessId = true,
                ProcessId = 37,
                Running = true,
                CaptureCalibration = true,
                Settings = options,
                SettingsKey = "fixture-key",
                Displays = new[]
                {
                    new AmbientLite.Control.Display { Id = "fixture", Name = "Ultrawide" },
                },
            };
            ambientTransport = request =>
            {
                if (request.Command == "apply")
                {
                    if (request.ExpectedKey != "fixture-key")
                        throw new Exception("Scene must use the current companion settings key.");
                    reply.Settings = request.Settings;
                }
                if (request.Command == "pause")
                    reply.Running = false;
                if (request.Command == "start")
                    reply.Running = true;
                return System.Threading.Tasks.Task.FromResult(reply);
            };
            RenderAmbient(reply);
            var scene = new SceneProfile
            {
                Name = "Evening",
                AmbientMode = "static",
                AmbientColour = "#9A5533",
                AmbientBrightness = 12,
            };
            var result = new SceneResult();
            var previous = ReadScene(scene, result).GetAwaiter().GetResult();
            ApplySceneParts(scene, result, previous).GetAwaiter().GetResult();
            if (!result.Complete || !result.AmbientApplied || reply.Running
                || reply.Settings.Mode != "static" || reply.Settings.Brightness != 12)
                throw new Exception("Scene did not apply ambient playback and colour options.");
            var restored = new SceneResult();
            ApplySceneParts(previous, restored).GetAwaiter().GetResult();
            if (
                !restored.Complete || !reply.Running
                || reply.Settings.Mode != "screen"
                || reply.Settings.Brightness != 65
                || reply.Settings.Colour != "#FF734D"
                || reply.Settings.Monitor != "fixture"
                || reply.Settings.HdrToneMapping != true
                || reply.Settings.IgnoreBlackBars != true
            )
                throw new Exception(
                    "Scene restoration changed ambient capture calibration or lost the previous setting."
                );
            var frame = new AmbientLite.Control.CapturePreview
            {
                Pixels = Convert.ToBase64String(
                    new byte[
                        AmbientLite.Control.CapturePreview.Width
                            * AmbientLite.Control.CapturePreview.Height
                            * 2
                    ]
                ),
                Strip = Convert.ToBase64String(new byte[213]),
                Right = 256,
                Bottom = 128,
                SideLeds = 15,
                TopLeds = 41,
            };
            captureFrameView.SetFrame(frame);
            captureFrameView.SetFrame(null);
            if (capturePreviewTimer.IsEnabled)
                throw new Exception("Hidden capture preview polled the companion.");
            ambientTransport = null;
            StopAmbientRecovery();
        }
    }
}

public static class IntegrationShellTests
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            string output = args.FirstOrDefault();
            if (output != null)
                Directory.CreateDirectory(output);
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            EmberRGB.App.VerifyIntegrationShell(output);
            application.Shutdown();
            Console.WriteLine(
                "PASS: nine-page navigation, compact/expanded hit targets, page isolation, rendering and shortcut key validation. No device changes or service installation."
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
