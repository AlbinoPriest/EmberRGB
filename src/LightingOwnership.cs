using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace EmberRGB
{
    internal static class LightingOwnership
    {
        internal static bool ViaAvailable(IEnumerable<RgbDevice> devices, bool completeSdk, int openRgbs)
        {
            if (HasBackendKeyboard(devices))
                return false;
            return openRgbs == 0 || (completeSdk && !devices.Any(device => device.Incomplete));
        }

        internal static bool HasBackendKeyboard(IEnumerable<RgbDevice> devices)
        {
            return devices.Any(device =>
                (device.Location ?? "").IndexOf("vid_320f&pid_5044", StringComparison.OrdinalIgnoreCase) >= 0
                || (device.Name ?? "").IndexOf("GMMK Pro", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        internal static string VendorConflict(RgbDevice device, Func<string, bool> running)
        {
            string identity = (device.Vendor + " " + device.Name).ToUpperInvariant();
            if (identity.Contains("LOGITECH") && (running("lghub_agent") || running("LCore")))
                return "Logitech G HUB or Gaming Software";
            if (identity.Contains("RAZER") && (running("RazerSynapse") || running("RazerAppEngine")))
                return "Razer Synapse";
            if (identity.Contains("CORSAIR") && running("iCUE"))
                return "Corsair iCUE";
            if (identity.Contains("ASUS") && running("LightingService"))
                return "ASUS Aura LightingService";
            return null;
        }

        internal static int ProcessCount(string name)
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                return processes.Length;
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        internal static bool MayStartService(bool serviceStopped, int processes)
        {
            return serviceStopped && processes == 0;
        }

        internal static string Conflict(int signalRgb, int openRgb)
        {
            if (signalRgb > 0)
                return "Close SignalRGB before controlling lighting, then refresh devices.";
            if (openRgb > 1)
                return "Multiple OpenRGB processes are running. Keep one SDK server for your controllers, then refresh devices.";
            return null;
        }

        internal static void CheckOpenRgb()
        {
            var conflict = Conflict(ProcessCount("SignalRgb"), ProcessCount("OpenRGB"));
            if (conflict != null)
                throw new IOException(conflict);
        }
    }
}
