using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    // Keep scene definitions immutable. Only confirmed writes become remembered settings.
    sealed class SceneResult
    {
        public readonly HashSet<string> AppliedZones = new HashSet<string>();
        public readonly List<string> Applied = new List<string>();
        public readonly List<string> Failed = new List<string>();
        public readonly List<string> Unavailable = new List<string>();
        public bool AmbientApplied, MouseApplied;

        public bool Complete { get { return Failed.Count == 0 && Unavailable.Count == 0; } }

        public string Describe(string name)
        {
            var lines = new List<string> { Complete ? name + " active" : name + " · incomplete" };
            if (Applied.Count > 0)
                lines.Add("Applied · " + String.Join(", ", Applied));
            if (Failed.Count > 0)
                lines.Add("Failed · " + String.Join(", ", Failed));
            if (Unavailable.Count > 0)
                lines.Add("Unavailable · " + String.Join(", ", Unavailable));
            return String.Join(Environment.NewLine, lines);
        }

        public static List<LightingPreset> Filter(IEnumerable<LightingPreset> presets, Func<string, bool> include)
        {
            return (presets ?? Enumerable.Empty<LightingPreset>())
                .Select(p => LightingStateMemory.Copy(p, p.Zones.Where(include)))
                .Where(p => p.Zones.Count != 0).ToList();
        }

        public SceneProfile Remaining(SceneProfile snapshot)
        {
            return new SceneProfile
            {
                Name = snapshot.Name,
                Lighting = Filter(snapshot.Lighting, id => !AppliedZones.Contains(id)),
                AmbientMode = AmbientApplied ? null : snapshot.AmbientMode,
                AmbientColour = snapshot.AmbientColour,
                AmbientBrightness = snapshot.AmbientBrightness,
                AmbientRunning = snapshot.AmbientRunning,
                Polling = MouseApplied ? 0 : snapshot.Polling,
                DpiX = snapshot.DpiX,
                DpiY = snapshot.DpiY,
            };
        }
    }

    public sealed partial class App
    {
        void RememberSceneResult(SceneProfile scene, SceneProfile snapshot, SceneResult result)
        {
            foreach (var preset in SceneResult.Filter(scene.Lighting, result.AppliedZones.Contains))
                LightingStateMemory.Remember(settings, preset);
            var recovery = result.Remaining(snapshot);
            settings.PendingSceneRestore = SceneHasValues(recovery) ? recovery : null;
        }

        string SceneZoneLabel(string key)
        {
            var zone = aura == null ? null : aura.Zones.FirstOrDefault(z => z.Key == key);
            if (zone == null)
                return settings.LightingZoneName(key, key);
            string label = settings.LightingZoneName(key,
                String.IsNullOrEmpty(zone.Name) ? key : DiscoveredZoneName(zone));
            return String.IsNullOrEmpty(zone.DeviceName) || zone.DeviceName == label
                ? label : FriendlyName(zone.DeviceName) + " / " + label;
        }

        bool SupportsSceneMode(AuraZone zone, int mode)
        {
            string effect = mode == 0 ? "Off" : mode == 1 ? "Static"
                : mode == 2 ? "Breathing" : mode == 4 ? "Spectrum Cycle" : null;
            if (effect == null)
                return false;
            var hub = aura as LightingHub;
            return hub != null ? hub.Supports(new[] { zone }, effect)
                : mode == 0 || mode == 1 || aura.HardwareEffects;
        }

        void CheckSceneTargets(SceneProfile scene, SceneProfile snapshot, SceneResult result)
        {
            var available = new HashSet<string>(snapshot.Lighting.SelectMany(p => p.Zones));
            foreach (var preset in scene.Lighting)
            foreach (string key in preset.Zones)
            {
                var zone = aura == null ? null : aura.Zones.FirstOrDefault(z => z.Key == key);
                string reason = zone == null ? "disconnected"
                    : !available.Contains(key) ? "no saved colour to restore"
                    : !SupportsSceneMode(zone, preset.Mode) ? "unsupported effect" : null;
                if (reason == null)
                    continue;
                available.Remove(key);
                result.Unavailable.Add(SceneZoneLabel(key) + " (" + reason + ")");
            }
            snapshot.Lighting = SceneResult.Filter(snapshot.Lighting, available.Contains);
        }
    }
}
