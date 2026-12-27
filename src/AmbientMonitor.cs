using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using AmbientLite.Control;

namespace EmberRGB
{
    internal sealed class AmbientMonitorUnavailableException : IOException
    {
        internal readonly Reply Current;

        internal AmbientMonitorUnavailableException(Reply current, string name)
            : base(
                "Reconnect " + name + " or choose another capture monitor. Your saved selection is preserved."
            )
        {
            Current = current;
        }
    }

    internal sealed class AmbientMonitorSnapshotException : IOException
    {
        internal readonly Reply Current;

        internal AmbientMonitorSnapshotException(Reply current)
            : base("The ambient engine's display list is out of date. Refresh the companion display list.")
        {
            Current = current;
        }
    }

    [DataContract]
    internal sealed class AmbientMonitorPreference
    {
        [DataMember]
        public int Version = 1;

        [DataMember]
        public string Identity,
            Name;
        internal static string FileName
        {
            get { return Path.Combine(Settings.Folder, "ambient-monitor.json"); }
        }

        internal static AmbientMonitorPreference Load()
        {
            if (!File.Exists(FileName))
                return null;
            using (var stream = File.OpenRead(FileName))
            {
                if (stream.Length > 8192)
                    throw new IOException("The saved ambient monitor preference is invalid.");
                var value = (AmbientMonitorPreference)
                    new DataContractJsonSerializer(typeof(AmbientMonitorPreference)).ReadObject(stream);
                if (
                    value == null
                    || value.Version != 1
                    || String.IsNullOrWhiteSpace(value.Identity)
                    || value.Identity.Length > 1024
                )
                    throw new IOException("The saved ambient monitor preference is invalid.");
                return value;
            }
        }

