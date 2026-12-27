using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading.Tasks;

namespace EmberRGB
{
    // OpenRGB owns its controllers. VIA owns only the tested raw-HID keyboard
    // collection, independently of the normal keyboard/input collections.
    public sealed class LightingHub : ILighting, IMultiZoneLighting
    {
        OpenRgbLighting rgb;
        ViaKeyboard keyboard;
        bool disposed;
        readonly Func<OpenRgbLighting> createOpenRgb;
        readonly Dictionary<AuraZone, ILighting> owners = new Dictionary<AuraZone, ILighting>();
        public readonly List<string> Notes = new List<string>();
        public List<RgbDevice> Devices
        {
            get { return rgb == null ? new List<RgbDevice>() : rgb.Devices; }
        }
        public List<AuraZone> Zones { get; private set; }
        public bool HardwareEffects
        {
            get { return rgb != null; }
        }
        public string Firmware
        {
            get
            {
                return String.Join(
                    "\r\n",
                    new[]
                    {
                        rgb == null ? "OpenRGB unavailable" : rgb.Firmware,
                        keyboard == null ? "VIA keyboard unavailable" : keyboard.Firmware,
                    }
                );
            }
        }
        internal bool CanStartService { get; private set; }
        internal bool CanInstallOpenRgb { get; private set; }

        internal string Unavailable(RgbDevice device)
        {
            return rgb == null ? "SDK unavailable." : rgb.Unavailable(device);
        }

        internal string DeviceSummary
        {
            get
            {
                int count = Zones.Select(z => z.DeviceName).Distinct().Count();
                if (count > 0)
                    return count == 1
                        ? "1 controllable lighting device"
                        : count + " controllable lighting devices";
                if (rgb == null)
                    return "Lighting backend unavailable";
                return Devices.Count > 0
                    ? "Detected lights · no writable zones"
                    : "No lighting controllers reported";
            }
        }
        internal string HeaderNote
        {
            get { return rgb == null ? null : rgb.HeaderNote; }
        }

        internal int SavedSize(RgbDevice device, int index)
        {
            return rgb.SavedSize(device, index);
        }

        internal Task SizeHeader(RgbDevice device, int index, int count)
        {
            if (rgb == null)
                throw new IOException("The lighting backend disconnected. Refresh devices.");
            return rgb.SizeHeader(device, index, count);
        }

        internal LightingHub(Func<bool> restoreSizes)
            : this(
                () =>
                    new OpenRgbLighting(
                        new OpenRgb(),
                        Path.Combine(Settings.Folder, "argb-headers.txt"),
                        restoreSizes
                    )
            ) { }

        public LightingHub()
            : this(() => new OpenRgbLighting()) { }

        internal LightingHub(Func<OpenRgbLighting> createOpenRgb)
        {
            this.createOpenRgb = createOpenRgb;
            Zones = new List<AuraZone>();
        }

        internal string OpenRgbStatus { get; private set; }
        internal bool OpenRgbConnectionLost
        {
            get { return rgb != null && !rgb.IsConnected; }
        }
        internal bool NeedsOpenRgbRefresh
        {
            get { return rgb == null || !rgb.IsConnected || rgb.Devices.Any(device => device.Incomplete); }
        }

