using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using EmberRGB;

class SdkTests
{
    static void Check(bool b, string message)
    {
        if (!b)
            throw new Exception(message);
    }

    static void Text(BinaryWriter w, string s)
    {
        var b = Encoding.UTF8.GetBytes(s + "\0");
        w.Write((ushort)b.Length);
        w.Write(b);
    }

    static byte[] Fixture(int count)
    {
        using (var m = new MemoryStream())
        using (var w = new BinaryWriter(m))
        {
            w.Write((uint)0);
            w.Write((uint)2);
            foreach (string s in new[] { "Test GPU", "ASUS", "Fixture", "1.0", "", "I2C: test" })
                Text(w, s);
            w.Write((ushort)0);
            w.Write((uint)0);
            w.Write((ushort)1);
            Text(w, "Lighting");
            w.Write((uint)1);
            w.Write((uint)1);
            w.Write((uint)1);
            w.Write((uint)count);
            w.Write((ushort)0);
            w.Write((ushort)1);
            Text(w, "LED");
            w.Write((uint)0);
            w.Write((ushort)1);
            w.Write((uint)0x332211);
            m.Position = 0;
            w.Write((uint)m.Length);
            return m.ToArray();
        }
    }

    static int Main()
    {
        try
        {
            var data = Fixture(1);
            var a = OpenRgb.Parse(4, data);
            var b = OpenRgb.Parse(99, data);
            Check(a.Key == b.Key, "Identity must not depend on a transient SDK index");
            Check(a.Colours[0] == 0x332211 && a.Zones[0].Count == 1, "Colour and zone parse");
            Check(!a.Allowed, "Unknown controllers must remain write-disabled");
            bool rejected = false;
            try
            {
                OpenRgb.Parse(0, Fixture(2));
            }
            catch (IOException)
            {
                rejected = true;
            }
            Check(rejected, "Mismatched zone and LED counts rejected");
            for (int i = 0; i < data.Length; i++)
            {
                var truncated = new byte[i];
                Array.Copy(data, truncated, i);
                rejected = false;
                try
                {
                    OpenRgb.Parse(0, truncated);
                }
                catch (IOException)
                {
                    rejected = true;
                }
                Check(rejected, "Truncated packet accepted at " + i);
            }
            var mode = new RgbMode
            {
                Name = "Static",
                Fields = new uint[] { 1, 32, 0, 0, 1, 1, 0, 0, 2 },
                Colours = new uint[] { 0 },
            };
            var packet = OpenRgb.ModePacket(2, mode, 0x332211);
            Check(
                BitConverter.ToUInt32(packet, 0) == packet.Length && BitConverter.ToInt32(packet, 4) == 2,
                "Mode packet length and index"
            );
            Check(BitConverter.ToUInt32(packet, packet.Length - 4) == 0x332211, "Mode colour order");
            var board = new RgbDevice
            {
                Name = "ASUS ROG MAXIMUS Z690 HERO",
                Vendor = "ASUS",
                Key = "board",
                Type = 0,
                Active = 1,
                Colours = new uint[] { 0x999999, 0x999999, 0x999999 },
            };
            board.Zones.Add(
                new RgbZone
                {
                    Name = "Polymo",
                    Start = 0,
                    Count = 1,
                }
            );
            board.Zones.Add(
                new RgbZone
                {
                    Name = "Header 1",
                    Start = 1,
                    Count = 1,
                }
            );
            board.Zones.Add(
                new RgbZone
                {
                    Name = "Header 2",
                    Start = 2,
                    Count = 1,
                }
            );
            board.Modes.Add(
                new RgbMode
                {
                    Name = "Direct",
                    Fields = new uint[] { 0, 0, 0, 0, 0, 0, 0, 0, 1 },
                    Colours = new uint[0],
                }
            );
            board.Modes.Add(
                new RgbMode
                {
                    Name = "Static",
                    Fields = new uint[] { 0, 0, 0, 0, 0, 0, 0, 0, 2 },
                    Colours = new uint[1],
                }
            );
            var desired = new Dictionary<int, uint>
            {
                { 0, 0x0000FF },
                { 1, 0x00FF00 },
                { 2, 0xFF0000 },
            };
            var transition = OpenRgb.PrepareZones(board, board, desired, "Direct");
            Check(
                transition.ModeIndex == 0
                    && transition.Colours.SequenceEqual(new uint[] { 0x0000FF, 0x00FF00, 0xFF0000 })
                    && transition.Selected.Count == 3,
                "Mode-reset controller needs one complete mixed-color frame before entering Direct"
            );
            rejected = false;
            try
            {
                OpenRgb.PrepareZones(board, board, new Dictionary<int, uint> { { 0, 0x0000FF } }, "Direct");
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected, "A partial restore must never switch modes and paint unknown zones");
            board.Active = 0;
            var partial = OpenRgb.PrepareZones(
                board,
                board,
                new Dictionary<int, uint> { { 1, 0x123456 } },
                "Direct"
            );
            Check(
                partial.Colours.SequenceEqual(new uint[] { 0x999999, 0x123456, 0x999999 }),
                "Active Direct partial update must preserve every unselected zone"
            );
            rejected = false;
            try
            {
                OpenRgb.PrepareZones(board, board, desired, "Static");
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected, "Different colors cannot be sent through a controller-wide palette mode");
            Console.WriteLine(
                "PASS: transient ID independence, write allowlist, strict LED counts, every packet truncation, mode serialization, full mixed-color Direct restore after mode reset, partial-mode guard and preservation of unselected LEDs."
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
