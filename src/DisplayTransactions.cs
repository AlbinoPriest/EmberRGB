using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Xml.Serialization;

namespace EmberRGB
{
    public interface IDisplayGuard : IDisposable
    {
        void Arm();
        void Confirm();
    }

    public sealed class DisplayTransaction : IDisposable
    {
        readonly IDisplayBackend backend;
        readonly Func<DisplayBackup, IDisplayGuard> guardFactory;
        DisplayBackup backup;
        IDisplayGuard guard;
        string targetId;
        DisplayMode targetMode;
        bool? targetHdr;
        public bool Pending
        {
            get { return backup != null; }
        }

        public DisplayTransaction(IDisplayBackend backend, Func<DisplayBackup, IDisplayGuard> factory)
        {
            this.backend = backend;
            guardFactory = factory;
        }

        public void Begin(string id, DisplayMode mode, bool deferArm = false)
        {
            if (Pending)
                throw new InvalidOperationException("Keep or revert the current change first.");
            backend.Validate(id, mode);
            var saved = backend.Capture();
            var protection = guardFactory(saved);
            backup = saved;
            guard = protection;
            targetId = id;
            targetMode = mode;
            targetHdr = null;
            try
            {
                backend.Apply(id, mode);
                Verify();
                if (!deferArm)
                    guard.Arm();
            }
            catch
            {
                Revert();
                throw;
            }
        }

        public void Arm()
        {
            if (!Pending)
                throw new InvalidOperationException("No protected display change is pending.");
            Verify();
            guard.Arm();
        }

        public void SetHdr(bool enabled)
        {
            if (!Pending)
                throw new InvalidOperationException("No protected display change is pending.");
            var actual = backend.Read().SingleOrDefault(s => s.Id == targetId);
            if (actual == null || actual.HdrEnabled != enabled)
                backend.SetHdr(targetId, enabled);
            targetHdr = enabled;
            Verify();
        }

        void Verify()
        {
            var actual = backend.Read().SingleOrDefault(s => s.Id == targetId);
            if (
                actual == null
                || !actual.Current.Matches(targetMode)
                || (targetHdr.HasValue && actual.HdrEnabled != targetHdr)
            )
                throw new InvalidOperationException(
                    "The selected display changed before confirmation. Try the mode again."
                );
            var current = backend.Capture();
            foreach (var before in backup.Screens)
            {
                var after = current.Screens.SingleOrDefault(s => s.Id == before.Id);
                if (after == null)
                    throw new InvalidOperationException(
                        "The display arrangement changed. Previous settings will be restored."
                    );
                if (
                    before.Mode.X != after.Mode.X
                    || before.Mode.Y != after.Mode.Y
                    || before.Mode.Orientation != after.Mode.Orientation
                    || (
                        before.Id != targetId
                        && (
                            before.Mode.Width != after.Mode.Width
                            || before.Mode.Height != after.Mode.Height
                            || before.Mode.Frequency != after.Mode.Frequency
                        )
                    )
                )
                    throw new InvalidOperationException(
                        "Windows changed another screen or its arrangement. Previous settings will be restored."
                    );
            }
        }

        public void Keep()
        {
            if (!Pending)
                return;
            Verify();
            guard.Confirm();
            guard.Dispose();
            guard = null;
            backup = null;
        }

        public void Revert()
        {
            if (!Pending)
                return;
            backend.Restore(backup);
            guard.Confirm();
            guard.Dispose();
            guard = null;
            backup = null;
        }

        public void Dispose()
        {
            if (Pending)
                Revert();
        }
    }

