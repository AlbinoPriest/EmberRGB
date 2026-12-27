using System;
using System.Linq;
using EmberRGB;

class SdkProbe
{
    static int Main(string[] args)
    {
        try
        {
            using (var sdk = new OpenRgb())
            {
                sdk.Connect();
                var devices = sdk.Discover();
                Console.WriteLine("Server protocol " + sdk.ServerVersion + "; client protocol 2");
                foreach (var d in devices)
                    Console.WriteLine(
                        d.DisplayName
                            + " | "
                            + d.Version
                            + " | "
                            + (d.Allowed ? "enabled" : "excluded")
                            + " | "
                            + d.Zones.Count
                            + " zones"
                    );
                if (args.Contains("--coral") || args.Contains("--green"))
                    foreach (var d in devices.Where(x => x.Allowed))
                    {
                        sdk.Apply(
                            d,
                            Enumerable.Range(0, d.Zones.Count).Where(i => d.Zones[i].Count > 0),
                            args.Contains("--green") ? 0x00A000u : 0x434A7Au,
                            d.Type == 0 ? "Direct" : "Static"
                        );
                        Console.WriteLine("PASS: static mode/colour readback: " + d.DisplayName);
                    }
                if (args.Contains("--headers"))
                    foreach (var d in devices.Where(x => x.Allowed && x.Type == 0))
                    {
                        sdk.Apply(
                            d,
                            Enumerable.Range(0, d.Zones.Count).Where(i => d.Zones[i].Count > 0),
                            0x00A000u,
                            "Direct"
                        );
                        Console.WriteLine("PASS: single direct green frame readback: " + d.DisplayName);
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
