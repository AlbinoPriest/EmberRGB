using System;
using System.Diagnostics;
using System.IO;

namespace EmberRGB {
 internal static class LightingOwnership {
  internal static int ProcessCount(string name) {
   var processes = Process.GetProcessesByName(name);
   try { return processes.Length; }
   finally { foreach (var process in processes) process.Dispose(); }
  }
  internal static bool MayStartService(bool serviceStopped, int processes) {
   return serviceStopped && processes == 0;
  }
  internal static string Conflict(int signalRgb, int openRgb) {
   if (signalRgb > 0) return "Close SignalRGB before controlling lighting, then refresh devices.";
   if (openRgb > 1) return "Multiple OpenRGB processes are running. Keep one SDK server for your controllers, then refresh devices.";
   return null;
  }
  internal static void CheckOpenRgb() {
   var conflict = Conflict(ProcessCount("SignalRgb"), ProcessCount("OpenRGB"));
   if (conflict != null) throw new IOException(conflict);
  }
 }
}
