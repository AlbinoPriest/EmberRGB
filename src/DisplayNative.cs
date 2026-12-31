using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    public sealed class DisplayMode
    {
        public int Width,
            Height,
            Hertz;

        public override string ToString()
        {
            return Width + " × " + Height + " · " + Hertz + " Hz";
        }

        public bool Matches(DisplayMode other)
        {
            return other != null && Width == other.Width && Height == other.Height && Hertz == other.Hertz;
        }
    }

    public sealed class DisplayScreen
    {
        public string Id,
            DeviceName,
            Name;
        public DisplayMode Current;
        public List<DisplayMode> Modes = new List<DisplayMode>();
        public bool? HdrSupported,
            HdrEnabled,
            HdrActive;
        public bool HdrBlocked;
        internal bool CanToggleHdr
        {
            get { return HdrSupported == true && !HdrBlocked && HdrEnabled.HasValue; }
        }

        internal bool CanTarget(IEnumerable<DisplayScreen> screens)
        {
            return !String.IsNullOrWhiteSpace(Id) && !String.IsNullOrWhiteSpace(DeviceName)
                && screens.Count(s => String.Equals(s.Id, Id, StringComparison.OrdinalIgnoreCase)) == 1
                && screens.Count(s => String.Equals(s.DeviceName, DeviceName, StringComparison.OrdinalIgnoreCase)) == 1;
        }
        internal DisplayNative.Luid Adapter;
        internal uint Target;

        public override string ToString()
        {
            return Name + " · " + DeviceName.Replace("\\\\.\\", "");
        }
    }

    public interface IDisplayBackend
    {
        List<DisplayScreen> Read();
        DisplayBackup Capture();
        void Validate(string id, DisplayMode mode);
        void Apply(string id, DisplayMode mode);
        void SetHdr(string id, bool enabled);
        void Restore(DisplayBackup backup);
    }

    public sealed class DisplayBackup
    {
        public List<DisplayBackupItem> Screens = new List<DisplayBackupItem>();
    }

    public sealed class DisplayBackupItem
    {
        public string Id,
            DeviceName;
        public DisplayNative.DevMode Mode;
        public bool? HdrEnabled;
    }

    public sealed class DisplayNative : IDisplayBackend
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Luid
        {
            public uint Low;
            public int High;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rational
        {
            public uint Numerator,
                Denominator;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Source
        {
            public Luid Adapter;
            public uint Id,
                Mode,
                Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TargetInfo
        {
            public Luid Adapter;
            public uint Id,
                Mode,
                Technology,
                Rotation,
                Scaling;
            public Rational Refresh;
            public uint Scan;

            [MarshalAs(UnmanagedType.Bool)]
            public bool Available;
            public uint Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Path
        {
            public Source Source;
            public TargetInfo Target;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        struct ModeInfo
        {
            [FieldOffset(0)]
            public uint Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public uint Type,
                Size;
            public Luid Adapter;
            public uint Id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SourceName
        {
            public Header Header;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TargetName
        {
            public Header Header;
            public uint Flags,
                Technology;
            public ushort Manufacturer,
                Product;
            public uint Connector;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string Name;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Path;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ColorInfo
        {
            public Header Header;
            public uint Value,
                Encoding,
                Bits,
                ActiveMode;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HdrState
        {
            public Header Header;
            public uint Value;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Device;
            public ushort SpecVersion,
                DriverVersion,
                Size,
                Extra;
            public uint Fields;
            public int X,
                Y;
            public uint Orientation,
                FixedOutput;
            public short Color,
                Duplex,
                YResolution,
                TTOption,
                Collate;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Form;
            public ushort LogPixels;
            public uint Bits,
                Width,
                Height,
                Flags,
                Frequency,
                ICMMethod,
                ICMIntent,
                MediaType,
                Dither,
                Reserved1,
                Reserved2,
                PanningWidth,
                PanningHeight;
        }

        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(
            uint flags,
            ref uint paths,
            [Out] Path[] path,
            ref uint modes,
            [Out] ModeInfo[] mode,
            IntPtr topology
        );

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        static extern int GetSource(ref SourceName value);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        static extern int GetTarget(ref TargetName value);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        static extern int GetColor(ref ColorInfo value);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo")]
        static extern int WriteHdr(ref HdrState value);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettingsEx(string device, int mode, ref DevMode value, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(
            string device,
            ref DevMode value,
            IntPtr window,
            uint flags,
            IntPtr parameter
        );

        static Header Head(uint type, Type value, Luid adapter, uint id)
        {
            return new Header
            {
                Type = type,
                Size = (uint)Marshal.SizeOf(value),
                Adapter = adapter,
                Id = id,
            };
        }

        static DevMode EmptyMode()
        {
            return new DevMode
            {
                Size = (ushort)Marshal.SizeOf(typeof(DevMode)),
                Device = "",
                Form = "",
            };
        }

        static DisplayMode UserMode(DevMode mode)
        {
            return new DisplayMode
            {
                Width = (int)mode.Width,
                Height = (int)mode.Height,
                Hertz = (int)mode.Frequency,
            };
        }

        public List<DisplayScreen> Read()
        {
            for (int retry = 0; retry < 4; retry++)
            {
                uint np,
                    nm;
                int code = GetDisplayConfigBufferSizes(2, out np, out nm);
                if (code != 0)
                    throw new Win32Exception(code);
                var paths = new Path[np];
                var modes = new ModeInfo[nm];
                code = QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero);
                if (code == 122)
                    continue;
                if (code != 0)
                    throw new Win32Exception(code);
                var list = new List<DisplayScreen>();
                foreach (var path in paths.Take((int)np))
                {
                    var source = new SourceName
                    {
                        Header = Head(1, typeof(SourceName), path.Source.Adapter, path.Source.Id),
                    };
                    var target = new TargetName
                    {
                        Header = Head(2, typeof(TargetName), path.Target.Adapter, path.Target.Id),
                    };
                    if (GetSource(ref source) != 0 || GetTarget(ref target) != 0)
                        continue;
                    var current = EmptyMode();
                    if (!EnumDisplaySettingsEx(source.Name, -1, ref current, 0))
                        continue;
                    var screen = new DisplayScreen
                    {
                        Id = target.Path,
                        Name = String.IsNullOrWhiteSpace(target.Name) ? "Display" : target.Name,
                        DeviceName = source.Name,
                        Current = UserMode(current),
                        Adapter = path.Target.Adapter,
                        Target = path.Target.Id,
                    };
                    // INFO_2 separates actual HDR from wide-colour/ACM; legacy advanced-colour is deliberately not treated as HDR.
                    var color = new ColorInfo
                    {
                        Header = Head(15, typeof(ColorInfo), screen.Adapter, screen.Target),
                    };
                    if (GetColor(ref color) == 0)
                    {
                        screen.HdrSupported = (color.Value & 16) != 0;
                        screen.HdrEnabled = (color.Value & 32) != 0;
                        screen.HdrActive = color.ActiveMode == 2;
                        screen.HdrBlocked = (color.Value & 8) != 0;
                    }
                    for (int index = 0; index < 4096; index++)
                    {
                        var mode = EmptyMode();
                        if (!EnumDisplaySettingsEx(source.Name, index, ref mode, 0))
                            break;
                        if (mode.Bits != current.Bits || mode.Frequency < 20 || (mode.Flags & 2) != 0)
                            continue;
                        var candidate = UserMode(mode);
                        if (!screen.Modes.Any(m => m.Matches(candidate)))
                            screen.Modes.Add(candidate);
                    }
                    screen.Modes = screen
                        .Modes.OrderByDescending(m => m.Width)
                        .ThenByDescending(m => m.Height)
                        .ThenByDescending(m => m.Hertz)
                        .ToList();
                    list.Add(screen);
                }
                return list;
            }
            throw new InvalidOperationException("Displays are changing. Wait a moment, then refresh.");
        }

        DisplayScreen Resolve(string id)
        {
            var screens = Read();
            var matches = screens
                .Where(s => String.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
                throw new InvalidOperationException(
                    "That display is disconnected or its identity is ambiguous. Refresh displays."
                );
            if (screens.Count(s => s.DeviceName == matches[0].DeviceName) != 1)
                throw new InvalidOperationException(
                    "Independent display changes are unavailable for duplicated screens. Use Extend in Windows first."
                );
            return matches[0];
        }

        public DisplayBackup Capture()
        {
            var result = new DisplayBackup();
            foreach (var screen in Read())
            {
                var mode = EmptyMode();
                if (!EnumDisplaySettingsEx(screen.DeviceName, -1, ref mode, 0))
                    throw new InvalidOperationException("Could not snapshot all displays.");
                result.Screens.Add(
                    new DisplayBackupItem
                    {
                        Id = screen.Id,
                        DeviceName = screen.DeviceName,
                        Mode = mode,
                        HdrEnabled = screen.HdrEnabled,
                    }
                );
            }
            return result;
        }

        DevMode Candidate(DisplayScreen screen, DisplayMode mode)
        {
            if (!screen.Modes.Any(m => m.Matches(mode)))
                throw new InvalidOperationException(
                    "This mode is no longer advertised by Windows for the selected display."
                );
            var value = EmptyMode();
            if (!EnumDisplaySettingsEx(screen.DeviceName, -1, ref value, 0))
                throw new InvalidOperationException("Could not read the current display mode.");
            value.Width = (uint)mode.Width;
            value.Height = (uint)mode.Height;
            value.Frequency = (uint)mode.Hertz;
            value.Fields |= 0x580000;
            return value;
        }

        public void Validate(string id, DisplayMode mode)
        {
            var screen = Resolve(id);
            var value = Candidate(screen, mode);
            Check(ChangeDisplaySettingsEx(screen.DeviceName, ref value, IntPtr.Zero, 2, IntPtr.Zero));
        }

        public void Apply(string id, DisplayMode mode)
        {
            var screen = Resolve(id);
            var value = Candidate(screen, mode);
            Check(ChangeDisplaySettingsEx(screen.DeviceName, ref value, IntPtr.Zero, 0, IntPtr.Zero));
            var actual = Resolve(id);
            if (!actual.Current.Matches(mode))
                throw new InvalidOperationException("Windows did not retain the requested mode.");
        }

        public void SetHdr(string id, bool enabled)
        {
            var screen = Resolve(id);
            if (!screen.CanToggleHdr)
                throw new InvalidOperationException(
                    "Windows does not expose an available HDR control for this display."
                );
            var state = new HdrState
            {
                Header = Head(16, typeof(HdrState), screen.Adapter, screen.Target),
                Value = enabled ? 1u : 0u,
            };
            int code = WriteHdr(ref state);
            if (code != 0)
                throw new Win32Exception(code);
            var actual = Resolve(id);
            if (actual.HdrEnabled != enabled)
                throw new InvalidOperationException("Windows did not confirm the requested HDR state.");
        }

        public void Restore(DisplayBackup backup)
        {
            var failures = new List<string>();
            var available = Read();
            foreach (var item in backup.Screens)
            {
                try
                {
                    var screen = available.SingleOrDefault(s =>
                        String.Equals(s.Id, item.Id, StringComparison.OrdinalIgnoreCase)
                    );
                    if (screen == null)
                        continue;
                    var value = item.Mode;
                    Check(ChangeDisplaySettingsEx(screen.DeviceName, ref value, IntPtr.Zero, 0, IntPtr.Zero));
                }
                catch (Exception e)
                {
                    failures.Add(e.Message);
                }
            }
            foreach (var item in backup.Screens)
            {
                try
                {
                    var screen = Read()
                        .SingleOrDefault(s =>
                            String.Equals(s.Id, item.Id, StringComparison.OrdinalIgnoreCase)
                        );
                    if (
                        screen != null
                        && item.HdrEnabled.HasValue
                        && screen.HdrEnabled.HasValue
                        && screen.HdrEnabled != item.HdrEnabled
                    )
                        SetHdr(screen.Id, item.HdrEnabled.Value);
                }
                catch (Exception e)
                {
                    failures.Add(e.Message);
                }
            }
            if (failures.Count > 0)
                throw new InvalidOperationException(
                    "Some display settings could not be restored: " + String.Join(" ", failures)
                );
        }

        static void Check(int code)
        {
            if (code != 0)
                throw new InvalidOperationException(
                    "Windows rejected the display change ("
                        + code
                        + "). Your previous configuration will be restored."
                );
        }
    }
}
