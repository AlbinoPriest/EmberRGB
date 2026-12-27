using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class App
    {
        public static void VerifyLiveMouseUi()
        {
            var app = new App();
            app.settings = new Settings();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                app.window = (Window)XamlReader.Load(xaml);
            app.ConfigureUx();
            app.ConfigureMouse();
            var state = new MouseState
            {
                DpiX = 800,
                DpiY = 800,
                Polling = 1000,
                IdleSeconds = 180,
                Firmware = "fixture",
            };
            app.RenderMouse(state);
            LiveMouseTests.Check(
                app.mousePending == null && !app.mouseLiveTimer.IsEnabled,
                "Reading mouse state must not queue writes"
            );
            LiveMouseTests.Check(
                app.Find<Button>("MouseApply").Visibility == Visibility.Collapsed,
                "Mouse Apply must be absent from everyday controls"
            );
            app.mouseRates[2000].IsChecked = true;
            app.mouseLiveTimer.Stop();
            LiveMouseTests.Check(
                app.mousePending.Polling == 2000 && app.mousePending.X == 800,
                "Polling must queue immediately without changing DPI"
            );
            app.Find<TextBox>("MouseDpiX").Text = "1600";
            LiveMouseTests.Check(
                app.mousePending.X == 800,
                "Typing a DPI value must not commit intermediate valid digits"
            );
            app.CommitMouseFields(true, false, false);
            app.mouseLiveTimer.Stop();
            LiveMouseTests.Check(
                app.mousePending.X == 1600 && app.mousePending.Y == 1600 && app.mousePending.Polling == 2000,
                "DPI commit must merge the latest polling target and linked axis"
            );
            app.Find<TextBox>("MouseDpiX").Text = "80";
            app.CommitMouseFields(true, false, false);
            app.mouseLiveTimer.Stop();
            LiveMouseTests.Check(
                app.mousePending.X == 1600,
                "Invalid DPI must never replace a valid queued value"
            );
            app.mouseRates[4000].IsChecked = true;
            app.mouseLiveTimer.Stop();
            LiveMouseTests.Check(
                app.mousePending.Polling == 4000 && app.mousePending.X == 1600,
                "Polling must remain usable without committing an invalid DPI draft"
            );
            app.RenderMouse(state, true);
            LiveMouseTests.Check(
                app.Find<TextBox>("MouseDpiX").Text == "80",
                "Confirmed reads must not overwrite a newer draft"
            );
            app.mouseInFlight = app.mousePending;
            app.mousePending = null;
            app.mouseWriteActive = true;
            app.Find<TextBox>("MouseDpiX").Text = "800";
            app.CommitMouseFields(true, false, false);
            app.mouseLiveTimer.Stop();
            LiveMouseTests.Check(
                app.mousePending != null && app.mousePending.X == 800 && app.mousePending.Polling == 4000,
                "A return to the original DPI during a write must still queue the final request"
            );
            app.InvalidateMouse();
            LiveMouseTests.Check(
                app.mousePending == null && !app.mouseLiveTimer.IsEnabled,
                "Disconnect must cancel queued writes"
            );
            app.window.Close();
        }
    }
}

static class LiveMouseTests
{
    public static void Check(bool good, string message)
    {
        if (!good)
            throw new Exception(message);
    }

    static void MustFail(Action action, string message)
    {
        try
        {
            action();
        }
        catch (IOException)
        {
            return;
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new Exception(message);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            var before = new MouseState
            {
                DpiX = 800,
                DpiY = 800,
                Polling = 1000,
                IdleSeconds = 180,
            };
            var target = MouseSettingsTarget.From(before);
            int writes = 0;
            target.Apply(before, () => before, (x, y) => writes++, hz => writes++, idle => writes++);
            Check(writes == 0, "Unchanged settings must not send SET commands");
            target.Polling = 2000;
            var actual = new MouseState
            {
                DpiX = 800,
                DpiY = 800,
                Polling = 1000,
                IdleSeconds = 180,
            };
            target.Apply(
                before,
                () => actual,
                (x, y) =>
                {
                    writes++;
                    actual.DpiX = x;
                    actual.DpiY = y;
                },
                hz =>
                {
                    writes++;
                    actual.Polling = hz;
                },
                idle =>
                {
                    writes++;
                    actual.IdleSeconds = idle;
                }
            );
            Check(
                writes == 1 && actual.Polling == 2000,
                "A polling edit must write only polling and verify it"
            );
            int rejectedWrites = 0;
            MustFail(
                () =>
                    target.Apply(
                        before,
                        () => actual,
                        (x, y) => rejectedWrites++,
                        hz => rejectedWrites++,
                        idle => rejectedWrites++
                    ),
                "Externally changed settings must be rejected"
            );
            Check(rejectedWrites == 0, "Concurrent external edits must not be overwritten");
            target.X = 99;
            MustFail(
                () =>
                    target.Apply(
                        before,
                        () => before,
                        (x, y) => rejectedWrites++,
                        hz => rejectedWrites++,
                        idle => rejectedWrites++
                    ),
                "Invalid queued settings must be rejected"
            );
            Check(rejectedWrites == 0, "Invalid edits must not reach hardware");
            target = MouseSettingsTarget.From(before);
            target.Polling = 2000;
            int once = 0;
            MustFail(
                () => target.Apply(before, () => before, (x, y) => once++, hz => once++, idle => once++),
                "Failed final readback must be reported"
            );
            Check(once == 1, "Unconfirmed mouse changes must not be blindly retried");
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.VerifyLiveMouseUi();
            application.Shutdown();
            Console.WriteLine(
                "PASS: automatic polling, field commits, invalid/partial edit isolation, merged final targets, draft preservation, disconnect cancellation, changed-only writes and external/readback conflict handling; no hardware accessed."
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