    public sealed class DisplayWatchdog : IDisplayGuard
    {
        EventWaitHandle done;
        string directory;
        Process child;
        bool confirmed;
        static string Root
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EmberRGB",
                    "display-transactions"
                );
            }
        }

        public static IDisplayGuard Start(DisplayBackup backup)
        {
            var guard = new DisplayWatchdog();
            try
            {
                string token = Guid.NewGuid().ToString("N");
                guard.directory = Path.Combine(Root, token);
                Directory.CreateDirectory(guard.directory);
                using (var file = File.Create(Path.Combine(guard.directory, "snapshot.xml")))
                    new XmlSerializer(typeof(DisplayBackup)).Serialize(file, backup);
                bool created;
                guard.done = new EventWaitHandle(
                    false,
                    EventResetMode.ManualReset,
                    "Local\\EmberRGB.Display." + token,
                    out created
                );
                guard.child = Process.Start(
                    new ProcessStartInfo
                    {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = "--display-watchdog " + token + " " + Process.GetCurrentProcess().Id,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                    }
                );
                var watch = Stopwatch.StartNew();
                while (
                    !File.Exists(Path.Combine(guard.directory, "ready")) && watch.ElapsedMilliseconds < 4000
                )
                {
                    if (guard.child.HasExited)
                        throw new InvalidOperationException("Display rollback protection could not start.");
                    Thread.Sleep(25);
                }
                if (!File.Exists(Path.Combine(guard.directory, "ready")))
                    throw new InvalidOperationException(
                        "Display rollback protection did not become ready. No display change was made."
                    );
                return guard;
            }
            catch
            {
                guard.Confirm();
                guard.Dispose();
                throw;
            }
        }

        public void Arm()
        {
            if (directory != null)
                File.WriteAllText(Path.Combine(directory, "armed"), "armed");
        }

        public void Confirm()
        {
            if (done != null)
            {
                done.Set();
                confirmed = true;
            }
        }

        public void Dispose()
        {
            if (done != null)
            {
                done.Dispose();
                done = null;
            }
            if (child != null)
            {
                child.Dispose();
                child = null;
            }
            if (confirmed && directory != null)
                try
                {
                    Directory.Delete(directory, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }

        public static bool TryRun(string[] args)
        {
            if (args.Length == 0 || args[0] != "--display-watchdog")
                return false;
            if (args.Length != 3)
                return true;
            Guid token;
            int pid;
            if (!Guid.TryParseExact(args[1], "N", out token) || !Int32.TryParse(args[2], out pid))
                return true;
            string directory = Path.Combine(Root, token.ToString("N"));
            DisplayBackup backup = null;
            bool complete = false;
            try
            {
                using (
                    var done = EventWaitHandle.OpenExisting("Local\\EmberRGB.Display." + token.ToString("N"))
                )
                {
                    using (var file = File.OpenRead(Path.Combine(directory, "snapshot.xml")))
                        backup = (DisplayBackup)new XmlSerializer(typeof(DisplayBackup)).Deserialize(file);
                    Process parent = null;
                    try
                    {
                        parent = Process.GetProcessById(pid);
                    }
                    catch (ArgumentException) { }
                    try
                    {
                        File.WriteAllText(Path.Combine(directory, "ready"), "ready");
                        var clock = Stopwatch.StartNew();
                        bool armed = false;
                        while (clock.ElapsedMilliseconds < (armed ? 18000 : 45000))
                        {
                            if (done.WaitOne(100))
                            {
                                complete = true;
                                break;
                            }
                            if (parent == null || parent.HasExited)
                                break;
                            if (!armed && File.Exists(Path.Combine(directory, "armed")))
                            {
                                armed = true;
                                clock.Restart();
                            }
                        }
                    }
                    finally
                    {
                        if (parent != null)
                            parent.Dispose();
                    }
                }
            }
            catch (Exception e)
            {
                StartupLog.Write("Display watchdog: " + e.Message);
            }
            finally
            {
                if (!complete && backup != null)
                    try
                    {
                        new DisplayNative().Restore(backup);
                    }
                    catch (Exception e)
                    {
                        StartupLog.Write("Display rollback failed: " + e.Message);
                    }
                try
                {
                    Directory.Delete(directory, true);
                }
                catch { }
            }
            return true;
        }
    }

    public sealed class DisplayProfile
    {
        public string Name,
            DisplayId;
        public int Width,
            Height,
            Hertz;
        public bool? Hdr;

        internal bool CanApply(DisplayScreen screen)
        {
            return screen != null && String.Equals(DisplayId, screen.Id, StringComparison.OrdinalIgnoreCase)
                && screen.Modes.Any(m => m.Width == Width && m.Height == Height && m.Hertz == Hertz)
                && (!Hdr.HasValue || Hdr == screen.HdrEnabled || screen.CanToggleHdr);
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public sealed class DisplayProfileStore
    {
        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EmberRGB",
                    "display-profiles.xml"
                );
            }
        }

        public static System.Collections.Generic.List<DisplayProfile> Load()
        {
            try
            {
                using (var file = File.OpenRead(FilePath))
                    return (System.Collections.Generic.List<DisplayProfile>)
                        new XmlSerializer(
                            typeof(System.Collections.Generic.List<DisplayProfile>)
                        ).Deserialize(file);
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            catch (UnauthorizedAccessException) { }
            return new System.Collections.Generic.List<DisplayProfile>();
        }

        public static void Save(System.Collections.Generic.List<DisplayProfile> profiles)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath + ".new";
            using (var file = File.Create(temp))
                new XmlSerializer(typeof(System.Collections.Generic.List<DisplayProfile>)).Serialize(
                    file,
                    profiles
                );
            if (File.Exists(FilePath))
                File.Replace(temp, FilePath, null);
            else
                File.Move(temp, FilePath);
        }
    }
}
