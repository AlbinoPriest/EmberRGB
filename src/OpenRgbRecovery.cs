using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly DispatcherTimer openRgbRecoveryTimer = new DispatcherTimer(DispatcherPriority.Background);
        ICollection<string> lightingSelection;
        bool lightingSuspended;
        bool restoringLighting;
        int unavailableChecks;

        // Ignore device queries and unrelated notifications. Windows can send removal
        // notifications during suspend, before it is safe to open any handles again.
        static bool RelevantDeviceBroadcast(int message, int change, bool suspended)
        {
            if (message == 0x218) // WM_POWERBROADCAST
                return change == 4 || change == 7 || change == 18;
            return !suspended
                && message == 0x219 // WM_DEVICECHANGE
                && (change == 7 || change == 0x8000 || change == 0x8004);
        }

        void HandleDeviceBroadcast(int message, int change)
        {
            if (quitting || exitDraining || !RelevantDeviceBroadcast(message, change, lightingSuspended))
                return;
            lightingSuspended = message == 0x218 && change == 4;
            InvalidateMouse(!lightingSuspended);
            AmbientRecoveryEvent(lightingSuspended);
            QueueLightingRecovery();
        }

        void QueueLightingRecovery()
        {
            reconnect.Stop();
            openRgbRecoveryTimer.Stop();
            CancelRestore();
            if (lightingSuspended)
            {
                Disconnect();
                return;
            }
            if (!sessionConnected || quitting || exitDraining)
                return;
            unavailableChecks = 0;
            reconnect.Start();
        }

        async Task RecoverLightingSession()
        {
            reconnect.Stop();
            if (!sessionConnected || lightingSuspended || quitting || exitDraining)
                return;
            // Do not tear down the hub while an edit or a cancelled restore is draining.
            if (busy || restoringLighting || liveLightingEdits.HasChanges || operation.CurrentCount == 0)
            {
                reconnect.Start();
                return;
            }
            if (settings.Restore && settings.Last != null)
                await RestoreSavedLighting();
            else
                await Connect(false, true);
        }

        void ConfigureOpenRgbRecovery()
        {
            reconnect.Tick += async (sender, args) => await RecoverLightingSession();
            openRgbRecoveryTimer.Tick += async (sender, args) =>
            {
                openRgbRecoveryTimer.Stop();
                await CheckOpenRgb();
            };
        }

        void ScheduleOpenRgbCheck(int seconds)
        {
            if (!sessionConnected || lightingSuspended || quitting || exitDraining || reconnect.IsEnabled)
                return;
            openRgbRecoveryTimer.Stop();
            openRgbRecoveryTimer.Interval = TimeSpan.FromSeconds(seconds);
            openRgbRecoveryTimer.Start();
        }

        void CaptureLightingSelection()
        {
            if (zones.Count == 0)
                return;
            var selected = new HashSet<string>(lightingSelection ?? new string[0]);
            foreach (var pair in zones)
            {
                if (pair.Value.IsChecked == true)
                    selected.Add(pair.Key.Key);
                else
                    selected.Remove(pair.Key.Key);
            }
            lightingSelection = selected;
        }

        void HandleLightingWriteFailure()
        {
            var hub = aura as LightingHub;
            if (hub == null || !hub.OpenRgbConnectionLost)
                Disconnect();
            ScheduleOpenRgbCheck(1);
        }

        void UpdateOpenRgbStatus(LightingHub hub)
        {
            if (window == null)
                return;
            var note = Find<TextBlock>("OpenRgbStatus");
            note.Text = hub == null ? "" : (hub.OpenRgbStatus ?? hub.HeaderNote ?? "");
            note.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task CheckOpenRgb()
        {
            if (!sessionConnected || lightingSuspended || quitting || exitDraining || reconnect.IsEnabled)
                return;

            int nextCheck = 15;
            bool acquired = false;
            try
            {
                if (restoringLighting || busy || liveLightingEdits.HasChanges)
                {
                    nextCheck = 3;
                    return;
                }

                var hub = aura as LightingHub;
                if (hub == null)
                {
                    await Connect(false, true);
                    hub = aura as LightingHub;
                    if (hub != null && hub.OpenRgbStatus == null && !hub.NeedsOpenRgbRefresh)
                        await RestoreOpenRgbAfterConnect(hub);
                    return;
                }
                if (!hub.NeedsOpenRgbRefresh)
                    return;
                if (!await operation.WaitAsync(0))
                {
                    nextCheck = 3;
                    return;
                }
                acquired = true;
                busy = true;
                SelectionChanged();
                CaptureLightingSelection();
                bool couldStart = hub.CanStartService;
                string oldStatus = hub.OpenRgbStatus;
                // Retry a managed backend once per outage, under the same saved-colour
                // opt-in and verified service checks used at startup. Never elevate.
                if (hub.OpenRgbConnectionLost && settings.Restore && settings.Last != null)
                {
                    await Task.Run((Action)OpenRgbService.TryStartManaged);
                    if (lightingSuspended || quitting || exitDraining || !sessionConnected || aura != hub)
                        return;
                }
                bool changed = await hub.RefreshOpenRgbAsync();
                if (lightingSuspended || quitting || exitDraining || !sessionConnected || aura != hub)
                    return;

                if (changed || couldStart != hub.CanStartService || oldStatus != hub.OpenRgbStatus)
                    RenderDevices(lightingSelection);
                UpdateOpenRgbStatus(hub);
                if (hub.OpenRgbStatus != null)
                {
                    nextCheck = 10;
                    State(
                        hub.DeviceSummary,
                        hub.Zones.Count > 0
                            ? "Connected devices can still be controlled."
                            : "Waiting for the lighting backend."
                    );
                    return;
                }
                await RestoreOpenRgbColours(hub);
            }
            catch (Exception error)
            {
                StartupLog.Write("OpenRGB recovery failed: " + error.GetBaseException().Message);
                nextCheck = 10;
            }
            finally
            {
                if (acquired)
                {
                    busy = false;
                    operation.Release();
                    SelectionChanged();
                }
                ScheduleNextLightingCheck(nextCheck);
            }
        }

        void ScheduleNextLightingCheck(int nextCheck)
        {
            if (reconnect.IsEnabled || !sessionConnected || lightingSuspended || quitting || exitDraining)
                return;
            if (nextCheck == 3)
            {
                ScheduleOpenRgbCheck(nextCheck);
                return;
            }
            var backend = aura as LightingHub;
            if (backend != null && !backend.NeedsOpenRgbRefresh)
                unavailableChecks = 0;
            else
                unavailableChecks = Math.Min(4, unavailableChecks + 1);

            // Service restarts need not generate a USB broadcast. Keep one slow retry
            // after the initial burst, without installing a watcher or a helper.
            ScheduleOpenRgbCheck(unavailableChecks == 4 ? 120 : Math.Max(nextCheck, 10 * unavailableChecks));
        }

        async Task RestoreOpenRgbAfterConnect(LightingHub hub)
        {
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                if (aura != hub || !sessionConnected || lightingSuspended || quitting || exitDraining)
                    return;
                busy = true;
                SelectionChanged();
                await RestoreOpenRgbColours(hub);
            }
            finally
            {
                busy = false;
                operation.Release();
                SelectionChanged();
            }
        }

        async Task RestoreOpenRgbColours(LightingHub hub)
        {
            var saved = LightingStateMemory
                .Saved(settings)
                .Select(preset =>
                    LightingStateMemory.Copy(
                        preset,
                        preset.Zones.Where(key => key.StartsWith("openrgb:", StringComparison.Ordinal))
                    )
                )
                .Where(preset => preset.Zones.Count > 0)
                .ToArray();
            if (!settings.Restore || saved.Length == 0)
            {
                State(
                    hub.DeviceSummary,
                    hub.Zones.Count == 0
                        ? "See Device lighting for discovery details."
                        : "Your lighting devices are ready."
                );
                return;
            }

            int generation = restoreGeneration;
            var restore = new LightingRestore(saved);
            Func<bool> cancelled = () =>
                generation != restoreGeneration
                || lightingSuspended
                || quitting
                || exitDraining
                || !settings.Restore
                || aura != hub;
            await restore.ApplyAvailable(hub, cancelled);
            if (cancelled())
                return;
            StartupLog.Write(
                "OpenRGB recovery; applied="
                    + restore.Applied
                    + "; remaining="
                    + restore.Remaining
                    + "; error="
                    + (restore.Error ?? "none")
            );
            State(
                "OpenRGB reconnected",
                restore.Remaining == 0
                    ? "Your saved colours are restored."
                    : restore.Applied + " saved zones restored. " + restore.Remaining + " still unavailable."
            );
        }
    }
}
