using System.Threading.Tasks;

namespace EmberRGB
{
    public sealed partial class App
    {
        bool exitDraining;

        async Task FinishLiveControls()
        {
            // Stop new edits while the final captured values drain. The device APIs retain
            // their normal timeout/readback behavior; shutdown does not issue blind retries.
            HideTrayQuick();
            if (window != null)
                window.IsEnabled = false;
            CancelRestore();
            reconnect.Stop();
            await FinishLiveLighting();
            ambientLiveTimer.Stop();
            while (ambientPending != null && ambient != null)
            {
                await FlushAmbientLive();
                if (ambientPending != null)
                    await Task.Delay(80);
            }
            CancelAmbientLive();
            mouseLiveTimer.Stop();
            while (mousePending != null && mouseState != null)
            {
                await FlushMouseChange();
                if (mousePending != null)
                    await Task.Delay(80);
            }
            CancelPendingMouseChange();
            SaveLiveLighting();
        }
    }
}
