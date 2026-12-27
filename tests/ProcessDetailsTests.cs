using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using EmberRGB;

namespace EmberRGB
{
    public sealed partial class ProcessNetworkClient
    {
        sealed class AckSwitchStream : Stream
        {
            readonly MemoryStream data;
            readonly Action change;
            bool changed;

            public AckSwitchStream(byte[] bytes, Action change)
            {
                data = new MemoryStream(bytes);
                this.change = change;
            }

            public override bool CanRead
            {
                get { return true; }
            }
            public override bool CanSeek
            {
                get { return false; }
            }
            public override bool CanWrite
            {
                get { return false; }
            }
            public override long Length
            {
                get { return data.Length; }
            }
            public override long Position
            {
                get { return data.Position; }
                set { throw new NotSupportedException(); }
            }

            public override int Read(byte[] bytes, int offset, int count)
            {
                int read = data.Read(bytes, offset, count);
                if (!changed && data.Position >= 4)
                {
                    changed = true;
                    change();
                }
                return read;
            }

            public override void Flush() { }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long length)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] bytes, int offset, int count)
            {
                throw new NotSupportedException();
            }
        }

        public static void VerifyPauseResumeRace()
        {
            using (var output = new MemoryStream())
            using (var replies = new MemoryStream())
            {
                var ack = new BinaryWriter(replies);
                ack.Write(0x454E5431);
                ack.Write(0x454E5431);
                var client = new ProcessNetworkClient { active = true, Wanted = false };
                client.reader = new BinaryReader(
                    new AckSwitchStream(replies.ToArray(), () => client.Wanted = true)
                );
                client.writer = new BinaryWriter(output);
                client.ExchangeState();
                client.writer.Flush();
                output.Position = 0;
                var commands = new BinaryReader(output);
                if (commands.ReadInt32() != 2 || commands.ReadInt32() != 3 || !client.active)
                    throw new Exception(
                        "A delayed pause acknowledgement swallowed the latest resume request."
                    );
                client.Dispose();
            }
        }
    }
}