        internal async Task<bool> RefreshOpenRgbAsync()
        {
            bool changed = false;
            CanStartService = false;
            CanInstallOpenRgb = false;
            if (rgb != null && !rgb.IsConnected)
            {
                ReplaceOpenRgb(null);
                changed = true;
            }
            var candidate = createOpenRgb();
            Exception failure = null;
            try
            {
                await Task.Run((Action)LightingOwnership.CheckOpenRgb);
                await candidate.DiscoverAsync();
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (disposed || failure != null)
            {
                candidate.Dispose();
                if (!disposed)
                {
                    int openRgbs = await Task.Run(() => LightingOwnership.ProcessCount("OpenRGB"));
                    if (openRgbs > 0 && keyboard != null)
                    {
                        ReleaseKeyboard();
                        changed = true;
                    }
                    OpenRgbStatus = await Task.Run(() => DescribeOpenRgbFailure(failure));
                }
                return changed;
            }
            if (!LightingOwnership.ViaAvailable(candidate.Devices, true, 1))
                ReleaseKeyboard();
            ReplaceOpenRgb(candidate);
            OpenRgbStatus = candidate.Devices.Any(device => device.Incomplete)
                ? "OpenRGB reported incomplete device detection. EmberRGB will retry."
                : null;
            return true;
        }

        void ReleaseKeyboard()
        {
            if (keyboard == null)
                return;
            foreach (var zone in keyboard.Zones)
            {
                Zones.Remove(zone);
                owners.Remove(zone);
            }
            keyboard.Dispose();
            keyboard = null;
        }

        void ReplaceOpenRgb(OpenRgbLighting replacement)
        {
            if (rgb != null)
            {
                foreach (var zone in rgb.Zones)
                {
                    Zones.Remove(zone);
                    owners.Remove(zone);
                }
                rgb.Dispose();
            }
            rgb = replacement;
            if (rgb != null)
                foreach (var zone in rgb.Zones)
                {
                    Zones.Add(zone);
                    owners.Add(zone, rgb);
                }
        }

        string DescribeOpenRgbFailure(Exception error)
        {
            string conflict = LightingOwnership.Conflict(
                LightingOwnership.ProcessCount("SignalRgb"),
                LightingOwnership.ProcessCount("OpenRGB")
            );
            if (conflict != null)
                return conflict;
            try
            {
                using (var service = new ServiceController("OpenRGB"))
                {
                    if (service.Status == ServiceControllerStatus.Stopped)
                    {
                        using (
                            var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                                @"SYSTEM\CurrentControlSet\Services\OpenRGB"
                            )
                        )
                        {
                            if (key == null || Convert.ToInt32(key.GetValue("Start", 4)) == 4)
                                return "The OpenRGB service is disabled. Enable the existing service in Windows to use this backend.";
                        }
                        if (!OpenRgbService.Verified())
                            return "Check the existing OpenRGB service in Windows. Its program or installation permissions could not be verified.";
                        CanStartService = LightingOwnership.MayStartService(
                            true,
                            LightingOwnership.ProcessCount("OpenRGB")
                        );
                        return CanStartService
                            ? "The installed OpenRGB service is stopped."
                            : "OpenRGB desktop is running while the service is stopped. Enable the desktop SDK server or quit it before starting the service.";
                    }
                    if (service.Status == ServiceControllerStatus.StartPending)
                        return "OpenRGB service is starting. EmberRGB will reconnect automatically.";
                }
            }
            catch (InvalidOperationException serviceError)
            {
                var cause = serviceError.GetBaseException() as System.ComponentModel.Win32Exception;
                if (
                    cause != null
                    && cause.NativeErrorCode == 1060
                    && HardwarePackages.OpenRgbInstallAbsent()
                    && LightingOwnership.ProcessCount("OpenRGB") == 0
                    && !File.Exists(
                        Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                            "OpenRGB",
                            "OpenRGB.exe"
                        )
                    )
                )
                {
                    CanInstallOpenRgb = true;
                    return "No running OpenRGB backend was found. Use Advanced lighting setup or enable the local SDK server in your existing OpenRGB installation.";
                }
            }
            catch (System.ComponentModel.Win32Exception) { }
            return "OpenRGB SDK is unavailable. Check that its local server is running. "
                + error.GetBaseException().Message;
        }

        public async Task DiscoverAsync()
        {
            await Task.Run((Action)LightingOwnership.CheckOpenRgb);
            await RefreshOpenRgbAsync();
            if (disposed)
                return;
            if (OpenRgbStatus != null)
                Notes.Add(OpenRgbStatus);
            if (HeaderNote != null)
                Notes.Add(HeaderNote);
            int openRgbs = await Task.Run(() => LightingOwnership.ProcessCount("OpenRGB"));
            if (!LightingOwnership.ViaAvailable(Devices, rgb != null, openRgbs))
                Notes.Add(
                    "OpenRGB may own the VIA keyboard. Enable its local SDK server and refresh, or close OpenRGB before using direct VIA control."
                );
            else
            {
                var candidates = await Task.Run(
                    () =>
                        Hid.Enumerate(0x320F, 0x5044)
                            .Where(d =>
                                d.Vid == 0x320F && d.Pid == 0x5044 && d.UsagePage == 0xFF60 && d.Usage == 0x61
                            )
                            .ToArray()
                );
                if (disposed)
                    return;
                if (candidates.Length == 1)
                {
                    try
                    {
                        keyboard = new ViaKeyboard(candidates[0]);
                        await keyboard.DiscoverAsync();
                    }
                    catch (Exception e)
                    {
                        if (keyboard != null)
                            keyboard.Dispose();
                        keyboard = null;
                        Notes.Add("Keyboard: " + e.GetBaseException().Message);
                    }
                }
                else if (candidates.Length > 1)
                    Notes.Add(
                        "Multiple matching VIA keyboards found; direct control is disabled until one can be identified uniquely."
                    );
            }
            if (!disposed && keyboard != null)
                foreach (var z in keyboard.Zones)
                {
                    Zones.Insert(0, z);
                    owners.Add(z, keyboard);
                }
        }

