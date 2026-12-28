using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using EmberRGB;

class HardwareCompatibilityTests
{
    static void Check(bool result, string message)
    {
        if (!result)
            throw new Exception(message);
    }

    static void Text(BinaryWriter writer, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
        writer.Write((ushort)bytes.Length);
        writer.Write(bytes);
    }

    static byte[] Board(int count, string location)
    {
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream))
        {
            w.Write(0u);
            w.Write(0u);
            foreach (
                string s in new[]
                {
                    "ASUS ROG MAXIMUS Z690 HERO",
                    "ASUS",
                    "Fixture",
                    "AULA3-6K75-0309",
                    "",
                    "HID: " + location,
                }
            )
                Text(w, s);
            w.Write((ushort)0);
            w.Write(0u);
            w.Write((ushort)1);
            Text(w, "Addressable RGB Header 1");
            w.Write(1u);
            w.Write(0u);
            w.Write(500u);
            w.Write((uint)count);
            w.Write((ushort)0);
            w.Write((ushort)count);
            for (int i = 0; i < count; i++)
            {
                Text(w, "LED");
                w.Write((uint)i);
            }
            w.Write((ushort)count);
            for (int i = 0; i < count; i++)
                w.Write(0u);
            stream.Position = 0;
            w.Write((uint)stream.Length);
            return stream.ToArray();
        }
    }

    static void HeaderIdentity(string folder)
    {
        var path = Path.Combine(folder, "headers.txt");
        var sizes = new ArgbHeaderSizes(path);
        var configured = OpenRgb.Parse(2, Board(17, "one"));
        var empty = OpenRgb.Parse(4, Board(0, "one"));
        var other = OpenRgb.Parse(2, Board(0, "two"));
        sizes.Remember(configured, 0);
        sizes.Save();
        sizes = new ArgbHeaderSizes(path);
        sizes.Remember(empty, 0);
        sizes.Save();
        Check(
            sizes.Saved(empty, 0) == 17 && sizes.Saved(other, 0) == 0,
            "Counts must survive a new server ID and zero-sized profile, and stay scoped to the controller"
        );
        Check(OpenRgb.CanSizeHeader(configured, empty, 0, 17), "Known empty header");
        Check(
            !OpenRgb.CanSizeHeader(configured, configured, 0, 17),
            "Preserve a populated backend configuration"
        );
        Check(!OpenRgb.CanSizeHeader(configured, other, 0, 17), "Reject a different physical identity");
        Check(
            !OpenRgb.CanSizeHeader(configured, empty, 0, 501)
                && !OpenRgb.CanSizeHeader(configured, empty, 0, 0),
            "Enforce reported header range"
        );
        empty.Version = "New firmware";
        Check(
            !OpenRgb.CanSizeHeader(configured, empty, 0, 17) && sizes.Saved(empty, 0) == 0,
            "Revalidate on changed firmware"
        );
        empty.Version = configured.Version;
        empty.Zones.Add(empty.Zones[0]);
        Check(!OpenRgb.CanSizeHeader(configured, empty, 0, 17), "Ambiguous header name");
        configured.Vendor = "G.Skill";
        configured.Type = 1;
        Check(!configured.Allowed, "A vendor name alone cannot authorize writes");
    }

    static void Serve(TcpListener listener, bool accept, List<uint> commands)
    {
        using (var client = listener.AcceptTcpClient())
        {
            client.ReceiveTimeout = 5000;
            using (var reader = new BinaryReader(client.GetStream()))
            using (var writer = new BinaryWriter(client.GetStream()))
            {
                int count = 0;
                while (true)
                {
                    byte[] magic = reader.ReadBytes(4);
                    if (magic.Length == 0)
                        return;
                    Check(Encoding.ASCII.GetString(magic) == "ORGB", "Expected SDK frame");
                    uint id = reader.ReadUInt32(),
                        cmd = reader.ReadUInt32();
                    var body = reader.ReadBytes(checked((int)reader.ReadUInt32()));
                    commands.Add(cmd);
                    byte[] reply;
                    if (cmd == 40)
                        reply = BitConverter.GetBytes(6u);
                    else if (cmd == 50)
                        continue;
                    else if (cmd == 0)
                        reply = BitConverter.GetBytes(1u);
                    else if (cmd == 1)
                        reply = Board(count, "one");
                    else if (cmd == 1000)
                    {
                        Check(
                            id == 0
                                && body.Length == 8
                                && BitConverter.ToInt32(body, 0) == 0
                                && BitConverter.ToInt32(body, 4) == 17,
                            "Resize must target the identified zone with the exact count"
                        );
                        count = accept ? 17 : 0;
                        continue;
                    }
                    else
                        throw new Exception("Unexpected SDK operation " + cmd);
                    writer.Write(magic);
                    writer.Write(id);
                    writer.Write(cmd);
                    writer.Write((uint)reply.Length);
                    writer.Write(reply);
                    writer.Flush();
                }
            }
        }
    }

    static void SizingReadback(bool accept)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var commands = new List<uint>();
            var server = Task.Run(() => Serve(listener, accept, commands));
            using (var sdk = new OpenRgb(((IPEndPoint)listener.LocalEndpoint).Port))
            {
                sdk.Connect();
                var expected = sdk.Discover().Single();
                try
                {
                    var result = sdk.SizeEmptyHeader(expected, 0, 17);
                    Check(
                        accept && result.Zones[0].Count == 17,
                        "A nonmatching readback cannot confirm an LED count"
                    );
                }
                catch (IOException)
                {
                    if (accept)
                        throw;
                }
            }
            server.GetAwaiter().GetResult();
            Check(
                commands.Count(id => id == 1000) == 1,
                "Send exactly one resize; never retry an unconfirmed write"
            );
        }
        finally
        {
            listener.Stop();
        }
    }

    static void PortablePointers()
    {
        const string container = "02c42a37-0bc0-4ac0-8c97-3d0169a44c10";
        var logitech = new PointingDevice
        {
            Name = "MX Anywhere",
            Instance = "mouse-a",
            Container = container,
            Transport = "Bluetooth",
        };
        var pad = new PointingDevice
        {
            Name = "Precision touchpad",
            Instance = "touch",
            Transport = "I²C",
            Touchpad = true,
        };
        var devices = new PointingInventory(new[] { logitech, pad });
        int batteryReads = 0;
        devices.ReadBluetoothBatteries(id =>
        {
            batteryReads++;
            return 0;
        });
        Check(
            !devices.HasReceiver
                && devices.Heading == "2 pointing devices"
                && devices.Details.Contains("MX Anywhere")
                && devices.Details.Contains("Windows battery 0%")
                && batteryReads == 1,
            "Generic USB/Bluetooth/touchpad labels and actual zero battery"
        );
        devices = new PointingInventory(
            new[]
            {
                logitech,
                new PointingDevice
                {
                    Name = "Second mouse",
                    Instance = "mouse-b",
                    Container = container,
                    Transport = "Bluetooth",
                },
            }
        );
        batteryReads = 0;
        devices.ReadBluetoothBatteries(id =>
        {
            batteryReads++;
            return 42;
        });
        Check(
            batteryReads == 0 && devices.Devices.Length == 2,
            "One receiver can expose several distinct products; do not attribute shared battery"
        );
        Check(
            WindowsPointingDevices.PrecisionPad("HID_DEVICE_SYSTEM_MOUSE\0HID_DEVICE_UP:000D_U:0005")
                && !WindowsPointingDevices.PrecisionPad("HID_DEVICE_UP:000D_U:0004"),
            "Precision touchpad usage only, excluding touchscreen"
        );
        Check(
            Hid.InstanceFromPath(@"\\?\HID#VID_046D&PID_1234#abc#{device}") == @"HID\VID_046D&PID_1234\abc",
            "Match HID product strings to the exact PnP instance"
        );
        int value = 10,
            writes = 0;
        Action<int> write = next =>
        {
            value = next;
            writes++;
        };
        WindowsPointerSpeed.Apply(10, 10, () => value, write);
        WindowsPointerSpeed.Apply(10, 12, () => value, write);
        bool refused = false;
        try
        {
            WindowsPointerSpeed.Apply(10, 11, () => value, write);
        }
        catch (IOException)
        {
            refused = true;
        }
        Check(
            refused && writes == 1 && value == 12,
            "Apply only deliberate Windows speed changes and check for stale settings"
        );
        refused = false;
        try
        {
            WindowsPointerSpeed.Apply(12, 13, () => value, next => { });
        }
        catch (IOException)
        {
            refused = true;
        }
        Check(refused, "Refuse failed Windows speed readback");
    }

    static byte[] Laptop(bool direct, uint colour, string firmware = "1", params string[] zoneNames)
    {
        if (zoneNames.Length == 0)
            zoneNames = new[] { "Keyboard" };
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream))
        {
            w.Write(0u);
            w.Write(5u);
            foreach (
                string s in new[]
                {
                    "Fixture laptop keyboard",
                    "ASUS",
                    "SDK fixture",
                    firmware,
                    "serial",
                    "USB: fixture",
                }
            )
                Text(w, s);
            w.Write((ushort)2);
            w.Write(direct ? 1u : 0u);
            Text(w, "Rainbow");
            foreach (uint field in new uint[9])
                w.Write(field);
            w.Write((ushort)0);
            Text(w, "Direct");
            foreach (uint field in new uint[] { 1, 32, 0, 0, 0, 0, 0, 0, 1 })
                w.Write(field);
            w.Write((ushort)0);
            w.Write((ushort)zoneNames.Length);
            foreach (string zone in zoneNames)
            {
                Text(w, zone);
                w.Write(1u);
                w.Write(1u);
                w.Write(1u);
                w.Write(1u);
                w.Write((ushort)0);
            }
            w.Write((ushort)zoneNames.Length);
            foreach (string zone in zoneNames)
            {
                Text(w, zone + " LED");
                w.Write(0u);
            }
            w.Write((ushort)zoneNames.Length);
            foreach (string zone in zoneNames)
                w.Write(colour);
            stream.Position = 0;
            w.Write((uint)stream.Length);
            return stream.ToArray();
        }
    }

    static void GenericSdk()
    {
        var original = OpenRgb.Parse(1, Laptop(false, 0, "1", "Left", "Right", "Logo"));
        var same = OpenRgb.Parse(7, Laptop(true, 0x010203, "1", "Left", "Right", "Logo"));
        var reordered = OpenRgb.Parse(1, Laptop(false, 0, "1", "Right", "Left", "Logo"));
        var updated = OpenRgb.Parse(1, Laptop(false, 0, "2", "Left", "Right", "Logo"));
        string saved = original.ZoneKey(0);
        Check(
            saved == same.ZoneKey(0) && saved != original.ZoneKey(1),
            "Zone identity survives index, effect and colour changes"
        );
        Check(
            !Enumerable.Range(0, reordered.Zones.Count).Any(index => reordered.ZoneKey(index) == saved)
                && updated.ZoneKey(0) != saved,
            "A reordered layout or changed firmware cannot claim a previously saved target"
        );
        Check(saved != "openrgb:" + original.Key + ":0", "An old generic ordinal key stays unmatched");
        var known = OpenRgb.Parse(0, Board(4, "one"));
        Check(
            known.ZoneKey(0) == "openrgb:" + known.Key + ":0",
            "Preserve keys for previously verified board zones"
        );
        bool refused = false;
        try
        {
            OpenRgb.PrepareZones(original, reordered, new Dictionary<int, uint> { { 2, 0 } }, "Direct");
        }
        catch (IOException)
        {
            refused = true;
        }
        Check(
            refused,
            "Reject a changed layout before writing even if the selected zone kept its name and index"
        );
        var initial = OpenRgb.Parse(0, Laptop(false, 0));
        Check(
            initial.Effect("Static") == "Direct"
                && initial.Effect("Off") == "Direct"
                && initial.Effect("Breathing") == null,
            "Reported per-LED mode enables one-shot colour and Off for an unfamiliar laptop"
        );
        Check(
            OpenRgbLighting
                .AccessReason(initial, new[] { initial, initial }, n => false)
                .Contains("ambiguous"),
            "Ambiguous controller identity"
        );
        Check(
            OpenRgbLighting
                .AccessReason(initial, new[] { initial }, n => n == "LightingService")
                .Contains("ASUS Aura"),
            "Concurrent lighting owner"
        );
        initial.Modes[1].Fields[1] |= 512;
        Check(!initial.Allowed, "Avoid automatically persisted mode");
        initial.Modes[1].Fields[1] = 0;
        Check(!initial.Allowed, "Mode name alone must not enable raw colour frames");
        initial.Modes[1].Fields[1] = 32;
        initial.Vendor = "Robobloq";
        Check(!initial.Allowed, "Ambient strip must retain one writer");
        initial.Vendor = "Other";
        var staticMode = initial.Modes[1];
        staticMode.Name = "Static";
        staticMode.Fields[1] = 64;
        staticMode.Fields[8] = 2;
        staticMode.Fields[4] = 1;
        staticMode.Fields[5] = 1;
        staticMode.Colours = new[] { 0u };
        Check(
            initial.Effect("Off") == "Static",
            "Controller-wide Static can apply black through its explicit palette"
        );
        staticMode.Colours = new uint[0];
        Check(!initial.Allowed, "Read-only if the mode exposes no writable palette");

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var writes = new List<uint>();
            var server = Task.Run(() =>
            {
                using (var client = listener.AcceptTcpClient())
                using (var reader = new BinaryReader(client.GetStream()))
                using (var writer = new BinaryWriter(client.GetStream()))
                {
                    client.ReceiveTimeout = 5000;
                    bool selected = false;
                    uint colour = 0;
                    while (true)
                    {
                        var magic = reader.ReadBytes(4);
                        if (magic.Length == 0)
                            return;
                        uint id = reader.ReadUInt32(),
                            cmd = reader.ReadUInt32();
                        byte[] body = reader.ReadBytes(checked((int)reader.ReadUInt32()));
                        byte[] reply;
                        if (cmd == 40)
                            reply = BitConverter.GetBytes(6u);
                        else if (cmd == 50)
                            continue;
                        else if (cmd == 0)
                            reply = BitConverter.GetBytes(1u);
                        else if (cmd == 1)
                            reply = Laptop(selected, colour);
                        else if (cmd == 1101)
                        {
                            selected = true;
                            writes.Add(cmd);
                            continue;
                        }
                        else if (cmd == 1050)
                        {
                            Check(selected, "Select generic Direct before sending colours");
                            colour = BitConverter.ToUInt32(body, 6);
                            writes.Add(cmd);
                            continue;
                        }
                        else
                            throw new Exception("Unexpected lighting command " + cmd);
                        writer.Write(magic);
                        writer.Write(id);
                        writer.Write(cmd);
                        writer.Write((uint)reply.Length);
                        writer.Write(reply);
                        writer.Flush();
                    }
                }
            });
            using (
                var backend = new OpenRgbLighting(
                    new OpenRgb(((IPEndPoint)listener.LocalEndpoint).Port),
                    null,
                    null,
                    name => false
                )
            )
            {
                backend.DiscoverAsync().GetAwaiter().GetResult();
                Check(
                    backend.Zones.Count == 1
                        && backend.Zones[0].SelectExplicitly
                        && backend.Supports(backend.Zones, "Static"),
                    "Discover generic SDK zone without selecting it"
                );
                Check(writes.Count == 0, "Discovery cannot write lighting");
                backend.ApplyAsync(backend.Zones, 12, 34, 56, 1).GetAwaiter().GetResult();
                Check(backend.Zones.Single().Colour.Hex == "#0C2238", "Generic controller frame readback");
            }
            server.GetAwaiter().GetResult();
            Check(
                writes.SequenceEqual(new uint[] { 1101, 1050 }),
                "A single acknowledged colour change needs no ongoing frame loop"
            );
        }
        finally
        {
            listener.Stop();
        }
    }

    static void CheckPointers()
    {
        var hid = new HidInfo { Vid=0x046d, Pid=0xc123, UsagePage=0xff43, Usage=2, InputLength=20, OutputLength=20 };
        Check(PointerTelemetry.Compatible(hid, "VID_046D&PID_C123"), "HID++ long collection");
        Check(!PointerTelemetry.Compatible(hid, "VID_046D&PID_C124"), "Wrong PID");
        hid.UsagePage = 1;
        Check(!PointerTelemetry.Compatible(hid, "VID_046D&PID_C123"), "Standard collection");
        byte kind = 3, percent = 0;
        bool legacy = false, extended = false, malformedMotion = false;
        Func<byte[],byte[]> exchange = q =>
        {
            Check(q.Length == 20 && q[0] == 17 && (q[3]&15) != 0, "Invalid HID++ request");
            var r = new byte[20];
            Array.Copy(q,r,4);
            switch (q[2]*16 + (q[3]>>4))
            {
                case 1: r[4]=2; r[6]=q[6]; break;
                case 0:
                    switch(q[4]*256+q[5])
                    {
                        case 5: r[4]=1; break;
                        case 0x1004: if(!legacy) r[4]=2; break;
                        case 0x1000: r[4]=5; break;
                        case 0x2201: r[4]=3; break;
                        case 0x8060: r[4]=4; break;
                        case 0x2202: if (extended) r[4]=6; break;
                        case 0x8061: if (extended) r[4]=7; break;
                        default: throw new Exception("Unexpected lookup");
                    }
                    break;
                case 18: r[4]=kind; break;
                case 16: r[4]=3; break;
                case 17: Encoding.ASCII.GetBytes("G99").CopyTo(r,4); break;
                case 32: r[5]=2; break;
                case 33: case 80: r[4]=percent; r[6]=1; break;
                case 50: r[5]=6; r[6]=64; break;
                case 65: r[4]=2; break;
                case 97: r[6]=1; break; // independent Y axis
                case 101: // default X 1600, current Y 800
                    r[4] = malformedMotion ? (byte)1 : (byte)0;
                    r[7]=6; r[8]=64; r[9]=3; r[10]=32;
                    break;
                case 114: r[4]=malformedMotion ? (byte)0xff : (byte)6; break;
                default: throw new Exception("Unexpected HID++ function");
            }
            return r;
        };
        var m = PointerTelemetry.Query(exchange,1,true);
        Check(m.Name=="G99" && m.Percent==0 && m.Charging && m.Dpi==1600 && m.ReportHz==500, "Mouse readings");
        extended = true;
        m = PointerTelemetry.Query(exchange, 1, true);
        Check(m.Dpi == 1600 && m.DpiY == 800 && m.ReportHz == 8000, "Extended DPI and polling rate");
        Check(!PointerTelemetry.Query(exchange, 1, false).ReportHz.HasValue, "Header stays battery-only");
        malformedMotion = true;
        m = PointerTelemetry.Query(exchange, 1, true);
        Check(m.Dpi == 1600 && !m.DpiY.HasValue && m.ReportHz == 500, "Extended telemetry falls back to legacy");
        extended = false;
        percent=101;
        Check(!PointerTelemetry.Query(exchange,1,false).Percent.HasValue,"Invalid charge");
        legacy=true; percent=74;
        Check(PointerTelemetry.Query(exchange,1,false).Percent==74,"Legacy battery");
        kind=0;
        Check(PointerTelemetry.Query(exchange,1,false)==null,"Keyboard response");
        Check(PointerTelemetry.Query(q=>new byte[7],1,false)==null,"Short response");
        Check(PointerTelemetry.Query(q=>{var r=exchange(q);r[1]=2;return r;},1,false)==null,"Wrong receiver slot");
        var receiver = PointerTelemetry.ReadSlots(q =>
        {
            if (q[1] == 0xff || q[1] == 2 || q[1] == 4)
                return null;
            kind = q[1] == 3 ? (byte)0 : (byte)3;
            percent = (byte)(q[1] * 10);
            return exchange(q);
        }, true).ToArray();
        Check(receiver.Select(p => p.Percent).SequenceEqual(new int?[] {10, 50, 60}),
            "Receiver skipped sleeping devices, rejected keyboards and kept slots separate");
        var bluetooth = new PointingInventory(new[] {
            new PointingDevice { Name = "Mouse A", Instance = "BT-A", WindowsBattery = 61 },
            new PointingDevice { Name = "Mouse B", Instance = "BT-B", WindowsBattery = 80 },
            new PointingDevice { Name = "Touchpad", Instance = "PAD", Touchpad = true },
        });
        Check(PointerTelemetry.ReadAll(bluetooth, true).Count == 2
            && PointerTelemetry.Read(bluetooth, false) == null, "Several pointers do not block individual batteries");
        Check(!PointerTelemetry.SameContainer("00000000-0000-0000-ffff-ffffffffffff",
            "00000000-0000-0000-ffff-ffffffffffff"), "System container cannot establish physical identity");
    }

    static int Main()
    {
        CheckPointers();
        string folder = Path.Combine(Path.GetTempPath(), "EmberRGB-Headers-" + Guid.NewGuid().ToString("N"));
        try
        {
            PortablePointers();
            GenericSdk();
            HeaderIdentity(folder);
            SizingReadback(true);
            SizingReadback(false);
            Check(
                LightingOwnership.Conflict(0, 1) == null
                    && LightingOwnership.Conflict(1, 1) != null
                    && LightingOwnership.Conflict(0, 2) != null,
                "Active vendor controller or duplicate OpenRGB instances must block writes"
            );
            Check(
                LightingOwnership.MayStartService(true, 0)
                    && !LightingOwnership.MayStartService(false, 0)
                    && !LightingOwnership.MayStartService(true, 1),
                "Start only a stopped service without a desktop backend"
            );
            using (var corrupt = new MemoryStream(new byte[] { 1, 2, 3 }))
            {
                bool rejected = false;
                try
                {
                    HardwarePackages.Verify(HardwarePackages.PawnIo, "unused", corrupt);
                }
                catch (InvalidDataException)
                {
                    rejected = true;
                }
                Check(rejected, "A damaged prerequisite must be rejected before signature checks or launch");
            }
            var noDevices = new RgbDevice[0];
            var incomplete = new[] { new RgbDevice { Name = "" } };
            var keyboard = new[]
            {
                new RgbDevice { Name = "GMMK Pro", Location = "" },
            };
            Check(
                LightingOwnership.ViaAvailable(noDevices, false, 0)
                    && LightingOwnership.ViaAvailable(noDevices, true, 1),
                "Standalone or explicitly unclaimed VIA"
            );
            Check(
                !LightingOwnership.ViaAvailable(noDevices, false, 1)
                    && !LightingOwnership.ViaAvailable(incomplete, true, 1)
                    && !LightingOwnership.ViaAvailable(keyboard, true, 1),
                "An active SDK of unknown ownership or a listed keyboard must release VIA"
            );
            string image = @"C:\Program Files\OpenRGB\OpenRGB.exe";
            Check(
                OpenRgbService.ExactCommand("\"" + image + "\"", image)
                    && !OpenRgbService.ExactCommand(image, image)
                    && !OpenRgbService.ExactCommand("\"" + image + "\" --other", image)
                    && !OpenRgbService.ExactCommand(@"D:\OpenRGB.exe", image),
                "Only the official MSI service command is accepted"
            );
            Console.WriteLine(
                "PASS: Logitech HID++ telemetry, pointer inventory and speed, Bluetooth attribution, generic SDK discovery, explicit selection and readback, physical header persistence and ownership."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }
}
