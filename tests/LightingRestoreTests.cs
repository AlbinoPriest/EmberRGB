using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmberRGB;

class LightingRestoreTests
{
    sealed class Fake : ILighting
    {
        public List<AuraZone> Zones { get; set; }
        public string Firmware
        {
            get { return "test"; }
        }
        public bool HardwareEffects
        {
            get { return false; }
        }
        public readonly Dictionary<string, string> Seen = new Dictionary<string, string>();
        public int Calls;
        public byte R,
            G,
            B;
        public int Mode;
        public bool Fail;

        public Task DiscoverAsync()
        {
            return Task.FromResult(true);
        }

        public void Dispose() { }

        public Task ApplyAsync(IEnumerable<AuraZone> zones, byte r, byte g, byte b, int mode)
        {
            Calls++;
            if (Fail)
                throw new Exception("Not ready");
            R = r;
            G = g;
            B = b;
            Mode = mode;
            foreach (var zone in zones)
                Seen[zone.Key] = r + ":" + g + ":" + b + ":" + mode;
            return Task.FromResult(true);
        }
    }

    sealed class BatchFake : ILighting, IMultiZoneLighting
    {
        public List<AuraZone> Zones { get; set; }
        public bool HardwareEffects
        {
            get { return true; }
        }
        public string Firmware
        {
            get { return "batch"; }
        }
        public int Batches;
        public LightingValue[] Received;

        public Task DiscoverAsync()
        {
            return Task.FromResult(true);
        }

        public void Dispose() { }

        public Task ApplyAsync(IEnumerable<AuraZone> zones, byte r, byte g, byte b, int mode)
        {
            throw new Exception("Mixed-color restoration must use one controller batch");
        }

        public Task ApplyValuesAsync(IEnumerable<LightingValue> values)
        {
            Batches++;
            Received = values.ToArray();
            return Task.FromResult(true);
        }
    }

    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void Run()
    {
        var preset = new LightingPreset
        {
            Colour = "#FF7A25",
            Brightness = 70,
            Mode = 1,
            Zones = new List<string> { "ram", "board" },
        };
        var restore = new LightingRestore(preset);
        var fake = new Fake
        {
            Zones = new List<AuraZone>
            {
                new AuraZone { Key = "ram", DeviceName = "RAM" },
                new AuraZone { Key = "unselected", DeviceName = "Other" },
            },
        };
        restore.ApplyAvailable(fake, () => false).GetAwaiter().GetResult();
        Check(
            restore.Applied == 1 && restore.Remaining == 1 && fake.Calls == 1,
            "Partial discovery must leave missing targets pending"
        );
        Check(
            fake.R == 178 && fake.G == 85 && fake.B == 26 && fake.Mode == 1,
            "Saved brightness and colour must be restored"
        );
        Check(
            preset.Zones.SequenceEqual(new[] { "ram", "board" }),
            "Partial restore must preserve the saved selection"
        );
        fake.Zones.Add(new AuraZone { Key = "board", DeviceName = "Board" });
        fake.Fail = true;
        restore.ApplyAvailable(fake, () => false).GetAwaiter().GetResult();
        Check(restore.Remaining == 1 && restore.Error != null, "Failed writes must stay pending");
        Check(restore.AppliedTo("ram") && restore.FailureFor("ram") == null
            && !restore.AppliedTo("board") && restore.FailureFor("board") == "Not ready",
            "A late failure must identify only the affected zone");
        fake.Fail = false;
        restore.ApplyAvailable(fake, () => true).GetAwaiter().GetResult();
        Check(fake.Calls == 2 && restore.Remaining == 1, "Cancellation must prevent writes");
        preset.Colour = "#000000";
        preset.Zones.Clear();
        restore.ApplyAvailable(fake, () => false).GetAwaiter().GetResult();
        Check(
            restore.Remaining == 0 && restore.FailureFor("board") == null && fake.Calls == 3 && fake.R == 178,
            "Late devices use the original snapshot without rewriting completed devices"
        );
        restore.ApplyAvailable(fake, () => false).GetAwaiter().GetResult();
        Check(fake.Calls == 3, "Completed restoration must stop writing");
        var separate = new LightingRestore(
            new[]
            {
                new LightingPreset
                {
                    Colour = "#FF0000",
                    Brightness = 100,
                    Mode = 1,
                    Zones = new List<string> { "ram" },
                },
                new LightingPreset
                {
                    Colour = "#0000FF",
                    Brightness = 50,
                    Mode = 1,
                    Zones = new List<string> { "keyboard" },
                },
            }
        );
        var independent = new Fake
        {
            Zones = new List<AuraZone>
            {
                new AuraZone { Key = "ram", DeviceName = "RAM" },
                new AuraZone { Key = "keyboard", DeviceName = "Keyboard" },
            },
        };
        separate.ApplyAvailable(independent, () => false).GetAwaiter().GetResult();
        Check(
            separate.Remaining == 0
                && independent.Seen["ram"] == "255:0:0:1"
                && independent.Seen["keyboard"] == "0:0:128:1",
            "Independent saved colors and brightness must both restore"
        );
        var boardRestore = new LightingRestore(
            new[]
            {
                new LightingPreset
                {
                    Colour = "#FF0000",
                    Brightness = 100,
                    Mode = 1,
                    Zones = new List<string> { "polymo" },
                },
                new LightingPreset
                {
                    Colour = "#00FF00",
                    Brightness = 100,
                    Mode = 1,
                    Zones = new List<string> { "header" },
                },
            }
        );
        var batch = new BatchFake
        {
            Zones = new List<AuraZone>
            {
                new AuraZone { Key = "polymo", DeviceName = "Board" },
                new AuraZone { Key = "header", DeviceName = "Board" },
            },
        };
        boardRestore.ApplyAvailable(batch, () => false).GetAwaiter().GetResult();
        Check(
            boardRestore.Remaining == 0
                && batch.Batches == 1
                && batch.Received.Length == 2
                && batch.Received.Single(v => v.Zone.Key == "polymo").Red == 255
                && batch.Received.Single(v => v.Zone.Key == "header").Green == 255,
            "Restore must submit different colors on the same controller together"
        );
        Console.WriteLine(
            "PASS: partial discovery, late devices, failed-write retry, cancellation, immutable saved selection and brightness, and no repeated writes after success."
        );
    }

    static int Main(string[] args)
    {
        try
        {
            Run();
            if (args.Contains("--apply-saved-openrgb"))
            {
                var saved = Settings.Load();
                var restore = new LightingRestore(saved.Last);
                using (var backend = new OpenRgbLighting())
                {
                    backend.DiscoverAsync().GetAwaiter().GetResult();
                    restore.ApplyAvailable(backend, () => false).GetAwaiter().GetResult();
                    Console.WriteLine(
                        "Actual saved OpenRGB restore: applied="
                            + restore.Applied
                            + " remaining="
                            + restore.Remaining
                            + " error="
                            + restore.Error
                    );
                    if (restore.Remaining != 0)
                        throw new Exception("Some saved targets did not restore.");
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
