using System;
using System.IO;
using EmberRGB;

class ViaTests
{
    static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    static void Reject(Action action, string message)
    {
        bool rejected = false;
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Check(rejected, message);
    }

    static int Main()
    {
        try
        {
            var p = ViaKeyboard.LightingPacket(true, 4, 85, 255);
            Check(
                p.Length == 33
                    && p[0] == 0
                    && p[1] == 7
                    && p[2] == 3
                    && p[3] == 4
                    && p[4] == 85
                    && p[5] == 255,
                "HID report/channel/colour framing"
            );
            Reject(() => ViaKeyboard.LightingPacket(true, 3, 100), "Speed command excluded");
            Reject(() => ViaKeyboard.LightingPacket(true, 9, 0), "Save commands excluded");
            Reject(() => ViaKeyboard.LightingPacket(true, 2, 31), "Unverified effects excluded");
            Reject(() => ViaKeyboard.LightingPacket(true, 4, 1), "Truncated colour rejected");
            Reject(() => ViaKeyboard.LightingPacket(false, 1, 1), "Read cannot set a value");
            Reject(() => ViaKeyboard.LightingPacket(true, 1, null), "Null value data rejected");
            foreach (byte command in new byte[] { 9, 10, 11, 4, 5, 6 })
            {
                var wrong = (byte[])p.Clone();
                wrong[1] = command;
                bool rejected = false;
                try
                {
                    ViaKeyboard.ValidateReply(p, wrong, 33);
                }
                catch (IOException)
                {
                    rejected = true;
                }
                Check(rejected, "Wrong command reply rejected");
            }
            for (int test = 0; test < 3; test++)
            {
                var wrong = (byte[])p.Clone();
                if (test == 0)
                    wrong[0] = 1;
                else if (test == 1)
                    wrong[2] = 2;
                else
                    wrong[4] = 0;
                bool rejected = false;
                try
                {
                    ViaKeyboard.ValidateReply(p, wrong, 33);
                }
                catch (IOException)
                {
                    rejected = true;
                }
                Check(rejected, "Wrong report/channel/ack value rejected");
            }
            bool badIdentity = false;
            try
            {
                new ViaKeyboard(
                    new HidInfo
                    {
                        Vid = 0x320F,
                        Pid = 0x5044,
                        Release = 2,
                        Product = "GMMK Pro ISO",
                        UsagePage = 0xFF60,
                        Usage = 0x61,
                        InputLength = 33,
                        OutputLength = 33,
                    }
                );
            }
            catch (IOException)
            {
                badIdentity = true;
            }
            Check(badIdentity, "Untested USB profile rejected before opening HID");
            var colour = ViaKeyboard.ToHsv(0, 160, 0);
            Check(
                colour.Hue == 85 && colour.Saturation == 255 && colour.Brightness == 160,
                "Green conversion retains brightness"
            );
            colour = ViaKeyboard.ToHsv(128, 128, 128);
            Check(colour.Saturation == 0 && colour.Brightness == 128, "Grey conversion");
            colour = ViaKeyboard.ToHsv(0, 0, 0);
            Check(colour.Brightness == 0, "Black conversion");
            Console.WriteLine(
                "PASS: VIA lighting-only command allowlist, strict framing, acknowledgement validation, HSV conversion."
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
