using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace EmberRGB
{
    [DataContract]
    public sealed class HomeAssistantReceipt
    {
        [DataMember]
        public string Id;

        [DataMember]
        public long Until;
    }

    [DataContract]
    public sealed class HomeAssistantPublicState
    {
        [DataMember(Name = "state")]
        public string State;

        [DataMember(Name = "result")]
        public string Result;

        [DataMember(Name = "request_id")]
        public string RequestId;

        [DataMember(Name = "rustdesk")]
        public string RustDesk;
    }

    public sealed class HomeAssistantBridge : IDisposable
    {
        readonly object gate = new object(),
            actionGate = new object();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        readonly IHomeAssistantActions actions;
        readonly HomeAssistantCommandGuard guard = new HomeAssistantCommandGuard();
        readonly List<HomeAssistantReceipt> receipts = new List<HomeAssistantReceipt>();
        HomeAssistantConfiguration config = new HomeAssistantConfiguration();
        HomeAssistantStatus status = new HomeAssistantStatus { Installed = true };
        HomeAssistantMqtt mqtt;
        NamedPipeServerStream pipe;
        Task worker,
            control;
        Timer shutdownNotice;
        long shutdownUntil;
        readonly string owner,
            baseTopic,
            storagePath;
        int generation;

        public HomeAssistantBridge(string owner, IHomeAssistantActions actions)
            : this(owner, actions, HomeAssistantSetup.DataPath) { }

        internal HomeAssistantBridge(string owner, IHomeAssistantActions actions, string storagePath)
        {
            this.owner = new SecurityIdentifier(owner).Value;
            this.actions = actions;
            this.storagePath = storagePath;
            this.baseTopic = TopicFor(owner);
            status.Topic = baseTopic;
            status.RustDesk = actions.RustDeskStatus();
            status.ServiceVersion = System
                .Reflection.Assembly.GetExecutingAssembly()
                .GetName()
                .Version.ToString();
        }

        public static string TopicFor(string owner)
        {
            string identity = Environment.MachineName;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    identity += "|" + (key.GetValue("MachineGuid") as string);
            }
            catch { }
            using (var hash = SHA256.Create())
            {
                string id = BitConverter
                    .ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity + "|" + owner)))
                    .Replace("-", "")
                    .Substring(0, 16)
                    .ToLowerInvariant();
                return "emberrgb/" + id;
            }
        }

        string ConfigPath
        {
            get { return Path.Combine(storagePath, "configuration.dpapi"); }
        }
        string ReceiptPath
        {
            get { return Path.Combine(storagePath, "receipts.json"); }
        }

        internal void LoadStored()
        {
            try
            {
                if (File.Exists(ConfigPath))
                    config = HomeAssistantJson.Read<HomeAssistantConfiguration>(
                        ProtectedData.Unprotect(
                            File.ReadAllBytes(ConfigPath),
                            null,
                            DataProtectionScope.LocalMachine
                        )
                    );
                if (File.Exists(ReceiptPath))
                    receipts.AddRange(
                        HomeAssistantJson.Read<HomeAssistantReceipt[]>(File.ReadAllBytes(ReceiptPath))
                    );
            }
            catch
            {
                config.Enabled = false;
                status.State = "Configuration needs repair";
                status.Result =
                    "Saved configuration or receipts could not be read. Reconfigure the bridge before enabling it.";
            }
        }

        public void Start()
        {
            LoadStored();
            worker = Task.Run((Action)ConnectLoop);
            control = Task.Run((Action)ControlLoop);
        }

        public HomeAssistantStatus Snapshot()
        {
            lock (gate)
            {
                status.Configuration = config.Redacted();
                status.HasPassword = !String.IsNullOrEmpty(config.Password);
                status.ShutdownPending = shutdownUntil > HomeAssistantCommandGuard.UnixNow;
                return HomeAssistantJson.Read<HomeAssistantStatus>(HomeAssistantJson.Write(status));
            }
        }

        public void Configure(HomeAssistantConfiguration next, bool replacePassword)
        {
            if (next == null)
                throw new InvalidDataException("Missing configuration.");
            lock (gate)
            {
                if (!replacePassword)
                    next.Password = config.Password;
                string invalid = next.Validate();
                if (invalid != null)
                    throw new InvalidDataException(invalid);
                Atomic(
                    ConfigPath,
                    ProtectedData.Protect(
                        HomeAssistantJson.Write(next),
                        null,
                        DataProtectionScope.LocalMachine
                    )
                );
                config = next;
                generation++;
                status.Result = "Settings saved";
                status.State = next.Enabled ? "Connecting" : "Disabled";
                status.Connected = false;
                if (mqtt != null)
                    mqtt.Dispose();
            }
            changed.Set();
        }

        static void Atomic(string path, byte[] data)
        {
            if (data.Length > 16384)
                throw new IOException("Configuration is too large.");
            string temp = path + ".new";
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(data, 0, data.Length);
                file.Flush(true);
            }
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        void ConnectLoop()
        {
            int delay = 1;
            while (!stop.IsCancellationRequested)
            {
                HomeAssistantConfiguration current;
                int version;
                lock (gate)
                {
                    current = config;
                    version = generation;
                    status.Connected = false;
                    if (!current.Enabled && status.State != "Configuration needs repair")
                        status.State = "Disabled";
                }
                if (!current.Enabled)
                {
                    WaitHandle.WaitAny(new[] { stop.Token.WaitHandle, changed });
                    continue;
                }
                try
                {
                    using (var client = new HomeAssistantMqtt())
                    {
                        lock (gate)
                            mqtt = client;
                        client.Message = (topic, payload, retained) =>
                        {
                            if (topic == baseTopic + "/command")
                                Receive(payload, retained);
                            else if (
                                topic == "homeassistant/status"
                                && Encoding.UTF8.GetString(payload) == "online"
                            )
                                PublishDiscovery(client);
                        };
                        client.Connect(
                            current,
                            "ember-" + baseTopic.Substring(9),
                            baseTopic + "/availability",
                            baseTopic + "/command"
                        );
                        lock (gate)
                        {
                            if (generation != version)
                                continue;
                            status.Connected = true;
                            status.State = "Connected";
                        }
                        PublishDiscovery(client);
                        PublishState();
                        delay = 1;
                        client.Receive(stop.Token);
                    }
                }
                catch
                {
                    lock (gate)
                    {
                        status.Connected = false;
                        if (generation == version)
                            status.State = "Broker unavailable · retrying";
                    }
                }
                finally
                {
                    lock (gate)
                        mqtt = null;
                }
                if (stop.IsCancellationRequested)
                    break;
                lock (gate)
                {
                    if (generation != version)
                        continue;
                }
                WaitHandle.WaitAny(new[] { stop.Token.WaitHandle, changed }, delay * 1000);
                delay = Math.Min(30, delay * 2);
            }
        }

        void PublishDiscovery(HomeAssistantMqtt client)
        {
            string id = baseTopic.Substring(9);
            string escaped = Escape(Environment.MachineName);
            client.Publish(
                "homeassistant/sensor/emberrgb_" + id + "/control/config",
                "{\"name\":\"PC control\",\"unique_id\":\"emberrgb_"
                    + id
                    + "_control\",\"state_topic\":\""
                    + baseTopic
                    + "/state\",\"value_template\":\"{{ value_json.state }}\",\"json_attributes_topic\":\""
                    + baseTopic
                    + "/state\",\"availability_topic\":\""
                    + baseTopic
                    + "/availability\",\"device\":{\"identifiers\":[\"emberrgb_"
                    + id
                    + "\"],\"name\":\""
                    + escaped
                    + " · EmberRGB\",\"manufacturer\":\"EmberRGB\"}}",
                true
            );
        }

        static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
        }

        void PublishState()
        {
            try
            {
                HomeAssistantMqtt client;
                HomeAssistantPublicState state;
                lock (gate)
                {
                    client = mqtt;
                    status.ShutdownPending = shutdownUntil > HomeAssistantCommandGuard.UnixNow;
                    state = new HomeAssistantPublicState
                    {
                        State = status.ShutdownPending ? "Shutdown pending" : status.State,
                        Result = status.Result,
                        RequestId = status.LastRequestId,
                        RustDesk = status.RustDesk,
                    };
                }
                if (client != null)
                    client.Publish(
                        baseTopic + "/state",
                        Encoding.UTF8.GetString(HomeAssistantJson.Write(state)),
                        true
                    );
            }
            catch { }
        }

        internal void Receive(byte[] payload, bool retained)
        {
            lock (actionGate)
            {
                HomeAssistantCommand command;
                try
                {
                    command = HomeAssistantJson.Read<HomeAssistantCommand>(payload);
                }
                catch
                {
                    return;
                }
                long now = HomeAssistantCommandGuard.UnixNow;
                string reason;
                if (!guard.Accept(command, retained, now, out reason))
                {
                    Result(command == null ? null : command.Id, reason);
                    return;
                }
                lock (gate)
                {
                    receipts.RemoveAll(r => r.Until < now);
                    if (receipts.Exists(r => r.Id == command.Id))
                    {
                        status.Result = "Duplicate command";
                        return;
                    }
                    if (receipts.Count >= 1024)
                    {
                        status.Result = "Command rate limit reached";
                        return;
                    }
                    receipts.Add(new HomeAssistantReceipt { Id = command.Id, Until = now + 120 });
                    try
                    {
                        Atomic(ReceiptPath, HomeAssistantJson.Write(receipts.ToArray()));
                    }
                    catch
                    {
                        status.Result = "Command refused: could not persist its receipt";
                        return;
                    }
                }
                try
                {
                    HomeAssistantConfiguration current;
                    lock (gate)
                        current = config;
                    if (!current.Enabled)
                        throw new InvalidOperationException("Bridge is disabled.");
                    if (command.Action == "shutdown")
                    {
                        if (!current.AllowShutdown)
                            throw new InvalidOperationException("Shutdown is not enabled in EmberRGB.");
                        lock (gate)
                        {
                            if (shutdownUntil > now)
                                throw new InvalidOperationException("A shutdown is already pending.");
                        }
                        actions.Shutdown();
                        lock (gate)
                        {
                            shutdownUntil = now + 30;
                            status.ShutdownPending = true;
                            if (shutdownNotice != null)
                                shutdownNotice.Dispose();
                            shutdownNotice = new Timer(
                                o =>
                                {
                                    lock (gate)
                                    {
                                        if (
                                            shutdownUntil != 0
                                            && shutdownUntil <= HomeAssistantCommandGuard.UnixNow
                                        )
                                            status.Result =
                                                "Windows shutdown was requested; completion is not confirmed.";
                                    }
                                    PublishState();
                                },
                                null,
                                31000,
                                Timeout.Infinite
                            );
                        }
                        Result(
                            command.Id,
                            "Graceful shutdown requested; cancel within 30 seconds in EmberRGB."
                        );
                    }
                    else if (command.Action == "cancel_shutdown")
                    {
                        CancelShutdown();
                        Result(command.Id, "Shutdown cancelled");
                    }
                    else
                    {
                        if (!current.AllowRustDesk)
                            throw new InvalidOperationException(
                                "RustDesk control is not enabled in EmberRGB."
                            );
                        string result = actions.PrepareRustDesk();
                        lock (gate)
                            status.RustDesk = actions.RustDeskStatus();
                        Result(command.Id, result);
                    }
                }
                catch (Exception ex)
                {
                    Result(
                        command.Id,
                        ex is InvalidOperationException
                            ? ex.Message
                            : "Windows did not complete the requested action."
                    );
                }
            }
        }

        void Result(string id, string result)
        {
            lock (gate)
            {
                status.LastRequestId =
                    id != null
                    && System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]{16,80}\z")
                        ? id
                        : "";
                status.Result = (result ?? "Command rejected");
                if (status.Result.Length > 512)
                    status.Result = status.Result.Substring(0, 512);
            }
            PublishState();
        }

        public void CancelShutdown()
        {
            lock (actionGate)
            {
                lock (gate)
                {
                    if (shutdownUntil <= HomeAssistantCommandGuard.UnixNow)
                        throw new InvalidOperationException("No EmberRGB shutdown is awaiting cancellation.");
                }
                actions.CancelShutdown();
                lock (gate)
                {
                    shutdownUntil = 0;
                    status.ShutdownPending = false;
                    status.Result = "Shutdown cancelled";
                }
                PublishState();
            }
        }

        PipeSecurity ControlAcl()
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Deny
                )
            );
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(owner),
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow
                )
            );
            acl.AddAccessRule(
                new PipeAccessRule(
                    WindowsIdentity.GetCurrent().User,
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow
                )
            );
            return acl;
        }

        void ControlLoop()
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using (
                        var server = new NamedPipeServerStream(
                            HomeAssistantSetup.PipeName,
                            PipeDirection.InOut,
                            1,
                            PipeTransmissionMode.Byte,
                            PipeOptions.Asynchronous,
                            2048,
                            2048,
                            ControlAcl()
                        )
                    )
                    {
                        lock (gate)
                            pipe = server;
                        var connection = server.WaitForConnectionAsync();
                        connection.Wait(stop.Token);
                        using (var timeout = new Timer(o => server.Dispose(), null, 4500, Timeout.Infinite))
                        {
                            string caller = null;
                            server.RunAsClient(() => caller = WindowsIdentity.GetCurrent().User.Value);
                            if (caller != owner)
                                continue;
                            using (var reader = new BinaryReader(server, Encoding.UTF8, true))
                            using (var writer = new BinaryWriter(server, Encoding.UTF8, true))
                            {
                                int count = reader.ReadInt32();
                                if (count < 1 || count > 8192)
                                    continue;
                                byte[] bytes = reader.ReadBytes(count);
                                if (bytes.Length != count)
                                    continue;
                                var request = HomeAssistantJson.Read<HomeAssistantPipeRequest>(bytes);
                                bool succeeded = true;
                                try
                                {
                                    if (request.Operation == "configure")
                                        Configure(request.Configuration, request.ReplacePassword);
                                    else if (request.Operation == "cancel_shutdown")
                                        CancelShutdown();
                                    else if (request.Operation == "status")
                                    {
                                        string remote = actions.RustDeskStatus();
                                        lock (gate)
                                            status.RustDesk = remote;
                                    }
                                    else
                                        throw new InvalidOperationException("Unknown request.");
                                }
                                catch (Exception ex)
                                {
                                    succeeded = false;
                                    lock (gate)
                                        status.Result =
                                            ex is InvalidDataException || ex is InvalidOperationException
                                                ? ex.Message
                                                : "The helper could not complete this request.";
                                }
                                var response = Snapshot();
                                response.RequestSucceeded = succeeded;
                                bytes = HomeAssistantJson.Write(response);
                                writer.Write(bytes.Length);
                                writer.Write(bytes);
                                writer.Flush();
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    if (!stop.IsCancellationRequested)
                        stop.Token.WaitHandle.WaitOne(500);
                }
                finally
                {
                    lock (gate)
                        pipe = null;
                }
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            changed.Set();
            lock (gate)
            {
                if (shutdownNotice != null)
                    shutdownNotice.Dispose();
                if (mqtt != null)
                {
                    try
                    {
                        mqtt.Publish(baseTopic + "/availability", "offline", true);
                    }
                    catch { }
                    mqtt.Dispose();
                }
                if (pipe != null)
                    pipe.Dispose();
            }
            try
            {
                Task.WaitAll(new[] { worker, control }, 5000);
            }
            catch { }
            changed.Dispose();
            stop.Dispose();
        }
    }
}
