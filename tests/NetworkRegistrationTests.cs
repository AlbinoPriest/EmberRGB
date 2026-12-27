using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using EmberRGB;

static class NetworkRegistrationTests
{
    static void Check(bool good, string message)
    {
        if (!good)
            throw new Exception(message);
    }

    static int Peer(int port)
    {
        using (var client = new TcpClient(AddressFamily.InterNetwork))
        {
            client.Connect(IPAddress.Loopback, port);
            client.NoDelay = true;
            var stream = client.GetStream();
            var block = new byte[65536];
            var ack = new byte[1024];
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 10)
            {
                stream.Write(block, 0, block.Length);
                ReadBlock(stream, ack);
                Thread.Sleep(15);
            }
        }
        return 0;
    }

    static void CheckRegistrationRollback()
    {
        string folder = Path.Combine(
            Path.GetTempPath(),
            "EmberRGB.Network.Test." + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(folder);
        try
        {
            string stage = Path.Combine(folder, "stage"),
                target = Path.Combine(folder, "helper");
            Action fail = () =>
            {
                throw new IOException("Fixture registration failure");
            };
            File.WriteAllText(stage, "new");
            try
            {
                NetworkRegistration.PublishWithRegistration(stage, target, fail, () => false);
            }
            catch (IOException) { }
            Check(!File.Exists(target), "Failed first registration retained an unused helper");
            File.WriteAllText(target, "previous");
            File.WriteAllText(stage, "new");
            try
            {
                NetworkRegistration.PublishWithRegistration(stage, target, fail, () => true);
            }
            catch (IOException) { }
            Check(File.ReadAllText(target) == "previous", "Failed upgrade replaced the prior shared helper");
            File.Delete(target);
            File.WriteAllText(stage, "new");
            try
            {
                NetworkRegistration.PublishWithRegistration(stage, target, fail, () => true);
            }
            catch (IOException) { }
            Check(
                File.ReadAllText(target) == "new",
                "Failed registration deleted a helper still used by another account"
            );
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    static void ReadBlock(Stream stream, byte[] block)
    {
        int total = 0;
        while (total < block.Length)
        {
            int count = stream.Read(block, total, block.Length - total);
            if (count == 0)
                throw new EndOfStreamException();
            total += count;
        }
    }

    static int RequestApproval(string folder, string action)
    {
        string file = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            action == "install" ? "EmberRGB.Network.exe" : "Lifecycle.exe"
        );
        // The elevated runner supplies UAC consent for this disposable profile.
        // The two endpoints still run the real protected SID/PID handshake.
        return NetworkRegistration.Approve(
            file,
            action,
            (image, args) =>
            {
                string path = Path.Combine(folder, action);
                File.WriteAllText(path + ".request.tmp", args.Split(' ')[3]);
                File.Move(path + ".request.tmp", path + ".request");
                string approval = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "approvals",
                    action + ".approved"
                );
                var deadline = Stopwatch.StartNew();
                while (!File.Exists(approval) && deadline.Elapsed.TotalSeconds < 35)
                    Thread.Sleep(100);
                return Int32.Parse(File.ReadAllText(approval));
            }
        );
    }

    static int AccountTraffic(string folder, int foreignPid)
    {
        using (var log = new StreamWriter(Path.Combine(folder, "traffic.log")) { AutoFlush = true })
        {
            bool registered = false;
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                Check(
                    !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator),
                    "Fixture must run as a true standard account"
                );
                Check(!NetworkRegistration.IsReady(), "Account unexpectedly already has a demand task");
                Check(RequestApproval(folder, "install") == 0, "Alternate-administrator setup failed");
                registered = true;
                Check(NetworkRegistration.AccountBroker, "LocalService registration failed validation");
                using (var network = new ProcessNetworkClient())
                {
                    network.Start(true).GetAwaiter().GetResult();
                    Check(network.AccountScoped, "Expected the SID-scoped collector");
                    network.SetActive(true);
                    int here = Process.GetCurrentProcess().Id;
                    for (int warm = 0; warm < 5 && !network.Ready; warm++)
                    {
                        network.Read(new[] { here });
                        if (!network.Connected)
                            break;
                        if (!network.Ready)
                            Thread.Sleep(1000);
                    }
                    Check(
                        network.Ready && network.Connected,
                        "ETW failed to produce a confirmed window: " + network.Status
                    );
                    log.WriteLine(
                        "Windows ETW StartTrace succeeded under the LocalService demand task; requesting application SID "
                            + identity.User.Value
                    );
                    var listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    try
                    {
                        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                        using (
                            var peer = Process.Start(
                                new ProcessStartInfo(
                                    Process.GetCurrentProcess().MainModule.FileName,
                                    "--loopback-peer " + port
                                )
                                {
                                    UseShellExecute = false,
                                    CreateNoWindow = true,
                                }
                            )
                        )
                        using (var connection = listener.AcceptTcpClient())
                        {
                            var initial = network.Read(new[] { here, peer.Id, foreignPid });
                            Check(
                                initial != null && !initial.ContainsKey(peer.Id),
                                "New PID leaked counters from its partial or recycled interval"
                            );
                            var transfer = Task.Run(() =>
                            {
                                var stream = connection.GetStream();
                                stream.ReadTimeout = 15000;
                                stream.WriteTimeout = 15000;
                                var data = new byte[65536];
                                var ack = new byte[1024];
                                try
                                {
                                    while (true)
                                    {
                                        ReadBlock(stream, data);
                                        stream.Write(ack, 0, ack.Length);
                                    }
                                }
                                catch (EndOfStreamException) { }
                            });
                            bool verified = false;
                            for (int i = 0; i < 8; i++)
                            {
                                Thread.Sleep(1000);
                                var rates = network.Read(new[] { here, peer.Id, foreignPid });
                                if (rates == null)
                                    continue;
                                Check(
                                    !rates.ContainsKey(foreignPid),
                                    "A foreign administrator process leaked into the standard-user response"
                                );
                                NetworkRate receiver,
                                    sender;
                                if (
                                    !rates.TryGetValue(here, out receiver)
                                    || !rates.TryGetValue(peer.Id, out sender)
                                )
                                    continue;
                                log.WriteLine(
                                    "receiver PID {0} up {1:F0}, down {2:F0} B/s; sender PID {3} up {4:F0}, down {5:F0} B/s",
                                    here,
                                    receiver.Upload,
                                    receiver.Download,
                                    peer.Id,
                                    sender.Upload,
                                    sender.Download
                                );
                                verified |=
                                    receiver.Download > receiver.Upload * 2
                                    && receiver.Upload > 0
                                    && sender.Upload > sender.Download * 2
                                    && sender.Download > 0;
                            }
                            Check(
                                transfer.Wait(15000) && peer.WaitForExit(5000) && peer.ExitCode == 0,
                                "Loopback workload failed"
                            );
                            Check(
                                verified,
                                "Expected independently attributed live TCP bytes for both owned PIDs: "
                                    + network.Status
                            );
                        }
                    }
                    finally
                    {
                        listener.Stop();
                    }
                    network.SetActive(false);
                    Thread.Sleep(500);
                    Check(!network.Ready && network.Connected, "Pause did not release active monitoring");
                }
                Thread.Sleep(1500);
                Check(NetworkRegistration.IsReady(), "Opt-in registration disappeared when the app closed");
            }
            catch (Exception error)
            {
                log.WriteLine(error);
                return 1;
            }
            finally
            {
                if (registered)
                {
                    int result = RequestApproval(folder, "remove");
                    log.WriteLine("Packaged lifecycle authorized removal result " + result);
                    if (result != 0 || NetworkRegistration.IsReady() || NetworkRegistration.PendingRemoval)
                        throw new IOException("Authorized cleanup failed");
                }
            }
            log.WriteLine(
                "PASS standard-account setup, on-demand ETW, distinct process rates, owner isolation, pause, persistent registration and cleanup"
            );
            return 0;
        }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--loopback-peer")
                return Peer(Int32.Parse(args[1]));
            if (args.Length == 3 && args[0] == "--account-traffic")
                return AccountTraffic(args[1], Int32.Parse(args[2]));
            CheckRegistrationRollback();
            var tracked = new System.Collections.Generic.Dictionary<int, long> { { 7, 100 } };
            Check(
                !NetworkRegistration.EventIsEligible(tracked, 7, 99)
                    && NetworkRegistration.EventIsEligible(tracked, 7, 100)
                    && !NetworkRegistration.EventIsEligible(tracked, 8, 150),
                "Delayed ETW packets for a prior PID generation or foreign PID must be dropped"
            );
            const string fixtureSid = "S-1-5-21-1-2-3-1001";
            var taskXml = new XmlDocument { XmlResolver = null };
            taskXml.LoadXml(NetworkRegistration.TaskXml(fixtureSid, true));
            var taskNs = new XmlNamespaceManager(taskXml.NameTable);
            taskNs.AddNamespace("t", taskXml.DocumentElement.NamespaceURI);
            var privileges = taskXml.SelectNodes("//t:Principal/t:RequiredPrivileges/t:Privilege", taskNs);
            Check(
                privileges.Count == 1 && privileges[0].InnerText == "SeImpersonatePrivilege",
                "Task Scheduler must retain only the requested client impersonation privilege for LocalService"
            );
            taskXml.LoadXml(NetworkRegistration.TaskXml(fixtureSid));
            Check(
                taskXml.SelectSingleNode("//t:RequiredPrivileges", taskNs) == null,
                "The interactive administrator task must keep its existing privileges"
            );
            if (args.Length == 1 && args[0] == "--portable")
            {
                Console.WriteLine(
                    "PASS PID generation timestamps, scope filtering, registration rollback and task privileges"
                );
                return 0;
            }
            string sid = NetworkRegistration.UserSid;
            var doc = new XmlDocument { XmlResolver = null };
            doc.LoadXml(NetworkRegistration.TaskXml(sid));
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", doc.DocumentElement.NamespaceURI);
            Check(
                doc.SelectNodes("//t:Actions/*", ns).Count == 1
                    && doc.SelectNodes("//t:Triggers/*", ns).Count == 0,
                "The task must have one fixed action and no boot/logon trigger"
            );
            Check(
                doc.SelectSingleNode("//t:Command", ns).InnerText == NetworkRegistration.HelperPath
                    && !NetworkRegistration.HelperPath.StartsWith(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                    ),
                "Elevated action must not point to user-writable LocalAppData"
            );
            Check(
                doc.SelectSingleNode("//t:Arguments", ns).InnerText == "--broker " + sid
                    && !doc.OuterXml.Contains("$(Arg"),
                "Task must not substitute caller-controlled arguments"
            );
            Check(
                doc.SelectSingleNode("//t:LogonType", ns).InnerText == "InteractiveToken"
                    && doc.SelectSingleNode("//t:UserId", ns).InnerText == sid,
                "Use the same interactive account without stored credentials"
            );
            var acl = new RawSecurityDescriptor(NetworkRegistration.TaskSecurity(sid));
            Check(acl.DiscretionaryAcl.Count == 3, "Unexpected task ACL");
            var user = (CommonAce)acl.DiscretionaryAcl[2];
            Check(
                user.SecurityIdentifier.Value == sid
                    && (user.AccessMask & 0x10000000) == 0
                    && (unchecked((uint)user.AccessMask) & 0xA0000000) == 0xA0000000,
                "User should have read/run, never task modification rights"
            );
            Check(
                NetworkRegistration.ValidPipe("EmberRGB.Network." + Guid.NewGuid().ToString("N")),
                "Valid random session name rejected"
            );
            foreach (
                string name in new[]
                {
                    null,
                    "",
                    "EmberRGB.Network.foo",
                    "EmberRGB.Network." + new string('a', 33),
                    "EmberRGB.Network." + new string('a', 32) + "\n",
                    "../EmberRGB.Network." + new string('a', 32),
                }
            )
                Check(!NetworkRegistration.ValidPipe(name), "Unbounded/invalid broker request accepted");
            Check(
                !NetworkRegistration.TrustedHelper((uint)Process.GetCurrentProcess().Id),
                "An arbitrary process must not pass the protected helper check"
            );
            Console.WriteLine(
                "PASS: fixed protected task action, no triggers/substitution/password, read/run-only user ACL, bounded session names and helper identity rejection."
            );
            if (args.Contains("--status"))
                Console.WriteLine("Automatic registration ready: " + NetworkRegistration.IsReady());
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
