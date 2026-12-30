using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EmberRGB
{
    public static class LightingStateMemory
    {
        public static LightingPreset Copy(LightingPreset source, IEnumerable<string> zones)
        {
            return new LightingPreset
            {
                Name = source.Name ?? "My lighting",
                Colour = source.Colour,
                Brightness = source.Brightness,
                Mode = source.Mode,
                Zones = zones.ToList(),
            };
        }

        public static IEnumerable<LightingPreset> Saved(Settings settings)
        {
            return settings.DeviceStates != null && settings.DeviceStates.Count > 0
                    ? (IEnumerable<LightingPreset>)settings.DeviceStates
                : settings.Last == null ? new LightingPreset[0]
                : new[] { settings.Last };
        }

        public static void Remember(Settings settings, LightingPreset applied)
        {
            var states = new Dictionary<string, LightingPreset>();
            foreach (var previous in Saved(settings))
            foreach (string key in previous.Zones)
                states[key] = Copy(previous, new[] { key });
            foreach (string key in applied.Zones)
                states[key] = Copy(applied, new[] { key });
            settings.DeviceStates = states
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Value)
                .ToList();
            settings.Last = Copy(applied, applied.Zones);
        }
    }

    // Each target keeps its newest edit, including targets no longer selected by the UI.
    public sealed class LiveLightingBuffer
    {
        sealed class Entry
        {
            public long Order;
            public LightingPreset Preset;
        }

        readonly Dictionary<string, Entry> edits = new Dictionary<string, Entry>();
        long order;
        public bool HasChanges
        {
            get { return edits.Count > 0; }
        }

        public void Clear()
        {
            edits.Clear();
        }

        public void Remove(IEnumerable<string> targets)
        {
            foreach (string key in targets)
                edits.Remove(key);
        }

        public void Enqueue(LightingPreset preset)
        {
            var entry = new Entry
            {
                Order = ++order,
                Preset = LightingStateMemory.Copy(preset, preset.Zones),
            };
            foreach (string key in entry.Preset.Zones)
                edits[key] = entry;
        }

        public List<LightingPreset> Take()
        {
            var result = edits
                .GroupBy(p => p.Value)
                .OrderBy(g => g.Key.Order)
                .Select(g => LightingStateMemory.Copy(g.Key.Preset, g.Select(p => p.Key)))
                .ToList();
            edits.Clear();
            return result;
        }
    }

    public sealed partial class App
    {
        readonly LiveLightingBuffer liveLightingEdits = new LiveLightingBuffer();
        readonly DispatcherTimer liveLightingTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80),
        };
        readonly DispatcherTimer liveLightingSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        bool liveLightingWriting,
            liveLightingUnsaved,
            liveLightingClosing;

        bool liveLightingConfigured;

        void ConfigureLiveLighting()
        {
            Find<Button>("ApplyButton").Visibility = Visibility.Collapsed;
            EnsureLiveLightingTimers();
            window.Closing += (s, e) => SaveLiveLighting();
        }

        void EnsureLiveLightingTimers()
        {
            if (liveLightingConfigured)
                return;
            liveLightingConfigured = true;
            liveLightingTimer.Tick += async (s, e) => await FlushLiveLighting();
            liveLightingSaveTimer.Tick += (s, e) => SaveLiveLighting();
        }

        void SaveLiveLighting()
        {
            liveLightingSaveTimer.Stop();
            if (!liveLightingUnsaved)
                return;
            liveLightingUnsaved = false;
            SaveSettings();
        }

        async Task FinishLiveLighting()
        {
            liveLightingClosing = true;
            liveLightingTimer.Stop();
            while (liveLightingEdits.HasChanges && aura != null && !quitting)
            {
                await FlushLiveLighting();
                if (liveLightingEdits.HasChanges)
                    await Task.Delay(80);
            }
            SaveLiveLighting();
        }

        void CancelLiveLighting()
        {
            liveLightingTimer.Stop();
            liveLightingEdits.Clear();
        }

        void QueueLiveLighting(bool fromQuickPanel = false)
        {
            if (
                (window != null && !uxReady)
                || uxSync
                || quitting
                || liveLightingClosing
                || aura == null
                || (!fromQuickPanel && Find<ScrollViewer>("LightingScroll").Visibility != Visibility.Visible)
            )
                return;
            try
            {
                EnsureLiveLightingTimers();
                liveLightingEdits.Enqueue(ReadPreset());
                liveLightingTimer.Start();
            }
            catch (ArgumentException)
            {
                liveLightingEdits.Remove(SelectedLightingZones().Select(z => z.Key));
                if (!liveLightingEdits.HasChanges)
                    liveLightingTimer.Stop();
            }
        }

        async Task FlushLiveLighting()
        {
            liveLightingTimer.Stop();
            if (quitting || aura == null)
            {
                liveLightingEdits.Clear();
                return;
            }
            if (!liveLightingEdits.HasChanges || liveLightingWriting)
                return;
            if (!await operation.WaitAsync(0))
            {
                liveLightingTimer.Start();
                return;
            }
            var backend = aura;
            var edits = liveLightingEdits.Take();
            liveLightingWriting = true;
            try
            {
                busy = true;
                SelectionChanged();
                foreach (var edit in edits)
                {
                    if (quitting || !Object.ReferenceEquals(backend, aura))
                        break;
                    var chosen = backend.Zones.Where(z => edit.Zones.Contains(z.Key)).ToArray();
                    if (chosen.Length == 0)
                        continue;
                    var colour = (Color)ColorConverter.ConvertFromString(edit.Colour);
                    double scale = edit.Brightness / 100.0;
                    await backend.ApplyAsync(
                        chosen,
                        (byte)Math.Round(colour.R * scale),
                        (byte)Math.Round(colour.G * scale),
                        (byte)Math.Round(colour.B * scale),
                        edit.Mode
                    );
                    LightingStateMemory.Remember(
                        settings,
                        LightingStateMemory.Copy(edit, chosen.Select(z => z.Key))
                    );
                    liveLightingUnsaved = true;
                    liveLightingSaveTimer.Stop();
                    liveLightingSaveTimer.Start();
                }
                if (!liveLightingEdits.HasChanges)
                {
                    dirty = false;
                    State("Lighting updated", "Changes apply live to the selected devices.");
                }
            }
            catch (Exception e)
            {
                CancelLiveLighting();
                State("Couldn't update lighting", e.GetBaseException().Message);
                if (e is System.IO.IOException || e is ObjectDisposedException)
                    HandleLightingWriteFailure();
            }
            finally
            {
                liveLightingWriting = false;
                busy = false;
                SelectionChanged();
                operation.Release();
                if (liveLightingEdits.HasChanges && !quitting)
                    liveLightingTimer.Start();
            }
        }

        void LightingTargetsChanged()
        {
            if (!uxReady || uxSync)
                return;
            CancelRestore();
            if (activePreset != null)
            {
                activePreset = null;
                RefreshPresets();
            }
            SelectionChanged();
        }
    }
}
