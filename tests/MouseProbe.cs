using System;
using EmberRGB;

class MouseProbe
{
    static int Main(string[] args)
    {
        bool failed = false;
        if (args.Length == 1 && args[0] == "--quick")
        {
            try
            {
                using (var mouse = new RazerMouse())
                {
                    var s = mouse.ReadQuickState();
                    Console.WriteLine(
                        "Polling="
                            + s.Polling
                            + " Hz Battery="
                            + (s.BatteryRaw < 0 ? "unavailable" : s.BatteryPercent + "%")
                            + " Charging="
                            + (s.ChargeKnown ? s.Charging.ToString() : "unknown")
                    );
                }
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }
        if (args.Length == 1 && args[0] == "--stress")
        {
            int errors = 0,
                partial = 0;
            for (int i = 0; i < 20; i++)
                try
                {
                    using (var mouse = new RazerMouse())
                    {
                        var s = mouse.ReadState();
                        if (s.Notes.Count > 0)
                            partial++;
                        Console.WriteLine(
                            "Snapshot "
                                + (i + 1)
                                + ": "
                                + s.DpiX
                                + "/"
                                + s.DpiY
                                + " DPI, "
                                + s.Polling
                                + " Hz, "
                                + s.IdleSeconds
                                + "s sleep; optional failures "
                                + s.Notes.Count
                        );
                    }
                }
                catch (Exception e)
                {
                    errors++;
                    Console.WriteLine("Snapshot " + (i + 1) + ": ERROR " + e.Message);
                }
            Console.WriteLine(
                "RESULT: " + (20 - errors) + "/20 readable, " + partial + " partial, " + errors + " failed"
            );
            return errors == 0 && partial == 0 ? 0 : 1;
        }
        try
        {
            using (var mouse = new RazerMouse())
                foreach (
                    MouseQuery query in args.Length == 1 && args[0] == "--repeat-dpi"
                        ? new[]
                        {
                            MouseQuery.Dpi,
                            MouseQuery.Dpi,
                            MouseQuery.Dpi,
                            MouseQuery.Dpi,
                            MouseQuery.Dpi,
                        }
                        : (MouseQuery[])Enum.GetValues(typeof(MouseQuery))
                )
                {
                    try
                    {
                        byte[] b = mouse.Read(query);
                        Console.WriteLine(
                            query + ": " + BitConverter.ToString(b, 0, query == MouseQuery.Stages ? 38 : 8)
                        );
                    }
                    catch (Exception e)
                    {
                        failed = true;
                        Console.WriteLine(query + ": ERROR " + e.Message);
                        if (e.Data.Contains("Report"))
                            Console.WriteLine("  " + e.Data["Report"]);
                    }
                }
            return failed ? 1 : 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
