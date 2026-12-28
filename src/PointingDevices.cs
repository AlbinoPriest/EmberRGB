using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace EmberRGB
{
    internal sealed partial class PointingDevice
    {
        internal string Name,
            Transport,
            Instance,
            Container,
            Product;
        internal bool Touchpad,
            ViperReceiver;
        internal int? WindowsBattery;
        internal string Caption
        {
            get
            {
                return Name
                    + (String.IsNullOrEmpty(Product) || Product == Name ? "" : " · " + Product)
                    + (String.IsNullOrEmpty(Transport) ? "" : " · " + Transport)
                    + (WindowsBattery.HasValue ? " · Windows battery " + WindowsBattery.Value + "%" : "");
            }
        }
    }

    internal sealed class PointingInventory
    {
        internal readonly PointingDevice[] Devices;
        internal readonly string Error;
        readonly HashSet<string> unambiguousBatteries;

        internal PointingInventory(IEnumerable<PointingDevice> devices, string error = null)
        {
            Error = error;
            // Precision pads may expose both mouse and digitizer collections in one physical container.
            // Windows' shared system container is not a physical device identifier.
            var discovered = devices.ToArray();
            unambiguousBatteries = new HashSet<string>(
                discovered
                    .GroupBy(d => PhysicalKey(d), StringComparer.OrdinalIgnoreCase)
                    .Where(group =>
                        group.Select(d => d.Instance).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
                    )
                    .Select(group => group.Key),
                StringComparer.OrdinalIgnoreCase
            );
            Devices = discovered
                .GroupBy(d => PhysicalKey(d), StringComparer.OrdinalIgnoreCase)
                .SelectMany(group =>
                {
                    // A receiver can represent several mice. Collapse duplicate descriptions, preserving distinct products.
                    var items = group
                        .GroupBy(
                            d => d.Touchpad + "|" + d.Name + "|" + d.Product,
                            StringComparer.OrdinalIgnoreCase
                        )
                        .Select(names => names.First())
                        .ToArray();
                    return items.Where(d =>
                        d.Touchpad || !items.Any(other => other.Touchpad && other.Name == d.Name)
                    );
                })
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }

        static string PhysicalKey(PointingDevice d)
        {
            Guid id;
            if (
                Guid.TryParse(d.Container, out id)
                && id != Guid.Empty
                && id != new Guid("00000000-0000-0000-ffff-ffffffffffff")
            )
                return "container:" + id;
            return "node:" + d.Instance;
        }

        internal void ReadBluetoothBatteries(Func<string, int?> read)
        {
            foreach (var device in Devices)
                device.WindowsBattery = null;
            foreach (var group in Devices.GroupBy(d => PhysicalKey(d), StringComparer.OrdinalIgnoreCase))
            {
                if (
                    !group.Key.StartsWith("container:", StringComparison.Ordinal)
                    || group.Count() != 1
                    || !unambiguousBatteries.Contains(group.Key)
                )
                    continue;
                var device = group.First();
                if (device.Touchpad || device.ViperReceiver || device.Transport != "Bluetooth")
                    continue;
                int? value = read(device.Container);
                if (value >= 0 && value <= 100)
                    device.WindowsBattery = value;
            }
        }

        internal bool HasReceiver
        {
            get { return Devices.Any(d => d.ViperReceiver); }
        }
        internal string Heading
        {
            get
            {
                return Devices.Length == 1 ? Devices[0].Name
                    : Devices.Length > 1 ? Devices.Length + " pointing devices"
                    : "Pointing devices";
            }
        }
        internal string Details
        {
            get { return String.Join("\n", Devices.Select(d => d.Caption)); }
        }
    }

    internal static partial class WindowsPointingDevices
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DeviceInfo
        {
            public int Size;
            public Guid Class;
            public uint Node;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey
        {
            public Guid Format;
            public uint Id;

            public PropertyKey(string format, uint id)
            {
                Format = new Guid(format);
                Id = id;
            }
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid cls, string enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInfo device);

        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int CM_Get_DevNode_PropertyW(
            uint node,
            ref PropertyKey key,
            out uint type,
            byte[] buffer,
            ref uint size,
            uint flags
        );

        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_Parent(out uint parent, uint child, uint flags);

        const string DeviceProperties = "a45c254e-df1c-4efd-8020-67d146a850e0";
        static readonly PropertyKey Friendly = new PropertyKey(DeviceProperties, 14),
            Description = new PropertyKey(DeviceProperties, 2),
            Compatible = new PropertyKey(DeviceProperties, 4),
            HardwareIds = new PropertyKey(DeviceProperties, 3),
            BusName = new PropertyKey("540b947e-8b40-45bc-a8a2-6a0b894cbda2", 4),
            Instance = new PropertyKey("78c34fc8-104a-4aca-9ea4-524d52996e57", 256),
            Container = new PropertyKey("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int CM_Locate_DevNodeW(out uint node, string instance, uint flags);

        internal static string HidContainer(HidInfo hid)
        {
            uint node;
            return CM_Locate_DevNodeW(out node, Hid.InstanceFromPath(hid.Path), 0) == 0
                ? Property(node, Container) : null;
        }

        internal static string UsbHardwareNode(string instance)
        {
            uint node;
            if (CM_Locate_DevNodeW(out node, instance, 0) != 0)
                return null;
            for (int depth = 0; depth < 8; ++depth)
            {
                var id = Property(node, Instance);
                if (id != null && id.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase)
                    && id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) < 0)
                    return id;
                uint parent;
                if (CM_Get_Parent(out parent, node, 0) != 0)
                    break;
                node = parent;
            }
            return null;
        }

        static string Property(uint node, PropertyKey key)
        {
            uint size = 0,
                type;
            CM_Get_DevNode_PropertyW(node, ref key, out type, null, ref size, 0);
            if (size == 0 || size > 32768)
                return null;
            var data = new byte[size];
            if (CM_Get_DevNode_PropertyW(node, ref key, out type, data, ref size, 0) != 0)
                return null;
            if (type == 13 && size == 16)
                return new Guid(data).ToString();
            if (type != 18 && type != 0x2012)
                return null;
            return Encoding.Unicode.GetString(data, 0, (int)size).TrimEnd('\0');
        }

        static bool Contains(string value, string token)
        {
            return (value ?? "").IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool PrecisionPad(string compatible)
        {
            return (compatible ?? "")
                .Split('\0')
                .Any(id =>
                    String.Equals(id, "HID_DEVICE_UP:000D_U:0005", StringComparison.OrdinalIgnoreCase)
                );
        }

        static void Enumerate(Guid cls, bool digitizers, List<PointingDevice> result)
        {
            IntPtr set = SetupDiGetClassDevs(ref cls, null, IntPtr.Zero, 2);
            if (set == new IntPtr(-1))
                throw new Win32Exception();
            try
            {
                for (uint index = 0; ; index++)
                {
                    var info = new DeviceInfo { Size = Marshal.SizeOf(typeof(DeviceInfo)) };
                    if (!SetupDiEnumDeviceInfo(set, index, ref info))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 259)
                            break;
                        throw new Win32Exception(error);
                    }
                    bool pad = PrecisionPad(Property(info.Node, Compatible));
                    if (digitizers && !pad)
                        continue;
                    string instance = Property(info.Node, Instance);
                    if (String.IsNullOrEmpty(instance))
                        continue;
                    string bus = Property(info.Node, BusName),
                        friendly = Property(info.Node, Friendly),
                        desc = Property(info.Node, Description);
                    string container = Property(info.Node, Container);
                    string transport = null;
                    uint node = info.Node;
                    // Read only Windows metadata. Bus-reported names on the physical parent often identify
                    // a mouse whose class driver describes the child simply as "HID-compliant mouse".
                    for (int depth = 0; depth < 6; depth++)
                    {
                        string id = Property(node, Instance) ?? "";
                        if (id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
                        {
                            transport = "Bluetooth";
                        }
                        else if (
                            transport == null
                            && id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)
                        )
                            transport = "USB";
                        else if (
                            transport == null
                            && id.StartsWith("I2C\\", StringComparison.OrdinalIgnoreCase)
                        )
                            transport = "I²C";
                        uint parent;
                        if (CM_Get_Parent(out parent, node, 0) != 0)
                            break;
                        string parentId = Property(parent, Instance) ?? "";
                        if (
                            !String.IsNullOrEmpty(container)
                            && String.Equals(
                                container,
                                Property(parent, Container),
                                StringComparison.OrdinalIgnoreCase
                            )
                            && (
                                parentId.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase)
                                || parentId.StartsWith("BTHLEDEVICE\\", StringComparison.OrdinalIgnoreCase)
                                || parentId.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase)
                            )
                        )
                        {
                            if (String.IsNullOrWhiteSpace(bus))
                                bus = Property(parent, BusName) ?? Property(parent, Friendly);
                        }
                        if (transport != null)
                            break;
                        node = parent;
                    }
                    string name =
                        new[] { bus, friendly, desc }.FirstOrDefault(s => !String.IsNullOrWhiteSpace(s))
                        ?? (pad ? "Touchpad" : "Mouse");
                    if (pad && !Contains(name, "touchpad") && !Contains(name, "trackpad"))
                        name += " (touchpad)";
                    string ids = Property(info.Node, HardwareIds);
                    result.Add(
                        new PointingDevice
                        {
                            Name = name,
                            Transport = transport,
                            Instance = instance,
                            Container = container,
                            Touchpad = pad,
                            ViperReceiver =
                                Contains(instance, "VID_1532&PID_00C1") || Contains(ids, "VID_1532&PID_00C1"),
                        }
                    );
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        internal static PointingInventory Read()
        {
            var devices = new List<PointingDevice>();
            try
            {
                Enumerate(new Guid("4d36e96f-e325-11ce-bfc1-08002be10318"), false, devices);
                Enumerate(new Guid("745a17a0-74d3-11d0-b6fe-00a0c90f57da"), true, devices);
                if (devices.Count > 0)
                {
                    var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (
                        var hid in Hid.PointingProducts(
                            new HashSet<string>(
                                devices.Select(d => d.Instance),
                                StringComparer.OrdinalIgnoreCase
                            )
                        )
                    )
                    {
                        string instance = Hid.InstanceFromPath(hid.Path);
                        if (!String.IsNullOrWhiteSpace(hid.Product) && instance != null)
                            names[instance] = hid.Product.Trim();
                    }
                    foreach (var dev in devices)
                    {
                        string product;
                        if (!names.TryGetValue(dev.Instance, out product))
                            continue;
                        dev.Product = product;
                        if (
                            !dev.Touchpad
                            && (
                                dev.Name.StartsWith("HID-compliant", StringComparison.OrdinalIgnoreCase)
                                || dev.Name.Equals("Mouse", StringComparison.OrdinalIgnoreCase)
                                || dev.Name.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase)
                            )
                        )
                            dev.Name = product;
                    }
                }
                var inventory = new PointingInventory(devices);
                inventory.ReadBluetoothBatteries(WindowsPointerBattery.Read);
                return inventory;
            }
            catch (Win32Exception e)
            {
                return new PointingInventory(devices, e.Message);
            }
        }
    }

    internal static class WindowsPointerSpeed
    {
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool Get(uint action, uint param, out int speed, uint flags);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool Set(uint action, uint param, IntPtr speed, uint flags);

        internal static int Read()
        {
            int value;
            if (!Get(0x70, 0, out value, 0))
                throw new Win32Exception();
            if (value < 1 || value > 20)
                throw new InvalidDataException("Windows returned an unknown pointer speed.");
            return value;
        }

        internal static void Apply(int displayed, int target, Func<int> read, Action<int> write)
        {
            if (target < 1 || target > 20)
                throw new ArgumentOutOfRangeException("target");
            int current = read();
            if (current == target)
                return;
            if (current != displayed)
                throw new IOException(
                    "Pointer speed changed in Windows. Review the current value before applying."
                );
            write(target);
            if (read() != target)
                throw new IOException("Windows did not confirm the new pointer speed.");
        }

        internal static void Write(int value)
        {
            if (!Set(0x71, 0, new IntPtr(value), 3))
                throw new Win32Exception();
        }
    }
}
