using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace EmberRGB
{
    // A restore owns an immutable snapshot; discovery must never shrink Last.Zones.
    public sealed class LightingRestore
    {
        sealed class SavedValue
        {
            public byte Red,
                Green,
                Blue;
            public int Mode;
            public string Key
            {
                get { return Red + ":" + Green + ":" + Blue + ":" + Mode; }
            }
        }

        readonly Dictionary<string, SavedValue> requested = new Dictionary<string, SavedValue>();
        readonly HashSet<string> applied = new HashSet<string>();
        readonly Dictionary<string, string> failures = new Dictionary<string, string>();
        internal bool AppliedTo(string key) { return applied.Contains(key); }
        internal string FailureFor(string key)
        {
            string message;
            return failures.TryGetValue(key, out message) ? message : null;
        }

        void RecordFailure(IEnumerable<AuraZone> zones, Exception error)
        {
            Error = error.GetBaseException().Message;
            foreach (var zone in zones)
                failures[zone.Key] = Error;
        }
        public string Error { get; private set; }
        public int Remaining
        {
            get { return requested.Keys.Except(applied).Count(); }
        }
        public int Applied
        {
            get { return applied.Count; }
        }

        public LightingRestore(LightingPreset preset)
            : this(new[] { preset }) { }

        public LightingRestore(IEnumerable<LightingPreset> presets)
        {
            foreach (var preset in presets)
            {
                if (preset == null || preset.Zones == null || preset.Zones.Count == 0)
                    throw new ArgumentException("No saved lighting targets.");
                string hex = preset.Colour;
                if (
                    hex == null
                    || !System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")
                    || preset.Brightness < 0
                    || preset.Brightness > 100
                )
                    throw new ArgumentException("Invalid saved lighting colour.");
                double scale = preset.Brightness / 100.0;
                var value = new SavedValue
                {
                    Red = (byte)Math.Round(Byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber) * scale),
                    Green = (byte)Math.Round(Byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber) * scale),
                    Blue = (byte)Math.Round(Byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber) * scale),
                    Mode = preset.Mode,
                };
                foreach (string zone in preset.Zones)
                    requested[zone] = value;
            }
            if (requested.Count == 0)
                throw new ArgumentException("No saved lighting targets.");
        }

        public async Task ApplyAvailable(ILighting lighting, Func<bool> cancelled)
        {
            Error = null;
            failures.Clear();
            foreach (
                var device in lighting
                    .Zones.Where(z => requested.ContainsKey(z.Key) && !applied.Contains(z.Key))
                    .GroupBy(z => z.DeviceName)
            )
            {
                if (cancelled())
                    return;
                var batch = lighting as IMultiZoneLighting;
                if (batch != null)
                {
                    try
                    {
                        var zones = device.ToArray();
                        await batch.ApplyValuesAsync(
                            zones.Select(z =>
                            {
                                var v = requested[z.Key];
                                return new LightingValue
                                {
                                    Zone = z,
                                    Red = v.Red,
                                    Green = v.Green,
                                    Blue = v.Blue,
                                    Mode = v.Mode,
                                };
                            })
                        );
                        foreach (var zone in zones)
                            applied.Add(zone.Key);
                    }
                    catch (Exception e)
                    {
                        RecordFailure(device, e);
                    }
                }
                else
                    foreach (var group in device.GroupBy(z => requested[z.Key].Key))
                    {
                        if (cancelled())
                            return;
                        try
                        {
                            var zones = group.ToArray();
                            var value = requested[zones[0].Key];
                            await lighting.ApplyAsync(zones, value.Red, value.Green, value.Blue, value.Mode);
                            foreach (var zone in zones)
                                applied.Add(zone.Key);
                        }
                        catch (Exception e)
                        {
                            RecordFailure(group, e);
                        }
                    }
            }
        }
    }

    public sealed partial class App
    {
        int restoreGeneration;
        CancellationTokenSource restoreDelay;

        void CancelRestore()
        {
            restoreGeneration++;
            // Wake the retry immediately on suspend or a newer user/device event.
            if (restoreDelay != null)
                restoreDelay.Cancel();
        }

        async Task RestoreSavedLighting()
        {
            if (!settings.Restore || settings.Last == null || quitting)
                return;
            if (restoringLighting)
                return;
            restoringLighting = true;
            try
            {
                int generation = ++restoreGeneration;
                var restore = new LightingRestore(LightingStateMemory.Saved(settings));
                Func<bool> cancelled = () => generation != restoreGeneration || quitting || !settings.Restore;
                int[] delays = { 0, 2000, 4000, 8000, 15000, 30000, 30000 };
                StartupLog.Write("RGB restore requested; targets=" + restore.Remaining);
                for (int attempt = 0; attempt < delays.Length; attempt++)
                {
                    if (delays[attempt] > 0)
                    {
                        using (restoreDelay = new CancellationTokenSource())
                        {
                            try
                            {
                                await Task.Delay(delays[attempt], restoreDelay.Token);
                            }
                            catch (TaskCanceledException)
                            {
                                return;
                            }
                            finally
                            {
                                restoreDelay = null;
                            }
                        }
                    }
                    if (cancelled())
                        return;
                    await Connect(false, true);
                    if (cancelled())
                        return;
                    await operation.WaitAsync();
                    try
                    {
                        if (cancelled())
                            return;
                        busy = true;
                        SelectionChanged();
                        if (aura != null)
                            await restore.ApplyAvailable(aura, cancelled);
                        StartupLog.Write(
                            "RGB restore attempt="
                                + (attempt + 1)
                                + "; applied="
                                + restore.Applied
                                + "; remaining="
                                + restore.Remaining
                                + "; error="
                                + (restore.Error ?? (aura == null ? "lighting backend unavailable" : "none"))
                        );
                        if (cancelled())
                            return;
                        if (restore.Remaining == 0)
                        {
                            dirty = false;
                            State("Lighting restored", "Your saved colours are applied.");
                            return;
                        }
                        State(
                            "Waiting for saved lighting devices",
                            restore.Remaining
                                + " saved zone(s) still unavailable. "
                                + (restore.Error ?? "Retrying shortly.")
                        );
                    }
                    finally
                    {
                        busy = false;
                        SelectionChanged();
                        operation.Release();
                    }
                }
                if (!cancelled())
                    State(
                        "Some saved lighting could not be restored",
                        "EmberRGB will reconnect if OpenRGB becomes available."
                    );
            }
            finally
            {
                restoringLighting = false;
            }
        }
    }
}
