using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    // One inexpensive status request every 30 seconds while lighting is wanted.
    // Failed starts back off, then stop until a reconnect/resume or explicit Start.
    internal sealed class AmbientRecoveryPlan
    {
        static readonly int[] Delays = { 2, 5, 10, 20, 40, 60 };
        internal bool Wanted;
        internal int Failures;

        internal void SetWanted(bool wanted)
        {
            Wanted = wanted;
            Failures = 0;
        }

        internal int Failed()
        {
            return Wanted && Failures < Delays.Length ? Delays[Failures++] : 0;
        }

        internal void Healthy()
        {
            Failures = 0;
        }

        internal static bool ExplicitlyPaused(Reply reply)
        {
            return reply != null
                && !reply.Running
                && (reply.Title == "Taking a little pause." || reply.Title == "Ambient lighting is off");
        }
    }

    public sealed partial class App
    {
        readonly AmbientRecoveryPlan ambientRecovery = new AmbientRecoveryPlan();
        internal Action<string> ambientRecoveryLog = StartupLog.Write;
        DispatcherTimer ambientRecoveryTimer;
        bool ambientStartupAttempted,
            ambientRecoveryBusy,
            ambientSuspended,
            ambientAllowPausedStart,
            ambientNeedsStartupChoice;

        async Task StartAmbientAtLaunch()
        {
            if (ambientStartupAttempted)
                return;
            ambientStartupAttempted = true;
            ambientNeedsStartupChoice = true;
            ambientAllowPausedStart = true;
            ambientRecovery.SetWanted(true);
            await RefreshAmbient(true, true);
            // StartLighting is the companion's saved user choice, including when an
            // existing engine is already listening but its first USB/capture start failed.
            if (ambient != null && ambient.Settings != null)
            {
                ambientRecovery.SetWanted(ambient.Settings.StartLighting);
                ambientNeedsStartupChoice = false;
            }
            await CheckAmbientRecovery();
        }

        void ScheduleAmbientRecovery(int seconds)
        {
            if (quitting || exitDraining || ambientSuspended || !ambientRecovery.Wanted || seconds <= 0)
                return;
            if (ambientRecoveryTimer == null)
            {
                ambientRecoveryTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromSeconds(seconds),
                };
                ambientRecoveryTimer.Tick += async (s, e) =>
                {
                    ambientRecoveryTimer.Stop();
                    await CheckAmbientRecovery();
                };
            }
            ambientRecoveryTimer.Stop();
            ambientRecoveryTimer.Interval = TimeSpan.FromSeconds(seconds);
            ambientRecoveryTimer.Start();
        }

        void AmbientUserIntent(string command)
        {
            if (command != "start" && command != "pause" && command != "off")
                return;
            if (command != "start")
                ambientResumeAfterMonitor = false;
            ambientMonitorIntentVersion++;
            ambientNeedsStartupChoice = false;
            ambientAllowPausedStart = command == "start";
            ambientRecovery.SetWanted(command == "start");
            if (ambientRecoveryTimer != null)
                ambientRecoveryTimer.Stop();
            if (ambientRecovery.Wanted)
                ScheduleAmbientRecovery(2);
        }

        void AmbientRecoveryEvent(bool suspended = false)
        {
            bool resuming = ambientSuspended && !suspended;
            ambientSuspended = suspended;
            if (suspended)
                StopAmbientDisplayRecovery();
            else if (resuming || ambientMissingMonitor != null)
                QueueAmbientDisplayRecovery();
            if (ambientRecoveryTimer != null)
                ambientRecoveryTimer.Stop();
            if (!suspended && ambientRecovery.Wanted)
            {
                ambientRecovery.Healthy();
                ScheduleAmbientRecovery(2);
            }
        }

        async Task CheckAmbientRecovery()
        {
            if (
                quitting
                || exitDraining
                || ambientSuspended
                || ambientMissingMonitor != null
                || !ambientRecovery.Wanted
                || ambientRecoveryBusy
            )
                return;
            if (ambientRecoveryTimer != null)
                ambientRecoveryTimer.Stop();
            if (
                busy
                || ambientLiveSending
                || ambientPending != null
                || ambientDisplayRecovering
                || displayBusy
                || displayReading
                || displayTransaction != null && displayTransaction.Pending
            )
            {
                ScheduleAmbientRecovery(2);
                return;
            }
            ambientRecoveryBusy = true;
            int attemptedDelay = -1;
            try
            {
                if (ambient == null)
                    await RefreshAmbient(true);
                if (ambientMissingMonitor != null)
                    return;
                if (!await operation.WaitAsync(0))
                {
                    ScheduleAmbientRecovery(2);
                    return;
                }
                try
                {
                    if (quitting || exitDraining || !ambientRecovery.Wanted)
                        return;
                    var current = await AmbientCall("status");
                    if (!current.Companion || !CanControlAmbient(current))
                    {
                        ambientRecovery.SetWanted(false);
                        return;
                    }
                    if (ambientNeedsStartupChoice && current.Settings != null)
                    {
                        ambientNeedsStartupChoice = false;
                        if (!current.Settings.StartLighting)
                        {
                            ambientRecovery.SetWanted(false);
                            RenderAmbient(current);
                            return;
                        }
                    }
                    // Never undo a pause made through the standalone controls.
                    if (!ambientAllowPausedStart && AmbientRecoveryPlan.ExplicitlyPaused(current))
                    {
                        ambientRecovery.SetWanted(false);
                        return;
                    }
                    if (quitting || exitDraining || !ambientRecovery.Wanted || ambientSuspended)
                        return;
                    if (!current.Running && !current.Transitioning)
                    {
                        attemptedDelay = ambientRecovery.Failed();
                        if (attemptedDelay == 0)
                            throw new InvalidOperationException(
                                "Lighting did not stay running after repeated starts."
                            );
                        ambientRecoveryLog("Ambient recovery: retrying saved lighting; " + current.Detail);
                        current = await RestoreAmbientMonitor(current);
                        if (!ambientRecovery.Wanted || ambientSuspended || quitting || exitDraining)
                            return;
                        current = await AmbientReady(await AmbientMonitorCall("start", current));
                        if (!current.Running)
                            throw new InvalidOperationException(
                                current.Detail ?? "AmbientLite could not start lighting."
                            );
                        // Verify that the worker stays alive before clearing the retry budget.
                        ambientAllowPausedStart = false;
                        RenderAmbient(current, false);
                        ScheduleAmbientRecovery(attemptedDelay);
                        return;
                    }
                    ambientAllowPausedStart = false;
                    RenderAmbient(current, false);
                    ambientRecovery.Healthy();
                    if (
                        current.Transitioning
                        || current.Settings == null
                        || current.Settings.Mode != "static"
                    )
                        ScheduleAmbientRecovery(30);
                }
                finally
                {
                    operation.Release();
                }
            }
            catch (Exception error)
            {
                int delay = attemptedDelay >= 0 ? attemptedDelay : ambientRecovery.Failed();
                ambientRecoveryLog(
                    "Ambient recovery attempt="
                        + ambientRecovery.Failures
                        + "; retry="
                        + delay
                        + "s; "
                        + error.GetBaseException().Message
                );
                if (delay > 0)
                    ScheduleAmbientRecovery(delay);
                else
                {
                    Find<System.Windows.Controls.TextBlock>("AmbientDetail").Text =
                        "Automatic recovery paused after repeated failures. Reconnect AmbientLite to retry. "
                        + error.GetBaseException().Message;
                }
            }
            finally
            {
                ambientRecoveryBusy = false;
            }
        }

        async Task ReconnectAmbient()
        {
            if (ambientMissingMonitor != null)
            {
                await RecoverAmbientDisplay();
                return;
            }
            await RefreshAmbient(true);
            if (ambientRecovery.Wanted)
            {
                ambientRecovery.Healthy();
                ScheduleAmbientRecovery(2);
            }
        }

        void StopAmbientRecovery()
        {
            ambientRecovery.SetWanted(false);
            if (ambientRecoveryTimer != null)
                ambientRecoveryTimer.Stop();
        }
    }
}
