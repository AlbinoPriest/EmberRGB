using System;
using System.IO;
using EmberRGB;

class MouseTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void Reject(Action action, string message)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }
        catch (IOException)
        {
            return;
        }
        throw new Exception(message);
    }

    static byte[] Reply(byte[] request)
    {
        var b = (byte[])request.Clone();
        b[1] = 2;
        return b;
    }

    static int Main()
    {
        try
        {
            var dpi = RazerProtocol.Dpi(800, 1600);
            Check(
                dpi.Length == 91
                    && dpi[0] == 0
                    && dpi[2] == 0x1F
                    && dpi[6] == 7
                    && dpi[7] == 4
                    && dpi[8] == 5
                    && dpi[9] == 1
                    && dpi[10] == 3
                    && dpi[11] == 32
                    && dpi[12] == 6
                    && dpi[13] == 64,
                "Windows report prefix, storage, transaction and big-endian DPI"
            );
            Reject(() => RazerProtocol.Dpi(99, 800), "Low DPI rejected");
            Reject(() => RazerProtocol.Dpi(800, 35001), "High DPI rejected");
            Reject(() => RazerProtocol.Polling(250, 0), "Unexposed rate rejected");
            Reject(() => RazerProtocol.Polling(2000, 2), "Unknown storage rejected");
            Reject(() => RazerProtocol.Idle(59), "Short idle rejected");
            Reject(() => RazerProtocol.Idle(901), "Long idle rejected");
            foreach (int hz in RazerProtocol.PollingRates)
            {
                var p = RazerProtocol.Polling(hz, 1);
                Check(
                    p[7] == 0 && p[8] == 0x40 && p[9] == 1 && p[10] == 8000 / hz,
                    "Extended wireless polling divisor"
                );
            }
            foreach (MouseQuery q in Enum.GetValues(typeof(MouseQuery)))
            {
                var p = RazerProtocol.Query(q);
                Check((p[8] & 0x80) != 0, "Query is read-only");
                var reply = Reply(p);
                RazerProtocol.Response(p, reply);
                for (int i = 0; i < 91; i++)
                {
                    var shortReply = new byte[i];
                    Array.Copy(reply, shortReply, i);
                    Reject(() => RazerProtocol.Response(p, shortReply), "Every truncation rejected");
                }
                foreach (int offset in new[] { 0, 2, 3, 4, 5, 6, 7, 8, 89, 90 })
                {
                    var wrong = (byte[])reply.Clone();
                    wrong[offset] ^= 1;
                    Reject(
                        () => RazerProtocol.Response(p, wrong),
                        "Wrong identity/framing/checksum rejected"
                    );
                }
                foreach (byte status in new byte[] { 0, 1, 3, 4, 5 })
                {
                    var wrong = (byte[])reply.Clone();
                    wrong[1] = status;
                    Reject(() => RazerProtocol.Response(p, wrong), "Unconfirmed command rejected");
                }
            }
            var poll = RazerProtocol.Query(MouseQuery.Polling);
            var pollReply = Reply(poll);
            pollReply[10] = 4;
            pollReply[89] = RazerProtocol.Checksum(pollReply);
            Check(
                RazerProtocol.Response(poll, pollReply)[1] == 4,
                "Fixed polling argument area beyond declared byte retained"
            );
            int sends = 0,
                gets = 0,
                waits = 0;
            var read = RazerProtocol.Query(MouseQuery.Dpi);
            var clean = Reply(read);
            var corrupt = (byte[])clean.Clone();
            corrupt[89] ^= 0x24;
            RazerExchange.Run(
                read,
                b => sends++,
                () => ++gets == 1 ? corrupt : clean,
                ms =>
                {
                    Check(ms >= 60 && ms <= 180, "Bounded backoff");
                    waits++;
                }
            );
            Check(
                sends == 2 && gets == 2 && waits == 2,
                "Corrupt read is retried and still requires a valid checksum"
            );
            sends = gets = 0;
            Reject(
                () =>
                    RazerExchange.Run(
                        read,
                        b => sends++,
                        () =>
                        {
                            gets++;
                            return corrupt;
                        },
                        ms => { }
                    ),
                "Persistent corruption rejected"
            );
            Check(sends == 3 && gets == 3, "Read retry budget enforced");
            sends = gets = 0;
            var write = RazerProtocol.Dpi(800, 800);
            var writeReply = Reply(write);
            var badAck = (byte[])writeReply.Clone();
            badAck[89] ^= 1;
            RazerExchange.Run(write, b => sends++, () => ++gets == 1 ? badAck : writeReply, ms => { });
            Check(sends == 1 && gets == 2, "Setting write is never resent for a corrupt acknowledgement");
            sends = gets = 0;
            Reject(
                () =>
                    RazerExchange.Run(
                        write,
                        b => sends++,
                        () =>
                        {
                            gets++;
                            return badAck;
                        },
                        ms => { }
                    ),
                "Unconfirmed write rejected"
            );
            Check(sends == 1 && gets == 3, "Write acknowledgement budget enforced with one SET");
            sends = gets = 0;
            var unsupported = Reply(read);
            unsupported[1] = 5;
            Reject(
                () =>
                    RazerExchange.Run(
                        read,
                        b => sends++,
                        () =>
                        {
                            gets++;
                            return unsupported;
                        },
                        ms => { }
                    ),
                "Unsupported query rejected"
            );
            Check(sends == 1 && gets == 1, "Permanent command failure is not retried");
            var partial = RazerMouse.ReadState(q =>
            {
                var b = new byte[80];
                switch (q)
                {
                    case MouseQuery.Firmware:
                        b[0] = 1;
                        b[1] = 14;
                        break;
                    case MouseQuery.Dpi:
                        b[1] = 3;
                        b[2] = 32;
                        b[3] = 3;
                        b[4] = 32;
                        break;
                    case MouseQuery.Polling:
                        b[1] = 1;
                        break;
                    case MouseQuery.Idle:
                        b[1] = 180;
                        break;
                    default:
                        throw new IOException("Optional feature unavailable");
                }
                return b;
            });
            Check(
                partial.DpiX == 800
                    && partial.DpiY == 800
                    && partial.Polling == 8000
                    && partial.IdleSeconds == 180
                    && partial.Notes.Count == 4
                    && partial.BatteryRaw == -1
                    && partial.StageX.Length == 0,
                "Optional feature failures preserve verified core settings without fabricated battery/stages"
            );
            Reject(
                () =>
                    RazerMouse.ReadState(q =>
                    {
                        throw new IOException("Core unavailable");
                    }),
                "Core failure cannot enable settings"
            );
            var identity = new HidInfo
            {
                Vid = 0x1532,
                Pid = 0x00C1,
                Release = 0x0101,
                FeatureLength = 91,
                UsagePage = 1,
                Usage = 2,
                Path = "hid#vid_1532&pid_00c1&mi_00#device",
            };
            Check(RazerMouse.IsControlInterface(identity), "Interface 0 recognized");
            identity.Path = "hid#vid_1532&pid_00c1&mi_00&col01#device";
            Check(RazerMouse.IsControlInterface(identity), "Collection suffix recognized");
            identity.Path = "hid#vid_1532&pid_00c1&mi_01#device";
            Check(!RazerMouse.IsControlInterface(identity), "Input-only interface excluded");
            identity.Path = "hid#vid_1532&pid_00c1&mi_000#device";
            Check(!RazerMouse.IsControlInterface(identity), "Interface prefix collision rejected");
            identity.Path = "hid#vid_1532&pid_00c1&mi_00#device";
            Check(
                (MouseAdapterModel.Identify(identity).Features & MouseFeatures.Polling) != 0,
                "Verified receiver allows polling"
            );
            identity.Release = 0x0102;
            Check(!RazerMouse.IsControlInterface(identity), "Unverified USB revision stays discovery-only");
            identity.Pid = 0x00C0;
            Check(
                MouseAdapterModel.Identify(identity).Name.Contains("wired")
                    && !RazerMouse.IsControlInterface(identity),
                "Wired transport stays discovery-only"
            );
            identity.Pid = 0x1234;
            identity.Product = "Other mouse";
            Check(
                MouseAdapterModel.Identify(identity).Name == "Other mouse"
                    && !RazerMouse.IsControlInterface(identity),
                "Other products can be identified without settings commands"
            );
            int quickReads = 0;
            var quick = RazerMouse.ReadQuickState(q =>
            {
                quickReads++;
                Check(
                    q == MouseQuery.Polling || q == MouseQuery.Battery || q == MouseQuery.Charging,
                    "Quick status reads only polling, battery and charging"
                );
                var b = new byte[80];
                b[1] =
                    q == MouseQuery.Polling ? (byte)1
                    : q == MouseQuery.Battery ? (byte)128
                    : (byte)0;
                return b;
            });
            Check(
                quickReads == 3
                    && quick.Polling == 8000
                    && quick.BatteryPercent == 50
                    && quick.ChargeKnown
                    && !quick.Charging,
                "Quick polling and battery snapshot"
            );
            quick = RazerMouse.ReadQuickState(q =>
            {
                if (q != MouseQuery.Polling)
                    throw new IOException("Battery unavailable");
                return new byte[] { 0, 8 };
            });
            Check(
                quick.Polling == 1000 && quick.BatteryRaw == -1 && !quick.ChargeKnown,
                "Optional battery failure keeps polling available without inventing charge"
            );
            Reject(() => RazerProtocol.DecodePolling(new byte[] { 0, 0 }), "Zero polling divisor rejected");
            Reject(
                () => RazerProtocol.DecodePolling(new byte[] { 0, 3 }),
                "Unknown polling divisor rejected"
            );
            Console.WriteLine(
                "PASS: Razer framing, read/write bounds and retries, quick polling/battery snapshots, optional battery failure and status validation."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
