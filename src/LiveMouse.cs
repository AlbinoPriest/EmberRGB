using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed class MouseSettingsTarget
    {
        public int X,
            Y,
            Polling,
            Idle;

        public static MouseSettingsTarget From(MouseState state)
        {
            return new MouseSettingsTarget
            {
                X = state.DpiX,
                Y = state.DpiY,
                Polling = state.Polling,
                Idle = state.IdleSeconds,
            };
        }

        public MouseSettingsTarget Copy()
        {
            return new MouseSettingsTarget
            {
                X = X,
                Y = Y,
                Polling = Polling,
                Idle = Idle,
            };
        }

        public bool Matches(MouseState state)
        {
            return state != null
                && X == state.DpiX
                && Y == state.DpiY
                && Polling == state.Polling
                && Idle == state.IdleSeconds;
        }

        public MouseState Apply(
            MouseState before,
            Func<MouseState> read,
            Action<int, int> dpi,
            Action<int> polling,
            Action<int> idle
        )
        {
            if (
                X < 100
                || X > 35000
                || Y < 100
                || Y > 35000
                || Idle < 60
                || Idle > 900
                || Array.IndexOf(RazerProtocol.PollingRates, Polling) < 0
            )
                throw new ArgumentException("Invalid mouse settings.");
            if (!From(before).Matches(read()))
                throw new IOException("Your settings changed elsewhere. Refresh before changing them.");
            if (X != before.DpiX || Y != before.DpiY)
                dpi(X, Y);
            if (Polling != before.Polling)
                polling(Polling);
            if (Idle != before.IdleSeconds)
                idle(Idle);
            var result = read();
            if (!Matches(result))
                throw new IOException("Final mouse settings did not match the requested values.");
            return result;
        }
    }

    public sealed partial class App
    {
        readonly DispatcherTimer mouseLiveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(140),
        };
        MouseSettingsTarget mousePending,
            mouseInFlight;
        bool mouseWriteActive;
        long mouseDraftRevision;

        void ConfigureLiveMouse()
        {
            Find<Button>("MouseApply").Visibility = Visibility.Collapsed;
            mouseLiveTimer.Tick += async (s, e) =>
            {
                mouseLiveTimer.Stop();
                await FlushMouseChange();
            };
            foreach (string id in new[] { "MouseDpiX", "MouseDpiY", "MouseIdle" })
            {
                string field = id;
                var input = Find<TextBox>(id);
                input.LostKeyboardFocus += (s, e) =>
                    CommitMouseFields(field != "MouseIdle", false, field == "MouseIdle");
                input.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        CommitMouseFields(field != "MouseIdle", false, field == "MouseIdle");
                    }
                };
            }
            window.Closed += (s, e) => CancelPendingMouseChange();
        }

        void MouseEdited()
        {
            if (mouseSync)
                return;
            mouseDraftRevision++;
            MouseDraft();
        }

        void CommitMouseFields(bool dpi, bool polling, bool sleep)
        {
            if (mouseSync || mouseState == null || quitting)
                return;
            var target = (mousePending ?? mouseInFlight ?? MouseSettingsTarget.From(mouseState)).Copy();
            int x,
                y;
            int hz = mouseRates.Where(p => p.Value.IsChecked == true).Select(p => p.Key).FirstOrDefault();
            // A polling click must not commit a half-edited DPI or sleep field.
            if (dpi)
            {
                if (
                    !Int32.TryParse(Find<TextBox>("MouseDpiX").Text, out x)
                    || x < 100
                    || x > 35000
                    || !Int32.TryParse(Find<TextBox>("MouseDpiY").Text, out y)
                    || y < 100
                    || y > 35000
                )
                {
                    MouseDraft();
                    return;
                }
                target.X = x;
                target.Y = y;
            }
            if (polling)
            {
                if (hz == 0)
                    return;
                target.Polling = hz;
            }
            if (sleep)
            {
                decimal minutes;
                if (
                    !Decimal.TryParse(
                        Find<TextBox>("MouseIdle").Text,
                        System.Globalization.NumberStyles.AllowDecimalPoint,
                        System.Globalization.CultureInfo.CurrentCulture,
                        out minutes
                    )
                    || minutes < 1
                    || minutes > 15
                )
                {
                    MouseDraft();
                    return;
                }
                target.Idle = (int)Math.Round(minutes * 60, MidpointRounding.AwayFromZero);
            }
            if (!mouseWriteActive && target.Matches(mouseState))
            {
                mousePending = null;
                mouseLiveTimer.Stop();
                MouseDraft();
                return;
            }
            mousePending = target;
            mouseLiveTimer.Stop();
            mouseLiveTimer.Start();
            MouseDraft();
        }

        void CancelPendingMouseChange()
        {
            mouseLiveTimer.Stop();
            mousePending = null;
        }

        async Task FlushMouseChange()
        {
            if (mousePending == null || mouseWriteActive || mouseState == null || quitting)
                return;
            if (!await operation.WaitAsync(0))
            {
                mouseLiveTimer.Start();
                return;
            }
            var target = mousePending;
            mousePending = null;
            mouseInFlight = target;
            var before = mouseState;
            int generation = mouseGeneration;
            long revision = mouseDraftRevision;
            try
            {
                mouseWriteActive = true;
                busy = true;
                SelectionChanged();
                MouseDraft();
                Find<TextBlock>("MouseStatus").Text = "Saving and checking your settings…";
                var state = await Task.Run(() =>
                {
                    using (var mouse = new RazerMouse())
                        return target.Apply(
                            before,
                            mouse.ReadState,
                            mouse.SetDpi,
                            mouse.SetPolling,
                            mouse.SetIdle
                        );
                });
                if (generation != mouseGeneration)
                    throw new IOException(
                        "Devices changed during the update. Refresh to check the current settings."
                    );
                RenderMouse(state, mouseDraftRevision != revision);
                Find<TextBlock>("MouseStatus").Text =
                    "Settings saved and confirmed by the mouse. You can close EmberRGB.";
            }
            catch (Exception e)
            {
                CancelPendingMouseChange();
                mouseState = null;
                quickMouse = null;
                quickMouseError = "Refresh to check the current settings.";
                MarkHeaderBatteryUnavailable();
                Find<TextBlock>("MouseBattery").Text = "—";
                Find<TextBlock>("MouseStatus").Text =
                    e.GetBaseException().Message
                    + " Some settings may already have changed; refresh to check.";
            }
            finally
            {
                mouseInFlight = null;
                mouseWriteActive = false;
                busy = false;
                SelectionChanged();
                MouseDraft();
                operation.Release();
                if (mousePending != null)
                    mouseLiveTimer.Start();
            }
        }
    }
}
