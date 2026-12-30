using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        DispatcherTimer ambientDisplayRecoveryTimer;
        bool ambientDisplayRecovering,
            ambientResumeAfterMonitor,
            ambientNeedsStaticMonitorChoice;
        AmbientMonitorUnavailableException ambientMissingMonitor;
        Button ambientChooseMonitor;

        void QueueAmbientDisplayRecovery()
        {
            if (
                quitting
                || exitDraining
                || ambientSuspended
                || (
                    ambientMissingMonitor == null
                    && (
                        !CanControlAmbient(ambient) || !ambient.Companion || ambient.Settings.Mode == "static"
                    )
                )
            )
                return;
            if (ambientDisplayRecoveryTimer == null)
            {
                ambientDisplayRecoveryTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(900),
                };
                ambientDisplayRecoveryTimer.Tick += async (s, e) =>
                {
                    if (
                        displayBusy
                        || displayReading
                        || displayTransaction != null && displayTransaction.Pending
                    )
                        return;
                    ambientDisplayRecoveryTimer.Stop();
                    await RecoverAmbientDisplay();
                };
            }
            ambientDisplayRecoveryTimer.Stop();
            ambientDisplayRecoveryTimer.Start();
        }

        async Task RecoverAmbientDisplay()
        {
            if (
                quitting
                || exitDraining
                || ambientSuspended
                || ambientDisplayRecovering
                || (ambient == null && ambientMissingMonitor == null)
            )
                return;
            if (!await operation.WaitAsync(0))
            {
                QueueAmbientDisplayRecovery();
                return;
            }
            ambientDisplayRecovering = true;
            busy = true;
            CancelAmbientLive();
            try
            {
                var known = ambient ?? ambientMissingMonitor.Current;
                var current = await AmbientCall("status");
                if (!current.Companion || current.ProcessId != known.ProcessId)
                {
                    ambientMissingMonitor = null;
                    ambientResumeAfterMonitor = false;
                    ambient = null;
                    throw new IOException(
                        "The ambient engine changed. Reconnect it to read its current settings."
                    );
                }
                current = await RefreshAmbientDisplays(current);
                ambientMissingMonitor = null;
                RenderAmbient(current);
            }
            catch (AmbientMonitorUnavailableException error)
            {
                ShowMissingAmbientMonitor(error);
            }
            catch (Exception error)
            {
                ambient = null;
                if (window != null)
                    Find<TextBlock>("AmbientTitle").Text = "Ambient lighting needs attention";
                if (window != null)
                    Find<Button>("AmbientConnect").Content = "Reconnect AmbientLite";
                SetAmbientDetail(error.GetBaseException().Message);
                ambientRecoveryLog("Ambient display recovery: " + error.GetBaseException().Message);
            }
            finally
            {
                ambientDisplayRecovering = false;
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
            }
        }

        void ShowMissingAmbientMonitor(AmbientMonitorUnavailableException error)
        {
            if (error.Current.Settings.Mode == "static")
            {
                ambientNeedsStaticMonitorChoice = true;
                RenderAmbient(error.Current);
                SetAmbientDetail(error.Message);
                return;
            }
            ambientMissingMonitor = error;
            ambient = null;
            if (window != null)
                Find<TextBlock>("AmbientTitle").Text = "Your capture monitor is unavailable";
            SetAmbientDetail(error.Message);
            if (window != null)
                Find<Button>("AmbientConnect").Content = "Refresh";
            UpdateCapturePreview();
        }

        async Task ChooseReplacementMonitor()
        {
            if (
                (ambientMissingMonitor == null && !ambientNeedsStaticMonitorChoice)
                || !await operation.WaitAsync(0)
            )
                return;
            try
            {
                var reply = await AmbientCall("status");
                if (!reply.Companion || (reply.Running && reply.Settings.Mode != "static"))
                    throw new IOException("Reconnect the paused companion before choosing a screen.");
                reply = await AmbientMonitorCall("refresh-displays", reply);
                var screens = await ambientMonitorRead();
                var menu = new ContextMenu { PlacementTarget = ambientChooseMonitor };
                foreach (var screen in screens)
                {
                    var choice = new AmbientMonitorPreference { Identity = screen.Id, Name = screen.Name };
                    if (
                        String.IsNullOrWhiteSpace(choice.Identity)
                        || choice.Resolve(screens) == null
                        || !reply.Displays.Any(d =>
                            String.Equals(d.Id, screen.DeviceName, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        continue;
                    var item = new MenuItem { Header = screen.ToString() };
                    item.Click += async (s, e) => await SelectReplacementMonitor(choice, reply.ProcessId);
                    menu.Items.Add(item);
                }
                if (menu.Items.Count == 0)
                    throw new IOException(
                        "Windows and AmbientLite have no matching active screens. Reconnect the monitor and refresh."
                    );
                menu.IsOpen = true;
            }
            catch (Exception error)
            {
                SetAmbientDetail(error.GetBaseException().Message);
            }
            finally
            {
                operation.Release();
            }
        }

        async Task SelectReplacementMonitor(AmbientMonitorPreference choice, int processId)
        {
            if (!await operation.WaitAsync(0))
                return;
            try
            {
                if (
                    quitting
                    || exitDraining
                    || ambientSuspended
                    || (ambientMissingMonitor == null && !ambientNeedsStaticMonitorChoice)
                )
                    return;
                var current = await AmbientCall("status");
                var target = choice.Resolve(await ambientMonitorRead());
                if (
                    !current.Companion
                    || current.ProcessId != processId
                    || (current.Running && current.Settings.Mode != "static")
                    || target == null
                    || !current.Displays.Any(d =>
                        String.Equals(d.Id, target.DeviceName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                    throw new IOException("The available screens changed. Choose the capture monitor again.");
                var options = Wire.Decode<Options>(Wire.Encode(current.Settings));
                options.Monitor = target.DeviceName;
                current = await AmbientMonitorCall("apply", current, options);
                var confirmed = choice.Resolve(await ambientMonitorRead());
                if (
                    confirmed == null
                    || !String.Equals(
                        confirmed.DeviceName,
                        current.Settings.Monitor,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    throw new IOException(
                        "Windows could not confirm the selected capture monitor. Choose it again."
                    );
                ambientMonitorSave(choice);
                ambientMissingMonitor = null;
                ambientResumeAfterMonitor = false;
                ambientNeedsStaticMonitorChoice = false;
                if (!current.Running)
                    AmbientUserIntent("pause");
                RenderAmbient(current);
            }
            catch (Exception error)
            {
                SetAmbientDetail(error.GetBaseException().Message);
            }
            finally
            {
                operation.Release();
                AmbientDraft();
            }
        }

        void StopAmbientDisplayRecovery()
        {
            if (ambientDisplayRecoveryTimer != null)
                ambientDisplayRecoveryTimer.Stop();
        }
    }
}
