using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EmberRGB;

public static class HomeAssistantTests
{
    static int count;

    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        count++;
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--resource-broker")
            {
                ServeResourceFixture(args[1]);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--configure-resource-broker")
            {
                ConfigureResourceFixture(Int32.Parse(args[1]));
                return 0;
            }
            if (args.Length == 1 && args[0] == "--check-resource-broker")
            {
                CheckResourceFixture();
                return 0;
            }
            if (args.Length != 0)
                return 2;
            long now = 1700000000;
            var guard = new HomeAssistantCommandGuard();
            string reason;
            Func<string, HomeAssistantCommand> command = id => new HomeAssistantCommand
            {
                Id = id,
                Action = "shutdown",
                IssuedAt = now,
                ExpiresAt = now + 30,
            };
            Check(guard.Accept(command("unique_request_00001"), false, now, out reason), "fresh command");
            Check(
                !guard.Accept(command("unique_request_00001"), false, now, out reason),
                "duplicate rejected"
            );
            Check(!guard.Accept(command("unique_request_00002"), true, now, out reason), "retained rejected");
            var old = command("unique_request_00003");
            old.IssuedAt = now - 61;
            old.ExpiresAt = now + 1;
            Check(!guard.Accept(old, false, now, out reason), "stale rejected");
            var future = command("unique_request_00004");
            future.IssuedAt = now + 6;
            Check(!guard.Accept(future, false, now, out reason), "future rejected");
            var expired = command("unique_request_00005");
            expired.ExpiresAt = now;
            Check(!guard.Accept(expired, false, now, out reason), "expired rejected");
            var longlife = command("unique_request_00006");
            longlife.ExpiresAt = now + 61;
            Check(!guard.Accept(longlife, false, now, out reason), "unbounded command rejected");
            var unknown = command("unique_request_00007");
            unknown.Action = "powershell";
            Check(!guard.Accept(unknown, false, now, out reason), "arbitrary commands rejected");
            var malformed = command("bad;command");
            Check(!guard.Accept(malformed, false, now, out reason), "bad id rejected");
            Check(!guard.Accept(null, false, now, out reason), "null rejected");
            var remote = command("unique_request_00008");
            remote.Action = "prepare_remote_access";
            Check(guard.Accept(remote, false, now, out reason), "fixed RustDesk action accepted");
            var config = new HomeAssistantConfiguration
            {
                Enabled = true,
                Host = "mqtt.example.test",
                Password = "never-export-this",
                Username = "pc",
                AllowRustDesk = true,
            };
            Check(config.Validate() == null, "valid broker");
            Check(config.Redacted().Password == "", "redacted password");
            Check(
                Encoding
                    .UTF8.GetString(HomeAssistantJson.Write(config.Redacted()))
                    .IndexOf("never-export-this", StringComparison.Ordinal) < 0,
                "no password in status"
            );
            config.Host = "https://broker/";
            Check(config.Validate() != null, "URL rejected");
            config.Host = "127.0.0.1";
            config.Port = 0;
            Check(config.Validate() != null, "port validated");
            config.Enabled = false;
            Check(config.Validate() == null, "disabled no config required");
            bool rejected = false;
            try
            {
                HomeAssistantJson.Read<HomeAssistantCommand>(new byte[16385]);
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            Check(rejected, "bounded parser");
            var value = command("unique_request_00009");
            Check(
                HomeAssistantJson.Read<HomeAssistantCommand>(HomeAssistantJson.Write(value)).Id == value.Id,
                "command round trip"
            );
            string topic = HomeAssistantBridge.TopicFor("S-1-5-21-1-2-3-1001");
            Check(
                System.Text.RegularExpressions.Regex.IsMatch(topic, @"\Aemberrgb/[0-9a-f]{16}\z"),
                "safe stable topic"
            );
            Check(HomeAssistantBridge.TopicFor("S-1-5-21-1-2-3-1001") == topic, "stable topic");
            Check(
                HomeAssistantSetup.ServiceSid.Value
                    == "S-1-5-80-607279343-1670164174-635938129-3978810995-2449874198",
                "virtual service SID matches Windows sc showsid"
            );
            ActionChecks();
            WireChecks();
            Console.WriteLine(
                "PASS Home Assistant: "
                    + count
                    + " checks. Loopback broker and fake actions only; no real service or shutdown writes."
            );
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    sealed class FakeActions : IHomeAssistantActions
    {
        public int Started,
            Stopped,
            Shutdowns;

        public string RustDeskStatus()
        {
            return "Fake service running";
        }

        public string PrepareRustDesk()
        {
            Started++;
            return "Fake service ready";
        }

        public void Shutdown()
        {
            Shutdowns++;
        }

        public void CancelShutdown()
        {
            Stopped++;
        }
    }

    static byte[] CurrentCommand(string id, string action)
    {
        long now = HomeAssistantCommandGuard.UnixNow;
        return HomeAssistantJson.Write(
            new HomeAssistantCommand
            {
                Id = id,
                Action = action,
                IssuedAt = now,
                ExpiresAt = now + 30,
            }
        );
    }

    static void ActionChecks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "EmberRGB.HA.Tests." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var fake = new FakeActions();
        try
        {
            using (var bridge = new HomeAssistantBridge("S-1-5-21-1-2-3-1001", fake, folder))
            {
                bridge.Configure(
                    new HomeAssistantConfiguration
                    {
                        Enabled = true,
                        Host = "127.0.0.1",
                        Username = "test-user",
                        Password = "test-only-secret",
                    },
                    true
                );
                bridge.Receive(CurrentCommand("permission_test_00001", "prepare_remote_access"), false);
                Check(fake.Started == 0, "RustDesk disabled permission respected");
                bridge.Receive(CurrentCommand("permission_test_00002", "shutdown"), false);
                Check(fake.Shutdowns == 0, "shutdown disabled permission respected");
                (
                    (HomeAssistantStatus)
                        typeof(HomeAssistantBridge)
                            .GetField(
                                "status",
                                System.Reflection.BindingFlags.NonPublic
                                    | System.Reflection.BindingFlags.Instance
                            )
                            .GetValue(bridge)
                ).Connected = true;
                bridge.Configure(
                    new HomeAssistantConfiguration
                    {
                        Enabled = true,
                        Host = "127.0.0.1",
                        Username = "test-user",
                        AllowRustDesk = true,
                        AllowShutdown = true,
                    },
                    false
                );
                Check(
                    !bridge.Snapshot().Connected,
                    "configure clears stale broker connection before reconnect"
                );
                bridge.Receive(CurrentCommand("permitted_remote_00001", "prepare_remote_access"), true);
                Check(fake.Started == 0, "retained action never executed");
                byte[] remote = CurrentCommand("permitted_remote_00002", "prepare_remote_access");
                bridge.Receive(remote, false);
                bridge.Receive(remote, false);
                Check(fake.Started == 1, "one RustDesk action per request");
                bridge.Receive(CurrentCommand("permitted_shutdown_00001", "shutdown"), false);
                Check(
                    fake.Shutdowns == 1 && bridge.Snapshot().ShutdownPending,
                    "graceful shutdown enters cancellable state"
                );
                bridge.CancelShutdown();
                Check(
                    fake.Stopped == 1 && !bridge.Snapshot().ShutdownPending,
                    "local cancellation delegates once"
                );
                bridge.Receive(
                    HomeAssistantJson.Write(
                        new HomeAssistantCommand
                        {
                            Id = new string('x', 15000),
                            Action = "shutdown",
                            IssuedAt = HomeAssistantCommandGuard.UnixNow,
                            ExpiresAt = HomeAssistantCommandGuard.UnixNow + 30,
                        }
                    ),
                    false
                );
                Check(
                    bridge.Snapshot().LastRequestId.Length <= 80,
                    "untrusted request id cannot poison status"
                );
                Check(
                    !Encoding
                        .UTF8.GetString(HomeAssistantJson.Write(bridge.Snapshot()))
                        .Contains("test-only-secret"),
                    "snapshot never returns credential"
                );
                Check(
                    !Encoding
                        .UTF8.GetString(File.ReadAllBytes(Path.Combine(folder, "configuration.dpapi")))
                        .Contains("test-only-secret"),
                    "stored credentials encrypted"
                );
            }
            using (var restarted = new HomeAssistantBridge("S-1-5-21-1-2-3-1001", fake, folder))
            {
                restarted.LoadStored();
                restarted.Receive(CurrentCommand("permitted_remote_00002", "prepare_remote_access"), false);
                Check(fake.Started == 1, "receipt survives bridge restart");
            }
        }
        finally
        {
            foreach (string file in Directory.GetFiles(folder))
                File.Delete(file);
            Directory.Delete(folder);
        }
    }

    static byte[] ReadPacket(Stream stream, out byte type)
    {
        int first = stream.ReadByte();
        if (first < 0)
            throw new EndOfStreamException();
        type = (byte)first;
        int count = 0,
            multiple = 1;
        for (int digit = 0; digit < 4; digit++)
        {
            int next = stream.ReadByte();
            if (next < 0)
                throw new EndOfStreamException();
            count += (next & 127) * multiple;
            if ((next & 128) == 0)
            {
                if (count > 16384)
                    throw new IOException("Fixture packet is too large.");
                var result = new byte[count];
                int read = 0;
                while (read < count)
                {
                    int got = stream.Read(result, read, count - read);
                    if (got == 0)
                        throw new EndOfStreamException();
                    read += got;
                }
                return result;
            }
            multiple *= 128;
        }
        throw new IOException();
    }

    static void SendPacket(Stream stream, byte type, byte[] packet)
    {
        stream.WriteByte(type);
        int count = packet.Length;
        do
        {
            byte next = (byte)(count % 128);
            count /= 128;
            if (count != 0)
                next |= 128;
            stream.WriteByte(next);
        } while (count != 0);
        stream.Write(packet, 0, packet.Length);
        stream.Flush();
    }

    static byte[] PublishBody(string topic, string payload, ushort id)
    {
        byte[] name = Encoding.UTF8.GetBytes(topic),
            value = Encoding.UTF8.GetBytes(payload);
        using (var stream = new MemoryStream())
        {
            stream.WriteByte((byte)(name.Length >> 8));
            stream.WriteByte((byte)name.Length);
            stream.Write(name, 0, name.Length);
            stream.WriteByte((byte)(id >> 8));
            stream.WriteByte((byte)id);
            stream.Write(value, 0, value.Length);
            return stream.ToArray();
        }
    }

    // The measurement peer behaves like a remote broker using loopback only. It
    // acknowledges setup and idle keepalives and never publishes a command.
    static void ServeResourceFixture(string portFile)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            File.WriteAllText(
                portFile,
                ((IPEndPoint)listener.LocalEndpoint).Port.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                )
            );
            using (var socket = listener.AcceptTcpClient())
            using (var stream = socket.GetStream())
            {
                socket.ReceiveTimeout = 90000;
                socket.SendTimeout = 10000;
                byte type;
                ReadPacket(stream, out type);
                Check(type == 0x10, "expected CONNECT");
                SendPacket(stream, 0x20, new byte[] { 0, 0 });
                ReadPacket(stream, out type);
                Check(type == 0x82, "expected SUBSCRIBE");
                SendPacket(stream, 0x90, new byte[] { 0, 1, 1, 0 });
                while (true)
                {
                    try
                    {
                        ReadPacket(stream, out type);
                    }
                    catch (EndOfStreamException)
                    {
                        return;
                    }
                    if (type == 0xc0)
                        SendPacket(stream, 0xd0, new byte[0]);
                    else if (type == 0xe0)
                        return;
                    else
                        Check(type == 0x30 || type == 0x31, "unexpected fixture packet");
                }
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    static void RequireRunner()
    {
        if (
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted"
            || Environment.GetEnvironmentVariable("RUNNER_OS") != "Windows"
        )
            throw new InvalidOperationException("Requires a disposable hosted Windows runner.");
    }

    static void ConfigureResourceFixture(int port)
    {
        RequireRunner();
        if (port < 1 || port > 65535)
            throw new ArgumentOutOfRangeException("port");
        var config = new HomeAssistantConfiguration
        {
            Host = "127.0.0.1",
            Port = port,
            Enabled = true,
            Tls = false,
            AllowShutdown = false,
            AllowRustDesk = false,
        };
        var result = HomeAssistantSetup.Call(
            new HomeAssistantPipeRequest
            {
                Operation = "configure",
                Configuration = config,
                ReplacePassword = true,
            }
        );
        Check(result.RequestSucceeded, "loopback fixture configuration failed");
    }

    static void CheckResourceFixture()
    {
        RequireRunner();
        var result = HomeAssistantSetup.Call(new HomeAssistantPipeRequest { Operation = "status" });
        var config = result.Configuration;
        Check(
            result.RequestSucceeded
                && result.Connected
                && config != null
                && config.Enabled
                && config.Host == "127.0.0.1"
                && !config.AllowShutdown
                && !config.AllowRustDesk
                && !result.ShutdownPending,
            "resource fixture is disconnected or allows an action"
        );
    }

    static void WireChecks()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = new ManualResetEventSlim();
        bool retained = false;
        string message = null;
        var peer = Task.Run(() =>
        {
            using (var socket = listener.AcceptTcpClient())
            {
                socket.ReceiveTimeout = 5000;
                socket.SendTimeout = 5000;
                using (var stream = socket.GetStream())
                {
                    byte type;
                    byte[] packet = ReadPacket(stream, out type);
                    Check(
                        type == 0x10 && packet[7] == 0xE6,
                        "CONNECT clean session and retained offline will"
                    );
                    string text = Encoding.UTF8.GetString(packet);
                    Check(
                        text.Contains("test-user")
                            && text.Contains("test-password")
                            && text.Contains("offline"),
                        "CONNECT credentials and will payload"
                    );
                    SendPacket(stream, 0x20, new byte[] { 0, 0 });
                    packet = ReadPacket(stream, out type);
                    Check(
                        type == 0x82
                            && Encoding.UTF8.GetString(packet).Contains("homeassistant/status")
                            && Encoding.UTF8.GetString(packet).Contains("test/command"),
                        "commands and HA birth subscribed"
                    );
                    SendPacket(stream, 0x33, PublishBody("test/command", "retained before SUBACK", 17));
                    packet = ReadPacket(stream, out type);
                    Check(
                        type == 0x40 && packet.SequenceEqual(new byte[] { 0, 17 }),
                        "retained pre-SUBACK publish acknowledged"
                    );
                    SendPacket(stream, 0x90, new byte[] { 0, 1, 1, 0 });
                    packet = ReadPacket(stream, out type);
                    Check(
                        type == 0x31 && Encoding.UTF8.GetString(packet).Contains("online"),
                        "online availability retained"
                    );
                    SendPacket(stream, 0x32, PublishBody("test/command", "fresh", 18));
                    packet = ReadPacket(stream, out type);
                    Check(
                        type == 0x40 && packet.SequenceEqual(new byte[] { 0, 18 }),
                        "QoS1 fresh publish acknowledged"
                    );
                    stream.Write(new byte[] { 0x30, 0x81, 0x80, 0x01 }, 0, 4);
                    stream.Flush();
                    Thread.Sleep(100);
                }
            }
        });
        try
        {
            using (var client = new HomeAssistantMqtt())
            {
                int messages = 0;
                client.Message = (topic, payload, isRetained) =>
                {
                    messages++;
                    if (messages == 1)
                        retained = isRetained;
                    else
                    {
                        message = Encoding.UTF8.GetString(payload);
                        received.Set();
                    }
                };
                client.Connect(
                    new HomeAssistantConfiguration
                    {
                        Enabled = true,
                        Host = "127.0.0.1",
                        Port = port,
                        Tls = false,
                        Username = "test-user",
                        Password = "test-password",
                    },
                    "test-client",
                    "test/availability",
                    "test/command"
                );
                bool bounded = false;
                try
                {
                    client.Receive(CancellationToken.None);
                }
                catch (IOException)
                {
                    bounded = true;
                }
                Check(
                    received.IsSet && message == "fresh" && retained,
                    "retained flag preserved and fresh delivery received"
                );
                Check(bounded, "oversized MQTT packet rejected before allocation");
            }
            Check(peer.Wait(6000), "loopback broker completed");
            if (peer.IsFaulted)
                throw peer.Exception;
        }
        finally
        {
            listener.Stop();
            received.Dispose();
        }
        LivenessCheck();
    }

