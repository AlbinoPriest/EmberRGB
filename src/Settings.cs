using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace EmberRGB
{
    [DataContract]
    public sealed class SceneProfile
    {
        [DataMember]
        public string Name,
            Executable,
            AmbientMode,
            AmbientColour;

        [DataMember]
        public List<LightingPreset> Lighting;

        [DataMember]
        public int AmbientBrightness,
            DpiX,
            DpiY,
            Polling;

        [DataMember]
        public bool AmbientRunning;

        [DataMember(EmitDefaultValue = false)]
        public bool AnySteamGame;
    }

    [DataContract]
    public sealed class LightingPreset
    {
        [DataMember]
        public string Name;

        [DataMember]
        public string Colour;

        [DataMember]
        public int Brightness;

        [DataMember]
        public int Mode;

        [DataMember]
        public List<string> Zones = new List<string>();
    }

    [DataContract]
    public sealed class MetricSlotSetting
    {
        [DataMember]
        public string Id;

        [DataMember(EmitDefaultValue = false)]
        public string Label,
            Unit;
    }

    [DataContract]
    public sealed class DashboardLayoutPreference
    {
        [DataMember(EmitDefaultValue = false)]
        public string[] Cards;

        [DataMember(EmitDefaultValue = false)]
        public string Density;

        [DataMember(EmitDefaultValue = false)]
        public bool? GpuFirst, HideTrends;
    }

    [DataContract]
    public sealed class Settings
    {
        [DataMember(EmitDefaultValue = false)]
        public MetricSlotSetting FirstMetric,
            SecondMetric;

        [DataMember]
        public List<LightingPreset> Presets = new List<LightingPreset>();

        [DataMember]
        public LightingPreset Last;

        [DataMember]
        public List<LightingPreset> DeviceStates = new List<LightingPreset>();

        [DataMember]
        public bool Restore;

        [DataMember]
        public bool AmbientOnLaunch;

        [DataMember]
        public bool AmbientLaunchConfigured = true;

        [DataMember]
        public bool ShowDashboardOnStartup = true;

        [DataMember]
        public int MonitorSeconds = 1;

        [DataMember]
        public bool LibreSensorCatalog = true;

        [DataMember(EmitDefaultValue = false)]
        public bool AllowSharedCorsairPsu;

        [DataMember(EmitDefaultValue = false)]
        public bool EnableLegacyAsusSensors;

        // Only a missing profile should show onboarding. Existing and unreadable files stay untouched.
        internal bool NewProfile;

        [DataMember(EmitDefaultValue = false)]
        public Dictionary<string, string> FanNames;

        [DataMember(EmitDefaultValue = false)]
        public Dictionary<string, string> LightingZoneNames;

        internal string LightingZoneName(string key, string fallback)
        {
            string label;
            return !String.IsNullOrEmpty(key) && LightingZoneNames != null
                && LightingZoneNames.TryGetValue(key, out label) && !String.IsNullOrWhiteSpace(label)
                && label.Length <= 40 && !Regex.IsMatch(label, @"[\x00-\x1f]") ? label : fallback;
        }

        internal bool RenameLightingZone(string key, string name)
        {
            name = (name ?? "").Trim();
            if (String.IsNullOrWhiteSpace(key) || name.Length > 40 || Regex.IsMatch(name, @"[\x00-\x1f]"))
                return false;
            if (name.Length == 0)
            {
                if (LightingZoneNames != null)
                {
                    LightingZoneNames.Remove(key);
                    if (LightingZoneNames.Count == 0)
                        LightingZoneNames = null;
                }
            }
            else
            {
                if (LightingZoneNames == null)
                    LightingZoneNames = new Dictionary<string, string>(StringComparer.Ordinal);
                LightingZoneNames[key] = name;
            }
            return true;
        }

        internal string FanName(string key, string fallback)
        {
            string name;
            return !String.IsNullOrEmpty(key) && FanNames != null && FanNames.TryGetValue(key, out name)
                && !String.IsNullOrWhiteSpace(name) && name.Length <= 32 && !Regex.IsMatch(name, @"[\x00-\x1f]")
                ? name : fallback;
        }

        [DataMember]
        public string CpuFanSensor,
            GpuFanSensor,
            WindowScreen;

        [DataMember]
        public double WindowLeft = 0.5,
            WindowTop = 0.5,
            WindowWidth = 1240,
            WindowHeight = 800;

        [DataMember]
        public bool WindowMaximized;

        [DataMember]
        public bool AppNetworkEnabled;

        [DataMember]
        public bool? SidebarExpanded;

        [DataMember(EmitDefaultValue = false)]
        public List<string> HiddenTabs;

        [DataMember(EmitDefaultValue = false)]
        public List<string> HiddenProcessorMetrics;

        [DataMember]
        public string Appearance;

        [DataMember(EmitDefaultValue = false)]
        public string MonitoringLayout;

        [DataMember]
        public string QuickPanelLayout;

        [DataMember(EmitDefaultValue = false)]
        public Dictionary<string, string[]> QuickPanelSections;
        [DataMember(EmitDefaultValue = false)]
        public bool DashboardGpuFirst, HideDashboardTrends;

        [DataMember(EmitDefaultValue = false)]
        public Dictionary<string, DashboardLayoutPreference> DashboardLayouts;

        [DataMember]
        public string[] AppearanceColors;

        [DataMember(EmitDefaultValue = false)]
        public List<SceneProfile> Scenes;

        [DataMember]
        public bool AutoScenes;

        [DataMember(EmitDefaultValue = false)]
        public SceneProfile PendingSceneRestore;

        [OnDeserializing]
        void MonitoringDefaults(StreamingContext context)
        {
            DeviceStates = new List<LightingPreset>();
            ShowDashboardOnStartup = true;
            MonitorSeconds = 1;
            LibreSensorCatalog = true;
            WindowLeft = 0.5;
            WindowTop = 0.5;
            WindowWidth = 1240;
            WindowHeight = 800;
        }

        [OnDeserialized]
        void UpgradeAmbientLaunch(StreamingContext context)
        {
            // Older previews did not record an explicit choice. The unified app now
            // connects its companion by default; a saved choice in this version wins.
            if (MonitorSeconds != 1 && MonitorSeconds != 2 && MonitorSeconds != 5)
                MonitorSeconds = 1;
            if (!AmbientLaunchConfigured)
            {
                AmbientOnLaunch = true;
                AmbientLaunchConfigured = true;
            }
        }

        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EmberRGB"
        );
        public static readonly string FileName = Path.Combine(Folder, "settings.json");
        public static string Warning;

        public static Settings Load()
        {
            if (!File.Exists(FileName))
                return new Settings { NewProfile = true };
            try
            {
                using (var f = File.OpenRead(FileName))
                {
                    if (f.Length > 1024 * 1024)
                        throw new InvalidDataException("Settings file is too large.");
                    var s = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(f);
                    if (s == null || s.Presets == null || s.Presets.Count > 100)
                        throw new InvalidDataException("Invalid presets.");
                    if (s.DeviceStates == null)
                        s.DeviceStates = new List<LightingPreset>();
                    if (s.DeviceStates.Count > 128)
                        throw new InvalidDataException("Too many saved device states.");
                    foreach (var p in s.DeviceStates)
                        Validate(p);
                    foreach (var p in s.Presets)
                        Validate(p);
                    if (s.Last != null)
                        Validate(s.Last);
                    return s;
                }
            }
            catch (Exception e)
            {
                Warning = "Saved settings could not be read. The original file is retained: " + e.Message;
                return new Settings();
            }
        }

        static void Validate(LightingPreset p)
        {
            if (
                p == null
                || p.Name == null
                || p.Name.Length > 80
                || p.Colour == null
                || !Regex.IsMatch(p.Colour, "^#[0-9a-fA-F]{6}$")
                || p.Brightness < 0
                || p.Brightness > 100
                || (p.Mode != 0 && p.Mode != 1 && p.Mode != 2 && p.Mode != 4)
                || p.Zones == null
                || p.Zones.Count > 128
                || p.Zones.Exists(z => z == null || z.Length > 256)
            )
                throw new InvalidDataException("Invalid saved lighting values.");
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            string temp = FileName + ".tmp";
            using (var f = File.Create(temp))
                new DataContractJsonSerializer(typeof(Settings)).WriteObject(f, this);
            if (File.Exists(FileName))
                File.Replace(temp, FileName, FileName + ".bak");
            else
                File.Move(temp, FileName);
        }
    }
}
