using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    public sealed class HidInfo
    {
        public string Path,
            Product,
            Manufacturer;
        public ushort Vid,
            Pid,
            Release,
            UsagePage,
            Usage,
            InputLength,
            OutputLength,
            FeatureLength;

        public override string ToString()
        {
            return String.Format(
                "{0:X4}:{1:X4} release={2:X4} usage={3:X4}:{4:X4} in/out/feature={5}/{6}/{7} {8} | {9}",
                Vid,
                Pid,
                Release,
                UsagePage,
                Usage,
                InputLength,
                OutputLength,
                FeatureLength,
                Manufacturer,
                Product
            );
        }
    }

    public static class Hid
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Interface
        {
            public int Size;
            public Guid Class;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Attributes
        {
            public int Size;
            public ushort Vendor,
                Product,
                Version;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Caps
        {
            public ushort Usage,
                Page,
                Input,
                Output,
                Feature;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort Link,
                InButtons,
                InValues,
                InIndices,
                OutButtons,
                OutValues,
                OutIndices,
                FeatureButtons,
                FeatureValues,
                FeatureIndices;
        }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr set,
            IntPtr dev,
            ref Guid guid,
            uint index,
            ref Interface data
        );

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr set,
            ref Interface data,
            IntPtr detail,
            uint size,
            out uint required,
            IntPtr dev
        );

        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(
            string path,
            uint access,
            uint share,
            IntPtr security,
            uint creation,
            uint flags,
            IntPtr template
        );

        [DllImport("hid.dll")]
        static extern bool HidD_GetAttributes(SafeFileHandle file, ref Attributes attributes);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetProductString(SafeFileHandle file, byte[] data, int length);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetManufacturerString(SafeFileHandle file, byte[] data, int length);

        [DllImport("hid.dll")]
        static extern bool HidD_GetPreparsedData(SafeFileHandle file, out IntPtr data);

        [DllImport("hid.dll")]
        static extern bool HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr data, out Caps caps);

        public static List<HidInfo> Enumerate()
        {
            return Enumerate(null);
        }

        public static List<HidInfo> Enumerate(ushort vendor)
        {
            return Enumerate("vid_" + vendor.ToString("X4") + "&");
        }

        public static List<HidInfo> Enumerate(ushort vendor, ushort product)
        {
            return Enumerate("vid_" + vendor.ToString("X4") + "&pid_" + product.ToString("X4"));
        }

        internal static string InstanceFromPath(string path)
        {
            if (String.IsNullOrEmpty(path) || !path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return null;
            int suffix = path.LastIndexOf("#{", StringComparison.Ordinal);
            return suffix > 4 ? path.Substring(4, suffix - 4).Replace('#', '\\') : null;
        }

        internal static List<HidInfo> PointingProducts(HashSet<string> instances)
        {
            return Enumerate(null, instances);
        }

        static List<HidInfo> Enumerate(string id, HashSet<string> instances = null)
        {
            var result = new List<HidInfo>();
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 18);
            if (set == new IntPtr(-1))
                throw new Win32Exception();
            try
            {
                for (uint i = 0; ; i++)
                {
                    var data = new Interface();
                    data.Size = Marshal.SizeOf(data);
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data))
                    {
                        if (Marshal.GetLastWin32Error() == 259)
                            break;
                        throw new Win32Exception();
                    }
                    uint length;
                    SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out length, IntPtr.Zero);
                    // An interface can disappear between enumeration and the buffer-size query.
                    if (length < 8 || length > 65536)
                        continue;
                    IntPtr detail = Marshal.AllocHGlobal((int)length);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (
                            !SetupDiGetDeviceInterfaceDetail(
                                set,
                                ref data,
                                detail,
                                length,
                                out length,
                                IntPtr.Zero
                            )
                        )
                            continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (
                            path == null
                            || (id != null && path.IndexOf(id, StringComparison.OrdinalIgnoreCase) < 0)
                        )
                            continue;
                        if (instances != null && !instances.Contains(InstanceFromPath(path)))
                            continue;
                        using (var file = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                        {
                            if (file.IsInvalid)
                                continue;
                            var a = new Attributes();
                            a.Size = Marshal.SizeOf(a);
                            if (!HidD_GetAttributes(file, ref a))
                                continue;
                            var info = new HidInfo
                            {
                                Path = path,
                                Vid = a.Vendor,
                                Pid = a.Product,
                                Release = a.Version,
                            };
                            byte[] buffer = new byte[256];
                            if (HidD_GetProductString(file, buffer, buffer.Length))
                                info.Product = Encoding.Unicode.GetString(buffer).TrimEnd('\0');
                            Array.Clear(buffer, 0, buffer.Length);
                            if (HidD_GetManufacturerString(file, buffer, buffer.Length))
                                info.Manufacturer = Encoding.Unicode.GetString(buffer).TrimEnd('\0');
                            IntPtr pp;
                            if (HidD_GetPreparsedData(file, out pp))
                            {
                                try
                                {
                                    Caps c;
                                    if (HidP_GetCaps(pp, out c) == 0x110000)
                                    {
                                        info.Usage = c.Usage;
                                        info.UsagePage = c.Page;
                                        info.InputLength = c.Input;
                                        info.OutputLength = c.Output;
                                        info.FeatureLength = c.Feature;
                                    }
                                }
                                finally
                                {
                                    HidD_FreePreparsedData(pp);
                                }
                            }
                            result.Add(info);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            return result;
        }

        public static FileStream OpenExclusive(HidInfo info)
        {
            return OpenStream(
                info,
                0,
                "Cannot obtain exclusive lighting access. Close competing lighting software."
            );
        }

        internal static FileStream OpenSharedMonitoring(HidInfo info)
        {
            return OpenStream(info, 3, "Cannot open the shared monitoring endpoint.");
        }

        static FileStream OpenStream(HidInfo info, uint sharing, string errorMessage)
        {
            var handle = CreateFile(info.Path, 0xC0000000, sharing, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error, errorMessage);
            }
            // Disable FileStream buffering: a HID command must reach the device immediately.
            return new FileStream(handle, FileAccess.ReadWrite, 1, true);
        }
    }
}
