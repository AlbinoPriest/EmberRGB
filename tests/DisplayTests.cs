using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml.Serialization;
using EmberRGB;

public static class DisplayTests
{
    sealed class Backend : IDisplayBackend
    {
        public DisplayMode Mode = new DisplayMode
        {
            Width = 3440,
            Height = 1440,
            Hertz = 360,
        };
        public bool Hdr,
            FailApply,
            FailRestore,
            FailValidate,
            DisturbOther;
        public int Applies,
            Restores;

        public List<DisplayScreen> Read()
        {
            return new List<DisplayScreen>
            {
                new DisplayScreen
                {
                    Id = "stable-monitor",
                    DeviceName = "DISPLAY1",
                    Name = "Test monitor",
                    Current = Mode,
                    HdrSupported = true,
                    HdrEnabled = Hdr,
                },
            };
        }

        public DisplayBackup Capture()
        {
            return new DisplayBackup
            {
                Screens = new List<DisplayBackupItem>
                {
                    new DisplayBackupItem
                    {
                        Id = "stable-monitor",
                        Mode = new DisplayNative.DevMode
                        {
                            Width = (uint)Mode.Width,
                            Height = (uint)Mode.Height,
                            Frequency = (uint)Mode.Hertz,
                            X = DisturbOther ? 15 : 0,
                        },
                        HdrEnabled = Hdr,
                    },
                },
            };
        }

        public void Validate(string id, DisplayMode mode)
        {
            if (FailValidate)
                throw new Exception("validate");
        }

        public void Apply(string id, DisplayMode mode)
        {
            Applies++;
            Mode = mode;
            if (FailApply)
                throw new Exception("apply");
        }

        public void SetHdr(string id, bool enabled)
        {
            Hdr = enabled;
        }

        public void Restore(DisplayBackup backup)
        {
            Restores++;
            if (FailRestore)
                throw new Exception("restore");
            var mode = backup.Screens[0].Mode;
            Mode = new DisplayMode
            {
                Width = (int)mode.Width,
                Height = (int)mode.Height,
                Hertz = (int)mode.Frequency,
            };
            Hdr = backup.Screens[0].HdrEnabled == true;
        }
    }

    sealed class Guard : IDisplayGuard
    {
        public bool Armed,
            Confirmed,
            Disposed;

        public void Arm()
        {
            Armed = true;
        }

        public void Confirm()
        {
            Confirmed = true;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    static int count;

    static void Check(bool value, string label)
    {
        if (!value)
            throw new Exception("FAIL: " + label);
        count++;
    }

    static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch
        {
            return true;
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            if (DisplayWatchdog.TryRun(args))
                return 0;
            if (args.Contains("--inventory"))
            {
                foreach (var screen in new DisplayNative().Read())
                    Console.WriteLine(
                        screen
                            + " | current="
                            + screen.Current
                            + " | modes="
                            + screen.Modes.Count
                            + " | 3440x1440@360="
                            + screen.Modes.Any(m => m.Width == 3440 && m.Height == 1440 && m.Hertz == 360)
                            + " | HDR supported="
                            + screen.HdrSupported
                            + ", requested="
                            + screen.HdrEnabled
                            + ", active="
                            + screen.HdrActive
                    );
                return 0;
            }
            Check(Marshal.SizeOf(typeof(DisplayNative.DevMode)) == 220, "DEVMODEW layout");
            foreach (
                var expected in new[]
                {
                    new KeyValuePair<string, int>("Path", 72),
                    new KeyValuePair<string, int>("ModeInfo", 64),
                    new KeyValuePair<string, int>("Header", 20),
                    new KeyValuePair<string, int>("SourceName", 84),
                    new KeyValuePair<string, int>("TargetName", 420),
                    new KeyValuePair<string, int>("ColorInfo", 36),
                    new KeyValuePair<string, int>("HdrState", 24),
                }
            )
                Check(
                    Marshal.SizeOf(typeof(DisplayNative).GetNestedType(expected.Key, BindingFlags.NonPublic))
                        == expected.Value,
                    expected.Key + " native layout"
                );
            var backend = new Backend();
            var guard = new Guard();
            var transaction = new DisplayTransaction(backend, b => guard);
            var next = new DisplayMode
            {
                Width = 2560,
                Height = 1440,
                Hertz = 144,
            };
            transaction.Begin("stable-monitor", next);
            Check(
                transaction.Pending && guard.Armed && backend.Mode == next,
                "mode protected before confirmation"
            );
            Check(Throws(() => transaction.Begin("stable-monitor", next)), "overlapping transaction blocked");
            transaction.SetHdr(true);
            transaction.Revert();
            Check(
                backend.Mode.Hertz == 360
                    && !backend.Hdr
                    && guard.Confirmed
                    && guard.Disposed
                    && !transaction.Pending,
                "revert restores mode and HDR"
            );
            backend = new Backend();
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            transaction.Begin("stable-monitor", next);
            transaction.Keep();
            Check(
                backend.Mode == next && guard.Confirmed && backend.Restores == 0,
                "keep retains verified state"
            );
            backend = new Backend { FailApply = true };
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            Check(
                Throws(() => transaction.Begin("stable-monitor", next))
                    && backend.Restores == 1
                    && guard.Confirmed,
                "partial apply failure reverts"
            );
            backend = new Backend { FailValidate = true };
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            Check(
                Throws(() => transaction.Begin("stable-monitor", next))
                    && backend.Applies == 0
                    && !guard.Armed,
                "failed validation never writes"
            );
            backend = new Backend();
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            transaction.Begin("stable-monitor", next);
            backend.FailRestore = true;
            Check(
                Throws(() => transaction.Revert()) && !guard.Confirmed && transaction.Pending,
                "failed revert preserves watchdog protection"
            );
            backend.FailRestore = false;
            transaction.Dispose();
            backend = new Backend();
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            transaction.Begin("stable-monitor", next);
            backend.Mode = new DisplayMode
            {
                Width = 1920,
                Height = 1080,
                Hertz = 60,
            };
            Check(
                Throws(() => transaction.Keep()) && !guard.Confirmed,
                "external change cannot be confirmed silently"
            );
            transaction.Revert();
            backend = new Backend();
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            transaction.Begin("stable-monitor", next);
            backend.DisturbOther = true;
            Check(Throws(() => transaction.Keep()), "changed arrangement rejected");
            backend.DisturbOther = false;
            transaction.Dispose();
            backend = new Backend();
            guard = new Guard();
            transaction = new DisplayTransaction(backend, b => guard);
            transaction.Begin("stable-monitor", next, true);
            transaction.SetHdr(true);
            Check(!guard.Armed, "profile watchdog confirmation deadline waits for mode and HDR writes");
            transaction.Arm();
            Check(guard.Armed, "profile arms after all readbacks");
            transaction.Revert();
            var serializer = new XmlSerializer(typeof(DisplayBackup));
            using (var memory = new MemoryStream())
            {
                serializer.Serialize(memory, new Backend().Capture());
                memory.Position = 0;
                var roundtrip = (DisplayBackup)serializer.Deserialize(memory);
                Check(
                    roundtrip.Screens[0].Mode.Frequency == 360 && roundtrip.Screens[0].Id == "stable-monitor",
                    "rollback snapshot roundtrip"
                );
            }
            using (var realGuard = DisplayWatchdog.Start(new DisplayBackup()))
            {
                realGuard.Arm();
                realGuard.Confirm();
                Check(true, "independent watchdog ready/arm/confirm handshake with no display writes");
            }
            Console.WriteLine("Display checks passed: " + count);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
