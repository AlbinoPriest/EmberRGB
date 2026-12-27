using System;
using System.Linq;
using EmberRGB;

class ProbeAura
{
    static int Main(string[] args)
    {
        try
        {
            var device = Hid.Enumerate()
                .Single(d => d.Vid == 0x0B05 && d.Pid == 0x18F3 && d.UsagePage == 0xFF72);
            using (var aura = new Aura(device))
            {
                aura.DiscoverAsync().GetAwaiter().GetResult();
                Console.WriteLine("Firmware: " + aura.Firmware);
                foreach (var z in aura.Zones)
                    Console.WriteLine(
                        z.Name + " channel=" + z.Channel + " offset=" + z.Start + " count=" + z.Count
                    );
                if (args.Contains("--coral"))
                {
                    aura.ApplyAsync(aura.Zones.Where(z => z.Name == "Motherboard lighting"), 122, 74, 67, 1)
                        .GetAwaiter()
                        .GetResult();
                    Console.WriteLine(
                        "Static coral command completed; physical appearance needs confirmation."
                    );
                }
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.ToString());
            var win = e as System.ComponentModel.Win32Exception;
            if (win != null)
                Console.Error.WriteLine("Win32 error=" + win.NativeErrorCode);
            return 1;
        }
    }
}