    static void LivenessCheck()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var peer = Task.Run(() =>
        {
            using (var socket = listener.AcceptTcpClient())
            {
                socket.ReceiveTimeout = 5000;
                using (var stream = socket.GetStream())
                {
                    byte type;
                    ReadPacket(stream, out type);
                    SendPacket(stream, 0x20, new byte[] { 0, 0 });
                    ReadPacket(stream, out type);
                    SendPacket(stream, 0x90, new byte[] { 0, 1, 1, 0 });
                    ReadPacket(stream, out type);
                    return stream.ReadByte();
                }
            }
        });
        try
        {
            using (var client = new HomeAssistantMqtt())
            {
                client.Connect(
                    new HomeAssistantConfiguration
                    {
                        Enabled = true,
                        Host = "127.0.0.1",
                        Port = port,
                        Tls = false,
                    },
                    "test-client",
                    "test/availability",
                    "test/command"
                );
                var receive = Task.Run(() =>
                {
                    try
                    {
                        client.Receive(CancellationToken.None);
                    }
                    catch (Exception)
                    {
                        return true;
                    }
                    return false;
                });
                typeof(HomeAssistantMqtt)
                    .GetField(
                        "lastPacket",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                    )
                    .SetValue(
                        client,
                        System.Diagnostics.Stopwatch.GetTimestamp()
                            - 61L * System.Diagnostics.Stopwatch.Frequency
                    );
                (
                    (Timer)
                        typeof(HomeAssistantMqtt)
                            .GetField(
                                "keepalive",
                                System.Reflection.BindingFlags.NonPublic
                                    | System.Reflection.BindingFlags.Instance
                            )
                            .GetValue(client)
                ).Change(0, Timeout.Infinite);
                Check(
                    receive.Wait(5000) && receive.Result,
                    "unresponsive broker closes read and permits reconnect"
                );
                Check(peer.Wait(5000) && peer.Result == -1, "liveness watchdog closes blackholed connection");
            }
        }
        finally
        {
            listener.Stop();
        }
    }
}
