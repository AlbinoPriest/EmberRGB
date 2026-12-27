using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using AmbientLite.Control;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        static void RecoveryCheck(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        static Reply RecoveryReply(
            bool running,
            bool startup = true,
            string title = "Your lights need a moment."
        )
        {
            return new Reply
            {
                Ok = true,
                GuardsProcessId = true,
                ProcessId = 37,
                Companion = true,
                Running = running,
                Title = title,
                Detail = "Isolated fixture",
                SettingsKey = "fixture",
                Settings = new Options
                {
                    Mode = "screen",
                    Colour = "#FF5923",
                    Monitor = "fixture",
                    Brightness = 70,
                    Rate = 40,
                    Top = 41,
                    Side = 15,
                    StartLighting = startup,
                },
                Displays = new[]
                {
                    new Display { Id = "fixture", Name = "Fixture" },
                },
            };
        }

        static async Task VerifyAmbientMonitorBinding(App app)
        {
            var wanted = new AmbientMonitorPreference { Identity = "physical-main", Name = "Main monitor" };
            var inventory = new List<DisplayScreen>
            {
                new DisplayScreen
                {
                    Id = "physical-main",
                    DeviceName = "DISPLAY2",
                    Name = "Main monitor",
                },
                new DisplayScreen
                {
                    Id = "physical-side",
                    DeviceName = "DISPLAY1",
                    Name = "Side monitor",
                },
            };
            app.ambientMonitorRead = () => Task.FromResult(inventory);
            app.ambientMonitorLoad = () => wanted;
            int saves = 0;
            app.ambientMonitorSave = value =>
            {
                wanted = value;
                saves++;
            };
            var current = RecoveryReply(true);
            current.Settings.Monitor = "DISPLAY1";
            current.Displays = new[]
            {
                new Display { Id = "DISPLAY1" },
                new Display { Id = "DISPLAY2" },
            };
            var calls = new List<Request>();
            app.ambientTransport = request =>
            {
                calls.Add(request);
                if (request.Command == "pause")
                    current.Running = false;
                if (request.Command == "apply")
                {
                    RecoveryCheck(
                        request.ExpectedKey == current.SettingsKey,
                        "Monitor restore must use the latest settings fingerprint"
                    );
                    current.Settings = request.Settings;
                    current.SettingsKey = "applied";
                }
                if (request.Command == "start")
                    current.Running = true;
                return Task.FromResult(current);
            };
            var restored = await app.RestoreAmbientMonitor(current);
            RecoveryCheck(
                calls.Count == 3
                    && calls[0].Command == "pause"
                    && calls[1].Command == "apply"
                    && calls[2].Command == "start"
                    && restored.Settings.Monitor == "DISPLAY2"
                    && restored.Running
                    && saves == 0,
                "Renumbering must restore the saved physical display without replacing its identity"
            );
            calls.Clear();
            await app.RestoreAmbientMonitor(current);
            RecoveryCheck(calls.Count == 0, "Correct physical display must require no writes");
            current.Displays = new[] { new Display { Id = "DISPLAY1" } };
            calls.Clear();
            bool stale = false;
            try
            {
                await app.RestoreAmbientMonitor(current);
            }
            catch (AmbientMonitorSnapshotException)
            {
                stale = true;
            }
            RecoveryCheck(
                stale && !current.Running && calls.Count == 1 && saves == 0,
                "Stale worker display lists must pause and request refresh, not guess another screen"
            );
            current.Displays = new[]
            {
                new Display { Id = "DISPLAY1" },
                new Display { Id = "DISPLAY2" },
            };
            current.Running = true;
            inventory.RemoveAt(0);
            calls.Clear();
            bool missing = false;
            try
            {
                await app.RestoreAmbientMonitor(current);
            }
            catch (IOException)
            {
                missing = true;
            }
            RecoveryCheck(
                missing
                    && calls.Count == 1
                    && calls[0].Command == "pause"
                    && !current.Running
                    && wanted.Identity == "physical-main"
                    && saves == 0,
                "Disconnected preferred monitor must pause and preserve identity rather than adopt a fallback"
            );
            inventory.Add(
                new DisplayScreen
                {
                    Id = "physical-main",
                    DeviceName = "DISPLAY3",
                    Name = "Main monitor",
                }
            );
            current.Displays = new[]
            {
                new Display { Id = "DISPLAY1" },
                new Display { Id = "DISPLAY3" },
            };
            calls.Clear();
            await app.RestoreAmbientMonitor(current);
            RecoveryCheck(
                current.Settings.Monitor == "DISPLAY3"
                    && !current.Running
                    && calls.Count == 1
                    && calls[0].Command == "apply",
                "Reconnect under another number must restore the preference while preserving Pause"
            );
            await app.RememberAmbientMonitor("DISPLAY1", true);
            RecoveryCheck(
                wanted.Identity == "physical-side" && saves == 1,
                "An explicit new selection must persist its physical identity"
            );
            wanted = null;
            await app.RememberAmbientMonitor("DISPLAY3");
            RecoveryCheck(
                wanted.Identity == "physical-main" && saves == 2,
                "Legacy selection must migrate once"
            );
            await app.RememberAmbientMonitor("DISPLAY1");
            RecoveryCheck(
                wanted.Identity == "physical-main" && saves == 2,
                "A later fallback snapshot must not overwrite a migrated preference"
            );
            inventory.Add(new DisplayScreen { Id = "physical-main", DeviceName = "DISPLAY4" });
            RecoveryCheck(wanted.Resolve(inventory) == null, "Ambiguous identities must not guess");
            inventory.RemoveAt(inventory.Count - 1);
            calls.Clear();
            current.Running = true;
            current.CanRefreshDisplays = true;
            current.Settings.Monitor = "DISPLAY1";
            restored = await app.RefreshAmbientDisplays(current);
            RecoveryCheck(
                String.Join(",", calls.ConvertAll(r => r.Command)) == "pause,refresh-displays,apply,start"
                    && restored.Running
                    && restored.Settings.Monitor == "DISPLAY3"
                    && saves == 2,
                "A display update must refresh the same paused worker and resume only on the verified screen"
            );
            calls.Clear();
            inventory.RemoveAt(1);
            try
            {
                await app.RefreshAmbientDisplays(current);
            }
            catch (AmbientMonitorUnavailableException error)
            {
                RecoveryCheck(
                    error.Current == current && !current.Running && app.ambientResumeAfterMonitor,
                    "A missing screen must retain paused engine and playback intent"
                );
            }
            RecoveryCheck(
                !calls.Exists(r => r.Command == "apply" || r.Command == "start"),
                "A missing screen must never adopt the worker fallback"
            );
            calls.Clear();
            inventory.Add(new DisplayScreen { Id = "physical-main", DeviceName = "DISPLAY3" });
            await app.RefreshAmbientDisplays(current);
            RecoveryCheck(
                current.Running && calls.Count == 2 && calls[1].Command == "start",
                "Reconnecting the same screen must resume previously active playback"
            );
            calls.Clear();
            bool duringRefresh = false;
            var normal = app.ambientTransport;
            app.ambientTransport = async request =>
            {
                var answer = await normal(request);
                if (request.Command == "refresh-displays")
                {
                    app.AmbientUserIntent("off");
                    duringRefresh = true;
                }
                return answer;
            };
            await app.RefreshAmbientDisplays(current);
            RecoveryCheck(
                duringRefresh && !current.Running && !calls.Exists(r => r.Command == "start"),
                "Off during topology recovery must win"
            );
            app.ambientTransport = normal;
            calls.Clear();
            current.Companion = false;
            await app.RefreshAmbientDisplays(current);
            RecoveryCheck(
                calls.Count == 0,
                "Display changes must never interrupt a separately started standalone engine"
            );
            current.Companion = true;
            current.Running = true;
            current.Settings.Mode = "static";
            current.Settings.Monitor = "DISPLAY1";
            inventory.RemoveAt(1);
            calls.Clear();
            await app.RefreshAmbientDisplays(current);
            await app.RestoreAmbientMonitor(current);
            RecoveryCheck(
                current.Running && calls.Count == 0 && wanted.Identity == "physical-main",
                "Static lighting must ignore a missing capture screen and keep its saved identity"
            );
            var screenOptions = Wire.Decode<Options>(Wire.Encode(current.Settings));
            screenOptions.Mode = "screen";
            bool keptStatic = false;
            try
            {
                await app.AmbientMonitorCall("apply", current, screenOptions);
            }
            catch (AmbientMonitorUnavailableException error)
            {
                keptStatic = error.Current.Running && error.Current.Settings.Mode == "static";
            }
            RecoveryCheck(
                keptStatic && calls.Count == 0,
                "An unavailable capture target must leave healthy static output active"
            );
            inventory.Add(new DisplayScreen { Id = "physical-main", DeviceName = "DISPLAY3" });
            await app.AmbientMonitorCall("apply", current, screenOptions);
            RecoveryCheck(
                current.Running
                    && current.Settings.Monitor == "DISPLAY3"
                    && String.Join(",", calls.ConvertAll(r => r.Command)) == "refresh-displays,apply",
                "Screen sync must start on the saved monitor after static mode spans display renumbering"
            );
            current.GuardsProcessId = false;
            calls.Clear();
            bool rejected = false;
            try
            {
                await app.AmbientMonitorCall("off", current);
            }
            catch (IOException)
            {
                rejected = true;
            }
            RecoveryCheck(
                rejected && calls.Count == 0,
                "A legacy status cannot authorize an unbound hardware write"
            );
        }

        public static async Task VerifyAmbientRecovery()
        {
            var plan = new AmbientRecoveryPlan();
            RecoveryCheck(plan.Failed() == 0, "Recovery must be opt-in");
            plan.SetWanted(true);
            foreach (int delay in new[] { 2, 5, 10, 20, 40, 60 })
                RecoveryCheck(plan.Failed() == delay, "Backoff changed");
            RecoveryCheck(plan.Failed() == 0, "Failures must stop after a finite budget");
            plan.Healthy();
            RecoveryCheck(plan.Failed() == 2, "A healthy episode must reset the budget");
            plan.SetWanted(false);
            RecoveryCheck(plan.Failed() == 0, "Pause must prevent retries");
            var app = new App
            {
                settings = new Settings(),
                ambientRecoveryLog = message => { },
                ambientMonitorLoad = () => null,
                ambientMonitorSave = value => { },
                ambientMonitorRead = () =>
                    Task.FromResult(
                        new List<DisplayScreen>
                        {
                            new DisplayScreen
                            {
                                Id = "fixture-id",
                                DeviceName = "fixture",
                                Name = "Fixture",
                            },
                        }
                    ),
            };
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            app.ConfigureAmbient();
            var calls = new List<string>();
            Reply current = RecoveryReply(false);
            app.RenderAmbient(current);
            app.ambientTransport = request =>
            {
                calls.Add(request.Command);
                if (request.Command == "start")
                    current = RecoveryReply(true);
                return Task.FromResult(current);
            };
            app.ambientRecovery.SetWanted(true);
            app.ambientAllowPausedStart = true;
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                String.Join(",", calls) == "status,start" && app.ambient.Running,
                "A stopped attached engine must be started rather than treated as connected success"
            );
            RecoveryCheck(
                app.ambientRecovery.Failures == 1,
                "A Start acknowledgement alone must not clear the retry budget"
            );
            calls.Clear();
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.Count == 1 && calls[0] == "status" && app.ambientRecovery.Failures == 0,
                "Healthy engine must only receive a status query"
            );
            current.Settings.Mode = "static";
            calls.Clear();
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.Count == 1 && !app.ambientRecoveryTimer.IsEnabled && app.ambientRecovery.Wanted,
                "A confirmed static colour must park the status timer until an event"
            );
            app.AmbientUserIntent("pause");
            calls.Clear();
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.Count == 0 && !app.ambientRecoveryTimer.IsEnabled,
                "Explicit pause must cancel all automatic work"
            );
            app.AmbientRecoveryEvent();
            RecoveryCheck(!app.ambientRecoveryTimer.IsEnabled, "Device notifications must not undo pause");
            app.ambientRecovery.SetWanted(true);
            current = RecoveryReply(false, true, "Taking a little pause.");
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                !app.ambientRecovery.Wanted && calls.Count == 1,
                "Standalone pause must be respected"
            );
            calls.Clear();
            app.ambientRecovery.SetWanted(true);
            app.ambientNeedsStartupChoice = true;
            current = RecoveryReply(false, false);
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                !app.ambientRecovery.Wanted && calls.Count == 1,
                "Delayed startup attachment must honor StartLighting=false"
            );
            app.ambientRecovery.SetWanted(true);
            app.ambientAllowPausedStart = true;
            app.ambientTransport = request =>
            {
                calls.Add(request.Command);
                return Task.FromResult(RecoveryReply(false));
            };
            calls.Clear();
            for (int i = 0; i < 7; i++)
                await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.FindAll(c => c == "start").Count == 6 && !app.ambientRecoveryTimer.IsEnabled,
                "Repeated immediate worker failures must stop, without an endless retry loop"
            );
            app.ambientRecovery.SetWanted(true);
            app.ambientAllowPausedStart = true;
            calls.Clear();
            var status = new TaskCompletionSource<Reply>();
            app.ambientTransport = request =>
            {
                calls.Add(request.Command);
                return status.Task;
            };
            var pending = app.CheckAmbientRecovery();
            app.AmbientUserIntent("off");
            status.SetResult(RecoveryReply(false));
            await pending;
            RecoveryCheck(
                calls.Count == 1 && !app.ambientRecoveryTimer.IsEnabled,
                "Off during an in-flight status must prevent a delayed Start"
            );
            app.ambientRecovery.SetWanted(true);
            app.ambientTransport = request =>
            {
                calls.Add(request.Command);
                return Task.FromException<Reply>(new IOException("Fixture timeout"));
            };
            calls.Clear();
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.Count == 1 && app.ambientRecoveryTimer.IsEnabled,
                "Transient pipe failure must schedule bounded recovery"
            );
            app.AmbientRecoveryEvent(true);
            RecoveryCheck(!app.ambientRecoveryTimer.IsEnabled, "Suspend must stop recovery");
            app.AmbientRecoveryEvent();
            RecoveryCheck(app.ambientRecoveryTimer.IsEnabled, "Resume must rearm wanted lighting");
            app.StopAmbientRecovery();
            await VerifyAmbientMonitorBinding(app);
            app.quitting = true;
            calls.Clear();
            await app.CheckAmbientRecovery();
            RecoveryCheck(
                calls.Count == 0 && !app.window.IsVisible,
                "Exit must cancel work without showing windows"
            );
            app.window.Close();
        }
    }
}

static class AmbientRecoveryTests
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
                    await App.VerifyAmbientRecovery();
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
            "PASS: failed-start recovery, delayed saved choices, finite backoff, healthy status-only checks, pause/off races, standalone pause, resume and shutdown; no hardware, visible windows or display changes."
        );
        return 0;
    }
}
