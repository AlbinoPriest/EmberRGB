using System;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    // PKEY_Devices_BatteryLife in propkey.h is a byte percentage. Ask Windows
    // about one physical pointing-device container and leave the radio untouched.
    internal static class WindowsPointerBattery
    {
        static readonly Guid BatteryFormat = new Guid("49cd1f76-5626-4b17-a4e8-18b4aa1a2213");
        static readonly Guid SystemContainer = new Guid("00000000-0000-0000-ffff-ffffffffffff");
        const uint BatteryLifeId = 10,
            ByteType = 3,
            DeviceContainer = 2;

        [StructLayout(LayoutKind.Sequential)]
        struct Key
        {
            public Guid Format;
            public uint Id,
                Store;
            public IntPtr Locale;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Property
        {
            public Key Key;
            public uint Type,
                Size;
            public IntPtr Data;
        }

        [
            DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern int DevGetObjectProperties(
            uint objectType,
            string id,
            uint flags,
            uint requested,
            ref Key key,
            out uint count,
            out IntPtr properties
        );

        [
            DllImport("cfgmgr32.dll", ExactSpelling = true),
            DefaultDllImportSearchPaths(DllImportSearchPath.System32)
        ]
        static extern void DevFreeObjectProperties(uint count, IntPtr properties);

        internal static int? Read(string container)
        {
            Guid physical;
            if (
                !Guid.TryParse(container, out physical)
                || physical == Guid.Empty
                || physical == SystemContainer
            )
                return null;
            var request = new Key { Format = BatteryFormat, Id = BatteryLifeId };
            IntPtr list = IntPtr.Zero;
            uint count = 0;
            try
            {
                if (
                    DevGetObjectProperties(
                        DeviceContainer,
                        physical.ToString("B"),
                        0,
                        1,
                        ref request,
                        out count,
                        out list
                    ) < 0
                    || list == IntPtr.Zero
                    || count != 1
                )
                    return null;
                var result = (Property)Marshal.PtrToStructure(list, typeof(Property));
                if (
                    result.Key.Format != BatteryFormat
                    || result.Key.Id != BatteryLifeId
                    || result.Key.Store != 0
                    || result.Type != ByteType
                    || result.Size != 1
                    || result.Data == IntPtr.Zero
                )
                    return null;
                int value = Marshal.ReadByte(result.Data);
                return value <= 100 ? (int?)value : null;
            }
            catch (EntryPointNotFoundException)
            {
                return null;
            }
            catch (DllNotFoundException)
            {
                return null;
            }
            finally
            {
                if (list != IntPtr.Zero)
                    DevFreeObjectProperties(count, list);
            }
        }
    }
}