        public bool Supports(IEnumerable<AuraZone> selection, string effect)
        {
            var zones = selection.ToArray();
            if (zones.Length == 0 || zones.Any(z => !owners.ContainsKey(z)))
                return false;
            return zones
                .GroupBy(z => owners[z])
                .All(group =>
                    group.Key == keyboard
                        ? (effect == "Static" || effect == "Off")
                        : rgb.Supports(group, effect)
                );
        }

        async Task CheckWriteOwners(IEnumerable<AuraZone> selected)
        {
            bool writingVia =
                keyboard != null
                && selected.Any(zone => owners.ContainsKey(zone) && owners[zone] == keyboard);
            var currentRgb = rgb;
            try
            {
                await Task.Run(() =>
                {
                    LightingOwnership.CheckOpenRgb();
                    if (!writingVia || LightingOwnership.ProcessCount("OpenRGB") == 0)
                        return;
                    if (
                        currentRgb == null
                        || !currentRgb.IsConnected
                        || !LightingOwnership.ViaAvailable(currentRgb.CurrentControllers(), true, 1)
                    )
                        throw new IOException(
                            "OpenRGB may now own the keyboard. Refresh devices before using direct VIA."
                        );
                });
            }
            catch
            {
                if (writingVia)
                    ReleaseKeyboard();
                throw;
            }
        }

        public async Task ApplyAsync(IEnumerable<AuraZone> selection, byte r, byte g, byte b, int mode)
        {
            var zones = selection.ToArray();
            string effect =
                mode == 0 ? "Off"
                : mode == 1 ? "Static"
                : mode == 2 ? "Breathing"
                : mode == 4 ? "Spectrum Cycle"
                : null;
            if (effect == null || !Supports(zones, effect))
                throw new InvalidOperationException(
                    "Choose lighting zones that support this effect. Keyboard lighting currently supports Static and Off."
                );
            await CheckWriteOwners(zones);
            try
            {
                foreach (var group in zones.GroupBy(z => owners[z]))
                    await group.Key.ApplyAsync(group, r, g, b, mode);
            }
            catch (Exception e)
            {
                throw new IOException(
                    "Lighting update stopped; some selected devices may already have changed. " + e.Message,
                    e
                );
            }
        }

        public async Task ApplyValuesAsync(IEnumerable<LightingValue> values)
        {
            var edits = values.ToArray();
            await CheckWriteOwners(edits.Select(v => v.Zone));
            foreach (var value in edits)
                if (!owners.ContainsKey(value.Zone))
                    throw new InvalidOperationException("A saved zone is no longer connected.");
            foreach (var owner in edits.GroupBy(v => owners[v.Zone]))
            {
                var batch = owner.Key as IMultiZoneLighting;
                if (batch != null)
                    await batch.ApplyValuesAsync(owner);
                else
                    foreach (
                        var group in owner.GroupBy(v => v.Red + ":" + v.Green + ":" + v.Blue + ":" + v.Mode)
                    )
                    {
                        var first = group.First();
                        await owner.Key.ApplyAsync(
                            group.Select(v => v.Zone),
                            first.Red,
                            first.Green,
                            first.Blue,
                            first.Mode
                        );
                    }
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (keyboard != null)
                keyboard.Dispose();
            if (rgb != null)
                rgb.Dispose();
        }
    }
}