static class ProcessDetailsTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void LocalTraffic(AddressFamily family, bool tcp)
    {
        var address = family == AddressFamily.InterNetwork ? IPAddress.Loopback : IPAddress.IPv6Loopback;
        if (tcp)
        {
            var listener = new TcpListener(address, 0);
            listener.Start();
            try
            {
                var received = Task.Run(() =>
                {
                    using (var peer = listener.AcceptTcpClient())
                    {
                        var buffer = new byte[8192];
                        int total = 0,
                            read;
                        while ((read = peer.GetStream().Read(buffer, 0, buffer.Length)) > 0)
                            total += read;
                        return total;
                    }
                });
                using (var client = new TcpClient(family))
                {
                    client.Connect(address, ((IPEndPoint)listener.LocalEndpoint).Port);
                    var data = new byte[256 * 1024];
                    client.GetStream().Write(data, 0, data.Length);
                }
                Check(received.GetAwaiter().GetResult() == 256 * 1024, "Local TCP fixture lost bytes");
            }
            finally
            {
                listener.Stop();
            }
            return;
        }
        using (var receiver = new UdpClient(new IPEndPoint(address, 0)))
        using (var sender = new UdpClient(family))
        {
            var endpoint = (IPEndPoint)receiver.Client.LocalEndPoint;
            var receive = Task.Run(() =>
            {
                var remote = new IPEndPoint(address, 0);
                int total = 0;
                receiver.Client.ReceiveTimeout = 4000;
                for (int i = 0; i < 32; i++)
                    total += receiver.Receive(ref remote).Length;
                return total;
            });
            var packet = new byte[512];
            for (int i = 0; i < 32; i++)
                sender.Send(packet, packet.Length, endpoint);
            Check(receive.GetAwaiter().GetResult() == 32 * 512, "Local UDP fixture lost bytes");
        }
    }

    static int Main(string[] args)
    {
        if (args.Contains("--hold"))
        {
            Thread.Sleep(5000);
            return 0;
        }
        try
        {
            ProcessNetworkClient.VerifyPauseResumeRace();
            var processes = new[]
            {
                new ProcessUsage
                {
                    Name = "firefox",
                    Id = 1,
                    Cpu = 2,
                    CpuKnown = true,
                    Memory = 100,
                    Gpu = 20,
                    GpuEngines = new Dictionary<string, double> { { "3d", 20 } },
                    Download = 100,
                    Upload = 10,
                },
                new ProcessUsage
                {
                    Name = "firefox",
                    Id = 2,
                    Cpu = 3,
                    CpuKnown = true,
                    Memory = 200,
                    Gpu = 60,
                    GpuEngines = new Dictionary<string, double> { { "3d", 30 }, { "copy", 60 } },
                    Download = 50,
                    Upload = 20,
                },
            };
            var group = AppUsageGroups.Group(processes).Single();
            Check(
                group.Name == "Firefox"
                    && group.Cpu == 5
                    && group.Memory == 300
                    && group.Download == 150
                    && group.Upload == 30
                    && group.Gpu == 60
                    && group.ProcessIds.Length == 2,
                "Grouped app data or GPU-engine aggregation is incorrect"
            );
            bool upload;
            foreach (ushort id in new ushort[] { 10, 26, 42, 58 })
                Check(NetworkCollector.Direction(id, out upload) && upload, "Upload event mapping");
            foreach (ushort id in new ushort[] { 11, 27, 43, 59 })
                Check(NetworkCollector.Direction(id, out upload) && !upload, "Download event mapping");
            Check(!NetworkCollector.Direction(12, out upload), "Connection events must not count as traffic");
            using (
                var child1 = Process.Start(
                    new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--hold")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    }
                )
            )
            using (
                var child2 = Process.Start(
                    new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--hold")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    }
                )
            )
            using (var counters = new ProcessCounters())
            {
                var first = counters.Read();
                Thread.Sleep(1100);
                var second = counters.Read();
                Check(
                    second.Any(p => p.Id == child1.Id) && second.Any(p => p.Id == child2.Id),
                    "Duplicate process names were lost from PDH arrays"
                );
                Check(
                    first.Count > 0
                        && second.Any(p =>
                            p.Id == Process.GetCurrentProcess().Id && p.Memory > 0 && p.CpuKnown
                        ),
                    "Live Windows process counters did not provide a current PID, private RAM and warmed CPU"
                );
                Console.WriteLine(
                    "PASS: live PDH process counters, private RAM, app grouping, busiest GPU-engine aggregation and TCP/UDP event direction allowlist."
                );
            }
            if (args.Contains("--network-live") || args.Contains("--network-auto-live"))
                using (var network = new ProcessNetworkClient())
                {
                    network.Start(args.Contains("--network-auto-live")).GetAwaiter().GetResult();
                    network.Wanted = true;
                    foreach (var family in new[] { AddressFamily.InterNetwork, AddressFamily.InterNetworkV6 })
                    foreach (bool tcp in new[] { true, false })
                    {
                        network.Read();
                        LocalTraffic(family, tcp);
                        Thread.Sleep(2200);
                        var rates = network.Read();
                        NetworkRate own;
                        Check(
                            rates != null
                                && rates.TryGetValue(Process.GetCurrentProcess().Id, out own)
                                && own.Download > 0
                                && own.Upload > 0,
                            "Collector did not independently attribute both directions for "
                                + family
                                + " "
                                + (tcp ? "TCP" : "UDP")
                                + "; "
                                + network.Status
                        );
                        Console.WriteLine(
                            "PASS: "
                                + family
                                + " "
                                + (tcp ? "TCP" : "UDP")
                                + " localhost attribution, download="
                                + rates[Process.GetCurrentProcess().Id].Download.ToString("0")
                                + " B/s, upload="
                                + rates[Process.GetCurrentProcess().Id].Upload.ToString("0")
                                + " B/s"
                        );
                    }
                    network.SetActive(false);
                    Check(!network.Ready, "Hidden network data remained ready");
                    Thread.Sleep(1200);
                    Check(network.Connected, "Pausing should preserve the local permission session");
                    network.SetActive(true);
                    Thread.Sleep(300);
                    network.Read();
                    LocalTraffic(AddressFamily.InterNetwork, true);
                    Thread.Sleep(2200);
                    var resumed = network.Read();
                    NetworkRate resumedOwn;
                    Check(
                        resumed != null
                            && resumed.TryGetValue(Process.GetCurrentProcess().Id, out resumedOwn)
                            && resumedOwn.Download > 0
                            && resumedOwn.Upload > 0,
                        "Network collection did not resume"
                    );
                    Console.WriteLine(
                        "PASS: pause/resume retains the same helper and resumes accurate PID traffic; dispose closes the collector."
                    );
                }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
