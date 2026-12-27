using System;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly DispatcherTimer ambientLiveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120),
        };
        Options ambientPending;
        bool ambientLiveSending,
            ambientLiveConfigured;

        // Injectable only for the isolated transport fixture; production uses the existing local pipe.
        internal Func<Request, Task<Reply>> ambientTransport = null;

        void AmbientEdited()
        {
            if (ambientSync)
                return;
            AmbientDraft();
            QueueAmbientLive();
        }

        void QueueAmbientLive()
        {
            if (quitting || ambient == null || ambientSync)
                return;
            try
            {
                var latest = AmbientOptions();
                if (latest.Monitor == null)
                {
                    CancelAmbientLive();
                    return;
                }
                ambientPending = AmbientChanged(latest) || ambientLiveSending ? latest : null;
            }
            catch
            {
                CancelAmbientLive();
                return;
            }
            if (ambientPending == null)
            {
                ambientLiveTimer.Stop();
                return;
            }
            if (!ambientLiveConfigured)
            {
                ambientLiveConfigured = true;
                ambientLiveTimer.Tick += async (s, e) => await FlushAmbientLive();
            }
            // Starting once per burst gives live updates while dragging, rather than waiting until dragging ends.
            if (!ambientLiveSending && !ambientLiveTimer.IsEnabled)
                ambientLiveTimer.Start();
        }

        void CancelAmbientLive()
        {
            ambientPending = null;
            ambientLiveTimer.Stop();
        }

        async Task FlushAmbientLive()
        {
            ambientLiveTimer.Stop();
            if (quitting || ambient == null)
            {
                CancelAmbientLive();
                return;
            }
            if (ambientLiveSending || ambientPending == null)
                return;
            if (!await operation.WaitAsync(0))
            {
                ambientLiveTimer.Start();
                return;
            }
            var requested = ambientPending;
            ambientPending = null;
            ambientLiveSending = true;
            busy = true;
            try
            {
                AmbientDraft();
                if (AmbientChanged(requested))
                {
                    var reply = await ApplyAmbientDraft(requested);
                    // A reply acknowledges the sent snapshot, not edits the user made while it was in flight.
                    ambientBaseline = reply.Settings;
                    ambientKey = reply.SettingsKey;
                    RenderAmbient(reply, false);
                }
            }
            catch (AmbientMonitorUnavailableException error)
            {
                CancelAmbientLive();
                ShowMissingAmbientMonitor(error);
            }
            catch (Exception e)
            {
                CancelAmbientLive();
                ambient = null;
                Find<TextBlock>("AmbientDetail").Text =
                    e.GetBaseException().Message
                    + " Refresh to reconnect; no changes will be sent until then.";
            }
            finally
            {
                ambientLiveSending = false;
                busy = false;
                operation.Release();
                SelectionChanged();
                AmbientDraft();
                if (!quitting && ambient != null && ambientPending != null)
                {
                    if (!AmbientChanged(ambientPending))
                        CancelAmbientLive();
                    else
                        ambientLiveTimer.Start();
                }
            }
        }
    }
}
