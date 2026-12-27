using System;
using System.Linq;
using EmberRGB;

class ViaProbe
{
    static int Main(string[] args)
    {
        try
        {
            var d = Hid.Enumerate()
                .Single(x => x.Vid == 0x320F && x.Pid == 0x5044 && x.UsagePage == 0xFF60 && x.Usage == 0x61);
            using (var keyboard = new ViaKeyboard(d))
            {
                keyboard.DiscoverAsync().GetAwaiter().GetResult();
                var state = keyboard.GetStateAsync().GetAwaiter().GetResult();
                Console.WriteLine(keyboard.Firmware);
                Console.WriteLine(
                    "Effect="
                        + state.Effect
                        + " brightness="
                        + state.Brightness
                        + " hue="
                        + state.Hue
                        + " saturation="
                        + state.Saturation
                );
                if (args.Contains("--green"))
                {
                    keyboard.ApplyAsync(keyboard.Zones, 0, 160, 0, 1).GetAwaiter().GetResult();
                    Console.WriteLine(
                        "Green runtime settings acknowledged and read back; no Save/EEPROM command."
                    );
                }
                if (args.Contains("--off"))
                {
                    keyboard.ApplyAsync(keyboard.Zones, 0, 0, 0, 0).GetAwaiter().GetResult();
                    Console.WriteLine("Off readback matched.");
                }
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