        internal static void Save(AmbientMonitorPreference value)
        {
            Directory.CreateDirectory(Settings.Folder);
            string temporary = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = File.Create(temporary))
                    new DataContractJsonSerializer(typeof(AmbientMonitorPreference)).WriteObject(
                        stream,
                        value
                    );
                if (File.Exists(FileName))
                    File.Replace(temporary, FileName, null);
                else
                    File.Move(temporary, FileName);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        internal DisplayScreen Resolve(IEnumerable<DisplayScreen> screens)
        {
            var matches = screens
                .Where(s => String.Equals(s.Id, Identity, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (String.IsNullOrWhiteSpace(Identity) || matches.Count != 1)
                return null;
            var match = matches[0];
            return
                !String.IsNullOrWhiteSpace(match.DeviceName)
                && screens.Count(s =>
                    String.Equals(s.DeviceName, match.DeviceName, StringComparison.OrdinalIgnoreCase)
                ) == 1
                ? match
                : null;
        }
    }

    public sealed partial class App
    {
        internal Func<AmbientMonitorPreference> ambientMonitorLoad = AmbientMonitorPreference.Load;
        internal Action<AmbientMonitorPreference> ambientMonitorSave = AmbientMonitorPreference.Save;
        internal Func<Task<List<DisplayScreen>>> ambientMonitorRead = () =>
            Task.Run(() => new DisplayNative().Read());
        int ambientMonitorIntentVersion;

        async Task<AmbientMonitorPreference> IdentifyAmbientMonitor(string device)
        {
            var screens = await ambientMonitorRead();
            var matches = screens
                .Where(s => String.Equals(s.DeviceName, device, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1 || String.IsNullOrWhiteSpace(matches[0].Id))
                throw new IOException(
                    "Could not identify the selected physical monitor. Refresh your displays and select it again."
                );
            var choice = new AmbientMonitorPreference { Identity = matches[0].Id, Name = matches[0].Name };
            if (choice.Resolve(screens) == null)
                throw new IOException("The selected physical monitor is ambiguous. Refresh your displays.");
            return choice;
        }

        async Task RememberAmbientMonitor(string device, bool explicitChoice = false)
        {
            if (!explicitChoice && ambientMonitorLoad() != null)
                return;
            ambientMonitorSave(await IdentifyAmbientMonitor(device));
        }

        async Task<Reply> ApplyAmbientDraft(Options requested)
        {
            bool changed =
                ambientBaseline == null
                || !String.Equals(
                    requested.Monitor,
                    ambientBaseline.Monitor,
                    StringComparison.OrdinalIgnoreCase
                );
            var choice = changed ? await IdentifyAmbientMonitor(requested.Monitor) : null;
            var reply = await AmbientCall("apply", requested);
            if (choice != null)
            {
                var confirmed = choice.Resolve(await ambientMonitorRead());
                if (
                    confirmed == null
                    || !String.Equals(
                        confirmed.DeviceName,
                        reply.Settings.Monitor,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    throw new IOException(
                        "Windows could not confirm the selected capture monitor. Refresh your displays."
                    );
                ambientMonitorSave(choice);
            }
            return reply;
        }

        const string LegacyAmbientMessage =
            "Close the older AmbientLite from its tray and connect the bundled companion to enable controls.";

        static bool CanControlAmbient(Reply reply)
        {
            return reply != null && reply.GuardsProcessId && reply.ProcessId > 0;
        }

        async Task<Reply> AmbientMonitorCall(string command, Reply current, Options options = null)
        {
            if (!CanControlAmbient(current))
                throw new IOException(LegacyAmbientMessage);
            if (
                command == "apply"
                && current.Companion
                && current.Settings.Mode == "static"
                && options.Mode == "screen"
            )
            {
                var preference = ambientMonitorLoad();
                bool migrate = preference == null;
                int intent = ambientMonitorIntentVersion;
                if (
                    preference == null
                    || !String.Equals(
                        options.Monitor,
                        current.Settings.Monitor,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    preference = await IdentifyAmbientMonitor(options.Monitor);
                var target = preference.Resolve(await ambientMonitorRead());
                if (target == null)
                    throw new AmbientMonitorUnavailableException(current, preference.Name);
                current = await SendAmbientCommand("refresh-displays", current, null);
                target = preference.Resolve(await ambientMonitorRead());
                if (
                    target == null
                    || current.Displays == null
                    || !current.Displays.Any(d =>
                        String.Equals(d.Id, target.DeviceName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                    throw new AmbientMonitorUnavailableException(current, preference.Name);
                options = Wire.Decode<Options>(Wire.Encode(options));
                options.Monitor = target.DeviceName;
                if (intent != ambientMonitorIntentVersion || quitting || exitDraining || ambientSuspended)
                    throw new IOException("Ambient playback changed while choosing a capture monitor.");
                var applied = await SendAmbientCommand(command, current, options);
                if (
                    migrate
                    && String.Equals(
                        applied.Settings.Monitor,
                        target.DeviceName,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    ambientMonitorSave(preference);
                return applied;
            }
            return await SendAmbientCommand(command, current, options);
        }

        async Task<Reply> SendAmbientCommand(string command, Reply current, Options options)
        {
            var request = new Request
            {
                Command = command,
                ExpectedKey = current.SettingsKey,
                ExpectedProcessId = current.ProcessId,
                Settings = options,
            };
            var reply = ambientTransport == null ? await Wire.Call(request) : await ambientTransport(request);
            if (reply == null || !reply.Ok)
                throw new IOException(reply == null ? "AmbientLite disconnected." : reply.Error);
            if (reply.ProcessId != current.ProcessId)
                throw new IOException("The AmbientLite process changed. Refresh the connection.");
            return reply;
        }

        async Task<Reply> PauseForDisplayRefresh(Reply current)
        {
            if (!current.Running)
                return current;
            int intent = ambientMonitorIntentVersion;
            current = await AmbientMonitorCall("pause", current);
            if (intent == ambientMonitorIntentVersion)
                ambientResumeAfterMonitor = true;
            return current;
        }

        async Task<Reply> RefreshAmbientDisplays(Reply current)
        {
            if (!current.Companion || !CanControlAmbient(current) || current.Settings.Mode == "static")
                return current;
            int intent = ambientMonitorIntentVersion;
            current = await PauseForDisplayRefresh(current);
            if (!current.CanRefreshDisplays)
                throw new IOException(
                    "Reconnect the bundled AmbientLite companion to refresh its capture screens."
                );
            current = await AmbientMonitorCall("refresh-displays", current);
            current = await RestoreAmbientMonitor(current);
            if (
                ambientResumeAfterMonitor
                && intent == ambientMonitorIntentVersion
                && !quitting
                && !exitDraining
                && !ambientSuspended
            )
            {
                current = await AmbientReady(await AmbientMonitorCall("start", current));
                if (current.Running)
                    ambientResumeAfterMonitor = false;
            }
            return current;
        }

        async Task<Reply> RestoreAmbientMonitor(Reply current)
        {
            if (!CanControlAmbient(current) || current.Settings.Mode == "static")
                return current;
            var preference = ambientMonitorLoad();
            if (preference == null)
            {
                await RememberAmbientMonitor(current.Settings.Monitor);
                return current;
            }
            var target = preference.Resolve(await ambientMonitorRead());
            if (target == null)
            {
                current = await PauseForDisplayRefresh(current);
                throw new AmbientMonitorUnavailableException(current, preference.Name);
            }
            if (
                current.Displays == null
                || !current.Displays.Any(d =>
                    String.Equals(d.Id, target.DeviceName, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                throw new AmbientMonitorSnapshotException(await PauseForDisplayRefresh(current));
            }
            if (
                String.Equals(target.DeviceName, current.Settings.Monitor, StringComparison.OrdinalIgnoreCase)
            )
                return current;
            bool running = current.Running;
            int intent = ambientMonitorIntentVersion;
            if (running)
                current = await AmbientMonitorCall("pause", current);
            var options = Wire.Decode<Options>(Wire.Encode(current.Settings));
            options.Monitor = target.DeviceName;
            current = await AmbientMonitorCall("apply", current, options);
            if (
                running
                && intent == ambientMonitorIntentVersion
                && !quitting
                && !exitDraining
                && !ambientSuspended
            )
                current = await AmbientMonitorCall("start", current);
            ambientRecoveryLog("Ambient monitor restored by physical identity; device=" + target.DeviceName);
            return current;
        }
    }
}
