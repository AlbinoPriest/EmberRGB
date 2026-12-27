using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using AmbientLite.Control;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        static void AmbientLiveCheck(bool good, string message)
        {
            if (!good)
                throw new Exception(message);
        }

        static Reply AmbientFixture(Options options, string key, bool running = true)
        {
            return new Reply
            {
                Ok = true,
                GuardsProcessId = true,
                ProcessId = 37,
                Running = running,
                Title = "Fixture",
                Detail = "No hardware access",
                Settings = Wire.Decode<Options>(Wire.Encode(options)),
                SettingsKey = key,
                Displays = new[]
                {
                    new Display { Id = "fixture", Name = "Fixture monitor" },
                },
            };
        }

        public static async Task VerifyAmbientLive()
        {
            var app = new App { settings = new Settings() };
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            var initial = new Options
            {
                Mode = "screen",
                Colour = "#FF541F",
                Monitor = "fixture",
                Brightness = 55,
                Smoothing = 45,
                Rate = 40,
                Top = 41,
                Side = 15,
                Warmth = 35,
            };
            var calls = new List<Request>();
            var firstReply = new TaskCompletionSource<Reply>();
            app.ambientTransport = request =>
            {
                calls.Add(request);
                if (calls.Count == 1)
                    return firstReply.Task;
                return Task.FromResult(
                    AmbientFixture(
                        request.Settings ?? app.ambientBaseline,
                        "key" + calls.Count,
                        request.Command == "pause" ? false : app.ambient.Running
                    )
                );
            };
            app.RenderAmbient(AmbientFixture(initial, "initial"));
            AmbientLiveCheck(
                app.ambientPending == null && !app.ambientLiveTimer.IsEnabled && calls.Count == 0,
                "Reading settings must not queue writes"
            );
            AmbientLiveCheck(
                app.Find<Button>("AmbientApply").Visibility == Visibility.Collapsed,
                "Apply must not remain in the live UI"
            );
            AmbientLiveCheck(
                app.Find<Slider>("AmbientWarmth").IsEnabled && app.Find<Slider>("AmbientWarmth").Value == 35,
                "Supported warmth must load without write-back"
            );
            app.Find<Slider>("AmbientWarmth").Value = 60;
            app.Find<Slider>("AmbientBrightness").Value = 10;
            app.Find<Slider>("AmbientBrightness").Value = 20;
            app.Find<Slider>("AmbientBrightness").Value = 30;
            AmbientLiveCheck(
                app.ambientPending.Brightness == 30 && app.ambientLiveTimer.IsEnabled,
                "Dragging must retain only the latest pending value"
            );
            var sending = app.FlushAmbientLive();
            AmbientLiveCheck(
                calls.Count == 1
                    && calls[0].Settings.Warmth == 60
                    && calls[0].Settings.Brightness == 30
                    && calls[0].ExpectedKey == "initial",
                "One immutable latest snapshot including warmth should be sent"
            );
            AmbientLiveCheck(
                app.Find<StackPanel>("AmbientInputs").IsEnabled,
                "Live controls must stay enabled during transmission"
            );
            app.Find<Slider>("AmbientBrightness").Value = 80;
            AmbientLiveCheck(
                calls[0].Settings.Brightness == 30 && app.ambientPending.Brightness == 80,
                "An edit during transmission must not mutate the in-flight options"
            );
            firstReply.SetResult(AmbientFixture(calls[0].Settings, "key1"));
            await sending;
            AmbientLiveCheck(
                app.Find<Slider>("AmbientBrightness").Value == 80 && app.ambientBaseline.Brightness == 30,
                "An acknowledgement must not overwrite a newer UI edit"
            );
            await app.FlushAmbientLive();
            AmbientLiveCheck(
                calls.Count == 2
                    && calls[1].ExpectedKey == "key1"
                    && calls[1].Settings.Brightness == 80
                    && app.ambientBaseline.Brightness == 80
                    && !app.ambientLiveTimer.IsEnabled,
                "Final edit must follow the acknowledged version and drain the queue"
            );
            app.Find<TextBox>("AmbientHex").Text = "#F39485";
            app.Find<TextBox>("AmbientHex").Text = "#F3";
            await app.FlushAmbientLive();
            AmbientLiveCheck(
                calls.Count == 2 && app.ambientPending == null && !app.ambientLiveTimer.IsEnabled,
                "Incomplete text must cancel any older pending edit"
            );
            app.RenderAmbient(AmbientFixture(initial, "refreshed", false));
            AmbientLiveCheck(
                app.ambientPending == null && calls.Count == 2,
                "Refresh must load values without write-back"
            );
            app.Find<RadioButton>("AmbientStatic").IsChecked = true;
            await app.FlushAmbientLive();
            AmbientLiveCheck(
                calls.Count == 3
                    && calls[2].Command == "apply"
                    && calls[2].Settings.Mode == "static"
                    && !app.ambient.Running,
                "Mode choice must be applied automatically"
            );
            app.RenderAmbient(AmbientFixture(initial, "before-pause", true));
            app.Find<Slider>("AmbientBrightness").Value = 25;
            await app.AmbientCommand("pause");
            AmbientLiveCheck(
                calls.Count == 4
                    && calls[3].Command == "pause"
                    && !app.ambient.Running
                    && app.ambientPending == null
                    && !app.ambientLiveTimer.IsEnabled
                    && app.Find<Slider>("AmbientBrightness").Value == 55,
                "Pause must cancel unsent edits and display the acknowledged saved state"
            );
            app.Find<RadioButton>("AmbientStatic").IsChecked = true;
            await app.FlushAmbientLive();
            AmbientLiveCheck(
                calls.Count == 5 && !app.ambient.Running && calls[4].Command == "apply",
                "Editing settings must preserve explicit Pause and never send Start"
            );
            initial.Warmth = null;
            app.RenderAmbient(AmbientFixture(initial, "older-engine", false));
            AmbientLiveCheck(
                !app.Find<Slider>("AmbientWarmth").IsEnabled
                    && !app.AmbientOptions().Warmth.HasValue
                    && app.ambientPending == null,
                "Older engines must disable warmth without writing a new field"
            );
            app.ambientTransport = request =>
                Task.FromException<Reply>(new IOException("Fixture disconnect"));
            app.Find<Slider>("AmbientBrightness").Value = 45;
            await app.FlushAmbientLive();
            AmbientLiveCheck(
                app.ambient == null
                    && app.ambientPending == null
                    && !app.ambientLiveTimer.IsEnabled
                    && app.Find<TextBlock>("AmbientDetail").Text.Contains("Fixture disconnect"),
                "Disconnect must stop the queue and explain recovery, without retrying indefinitely"
            );
            AmbientLiveCheck(!app.window.IsVisible, "Fixture must not show an app or connect hardware");
            app.CancelAmbientLive();
            app.window.Close();
        }
    }
}

static class AmbientLiveTests
{
    [STAThread]
    static int Main()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(
            new DispatcherSynchronizationContext(application.Dispatcher)
        );
        Exception failure = null;
        application.Dispatcher.BeginInvoke(
            new Action(async () =>
            {
                try
                {
                    await App.VerifyAmbientLive();
                }
                catch (Exception e)
                {
                    failure = e;
                }
                finally
                {
                    application.Shutdown();
                }
            })
        );
        application.Run();
        if (failure != null)
        {
            Console.Error.WriteLine(failure);
            return 1;
        }
        Console.WriteLine(
            "PASS: ambient user-only live writes, bounded coalescing, edits during transmission, acknowledged versions, invalid text cancellation, refresh isolation and disconnect recovery; no windows or hardware used."
        );
        return 0;
    }
}
