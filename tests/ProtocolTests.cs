using System;
using EmberRGB;

class ProtocolTests
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
    }

    static int Main()
    {
        try
        {
            var effect = Aura.EffectPacket(2, 1);
            Check(
                effect.Length == 65
                    && effect[0] == 0xEC
                    && effect[1] == 0x35
                    && effect[2] == 2
                    && effect[4] == 0
                    && effect[5] == 1,
                "Volatile static mode packet"
            );
            var packet = Aura.ColourPacket(
                new[]
                {
                    new AuraZone { Start = 1, Count = 2 },
                    new AuraZone { Start = 7, Count = 1 },
                },
                123,
                45,
                67
            );
            Check(packet[2] == 0 && packet[3] == 0x86, "Sparse colour mask");
            Check(
                packet[8] == 123 && packet[9] == 45 && packet[10] == 67 && packet[26] == 123,
                "RGB positions"
            );
            Check(packet[5] == 0 && packet[17] == 0, "Unselected LEDs untouched");
            Check(packet[4] == 0, "No shutdown write");
            bool rejected = false;
            try
            {
                Aura.ColourPacket(
                    new[]
                    {
                        new AuraZone { Start = 15, Count = 2 },
                    },
                    0,
                    0,
                    0
                );
            }
            catch (System.IO.IOException)
            {
                rejected = true;
            }
            Check(rejected, "Reject mask overflow");
            rejected = false;
            try
            {
                Aura.EffectPacket(0, 255);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected = true;
            }
            Check(rejected, "No direct/unknown mode");
            Console.WriteLine(
                "PASS: volatile packet layout, sparse selection, RGB order, mask bounds, mode allowlist."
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
