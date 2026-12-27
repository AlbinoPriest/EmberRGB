using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using EmberRGB;

class MouseHardwareTest
{
    static int Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--verify")
        {
            using (var mouse = new RazerMouse())
            {
                var s = mouse.ReadState();
                return
                    s.DpiX == Int32.Parse(args[1])
                    && s.DpiY == Int32.Parse(args[1])
                    && s.Polling == Int32.Parse(args[2])
                    && s.IdleSeconds == Int32.Parse(args[3])
                    ? 0
                    : 1;
            }
        }
        if (args.Length != 1 || args[0] != "--test-and-restore")
        {
            Console.Error.WriteLine(
                "Requires --test-and-restore: changes DPI, polling and sleep briefly, then restores the original values."
            );
            return 2;
        }
        MouseState original;
        using (var mouse = new RazerMouse())
            original = mouse.ReadState();
        Console.WriteLine(
            "ORIGINAL DPI {0}/{1}; polling {2}; idle {3}",
            original.DpiX,
            original.DpiY,
            original.Polling,
            original.IdleSeconds
        );
        File.WriteAllText(
            Path.Combine(Path.GetTempPath(), "EmberRGB-mouse-test-original.txt"),
            String.Format(
                "DPI {0}/{1}; polling {2}; idle {3}",
                original.DpiX,
                original.DpiY,
                original.Polling,
                original.IdleSeconds
            )
        );
        int x = original.DpiX == 900 ? 800 : 900,
            rate = original.Polling == 1000 ? 2000 : 1000,
            idle = original.IdleSeconds == 240 ? 180 : 240;
        int exit = 0;
        try
        {
            using (var mouse = new RazerMouse())
            {
                mouse.SetDpi(x, x);
                Console.WriteLine("PASS DPI write/readback");
                mouse.SetPolling(rate);
                Console.WriteLine("PASS polling write/readback");
                mouse.SetIdle(idle);
                Console.WriteLine("PASS sleep write/readback");
            }
            using (
                var child = Process.Start(
                    new ProcessStartInfo(
                        Assembly.GetExecutingAssembly().Location,
                        String.Format("--verify {0} {1} {2}", x, rate, idle)
                    )
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    }
                )
            )
            {
                if (!child.WaitForExit(15000) || child.ExitCode != 0)
                    throw new Exception("Independent verification process did not confirm settings.");
                Console.WriteLine(
                    "PASS all three retained with handles closed; read back by an independent process"
                );
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            exit = 1;
        }
        finally
        {
            using (var mouse = new RazerMouse())
            {
                try
                {
                    mouse.SetDpi(original.DpiX, original.DpiY);
                    Console.WriteLine("RESTORED DPI");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine("RESTORE DPI FAILED: " + e.Message);
                    exit = 1;
                }
                try
                {
                    mouse.SetPolling(original.Polling);
                    Console.WriteLine("RESTORED polling");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine("RESTORE POLLING FAILED: " + e.Message);
                    exit = 1;
                }
                try
                {
                    mouse.SetIdle(original.IdleSeconds);
                    Console.WriteLine("RESTORED sleep");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine("RESTORE SLEEP FAILED: " + e.Message);
                    exit = 1;
                }
            }
        }
        return exit;
    }
}
