// SPDX-License-Identifier: GPL-2.0-or-later
// Implements the public OpenRGB SDK v2 wire format (compatible with server v6).
// Format reference: OpenRGB NetworkProtocol and RGBController serializers.
// Copyright OpenRGB contributors; see THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace EmberRGB
{
    public sealed class RgbMode
    {
        public string Name;
        public uint[] Fields;
        public uint[] Colours;
    }

    public sealed class RgbZone
    {
        public string Name;
        public int Start,
            Count;
        public uint Minimum,
            Maximum;
    }

    public sealed class RgbDevice
    {
        public uint Id,
            Type,
            Active;
        public string Name,
            Vendor,
            Description,
            Version,
            Serial,
            Location,
            Key;
        internal string LayoutFingerprint;

        internal string ZoneKey(int index)
        {
            string suffix = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (VerifiedBoard || VerifiedMemory)
                return "openrgb:" + Key + ":" + suffix;
            if (String.IsNullOrEmpty(LayoutFingerprint))
                throw new IOException("The controller layout is unavailable.");
            return "openrgb:" + Key + ":layout1:" + LayoutFingerprint + ":" + suffix;
        }

        internal bool SameLayout(RgbDevice other)
        {
            if (VerifiedBoard || VerifiedMemory)
                return VerifiedBoard == other.VerifiedBoard && VerifiedMemory == other.VerifiedMemory;
            return LayoutFingerprint != null && LayoutFingerprint == other.LayoutFingerprint;
        }

        public readonly List<RgbMode> Modes = new List<RgbMode>();
        public readonly List<RgbZone> Zones = new List<RgbZone>();
        public uint[] Colours;
        public string DisplayName
        {
            get
            {
                if (VerifiedMemory)
                {
                    var location = Location ?? "";
                    int address = location.LastIndexOf("0x", StringComparison.Ordinal);
                    return Name + " · " + (address >= 0 ? location.Substring(address) : Key);
                }
                return (Name ?? "Unnamed controller")
                    .Replace("ASUS ROG STRIX GeForce RTX 4080 Gaming", "ROG Strix RTX 4080")
                    .Replace("ASUS ROG MAXIMUS Z690 HERO", "ROG Maximus Z690 Hero");
            }
        }
        public bool Incomplete
        {
            get { return String.IsNullOrWhiteSpace(Name) && Zones.Count == 0; }
        }
        public bool VerifiedBoard
        {
            get
            {
                return Type == 0
                    && Vendor == "ASUS"
                    && String.Equals(Name, "ASUS ROG MAXIMUS Z690 HERO", StringComparison.OrdinalIgnoreCase);
            }
        }
        public bool VerifiedMemory
        {
            get { return Type == 1 && Vendor == "ENE" && Name == "ENE DRAM" && Version == "AUDA0-E6K5-0101"; }
        }
        internal bool AmbientOwned
        {
            get
            {
                return ((Name ?? "") + " " + (Vendor ?? "")).IndexOf(
                        "Robobloq",
                        StringComparison.OrdinalIgnoreCase
                    ) >= 0
                    || (Location ?? "").IndexOf("vid_1a86&pid_fe07", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        internal RgbMode StaticCapability()
        {
            if (
                AmbientOwned
                || String.IsNullOrWhiteSpace(Name)
                || (String.IsNullOrWhiteSpace(Location) && String.IsNullOrWhiteSpace(Serial))
                || !Zones.Any(z => z.Count > 0)
            )
                return null;
            foreach (string label in new[] { "Direct", "Static" })
            {
                var matches = Modes
                    .Where(m => String.Equals(m.Name, label, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (matches.Length != 1)
                    continue;
                var mode = matches[0];
                var fields = mode.Fields;
                if (fields == null || fields.Length != 9 || (fields[1] & 512) != 0)
                    continue;
                if (fields[8] == 1 && (fields[1] & 32) != 0)
                    return mode;
                if (
                    label == "Static"
                    && fields[8] == 2
                    && (fields[1] & 64) != 0
                    && mode.Colours != null
                    && mode.Colours.Length > 0
                    && mode.Colours.Length >= fields[4]
                    && mode.Colours.Length <= fields[5]
                )
                    return mode;
            }
            return null;
        }

        public bool Allowed
        {
            get { return !AmbientOwned && (VerifiedBoard || VerifiedMemory || StaticCapability() != null); }
        }

        internal string Effect(string requested)
        {
            if (!Allowed)
                return null;
            if (VerifiedBoard)
                return (requested == "Off" || requested == "Static") && Modes.Any(m => m.Name == "Direct")
                    ? "Direct"
                    : null;
            if (VerifiedMemory && Modes.Any(m => m.Name == requested))
                return requested;
            var mode = StaticCapability();
            return mode != null && (requested == "Off" || requested == "Static") ? mode.Name : null;
        }

        public bool IsAddressableHeader(int index)
        {
            if (!VerifiedBoard || index < 0 || index >= Zones.Count || String.IsNullOrEmpty(Location))
                return false;
            var zone = Zones[index];
            return zone.Minimum == 0
                && zone.Maximum > 0
                && zone.Maximum <= 500
                && zone.Name != null
                && zone.Name.StartsWith("Addressable RGB Header ", StringComparison.Ordinal)
                && Zones.Count(other => other.Name == zone.Name) == 1;
        }
    }

    public sealed class OpenRgb : IDisposable
    {
        TcpClient client;
        NetworkStream stream;
        public uint ServerVersion { get; private set; }
        readonly int port;

        public OpenRgb()
            : this(6742) { }

        internal OpenRgb(int port)
        {
            this.port = port;
        }

        internal bool IsConnected
        {
            get
            {
                try
                {
                    var socket = client == null ? null : client.Client;
                    return socket != null && (!socket.Poll(0, SelectMode.SelectRead) || socket.Available > 0);
                }
                catch (SocketException)
                {
                    return false;
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            }
        }

        public void Connect()
        {
            client = new TcpClient();
            var connect = client.ConnectAsync("127.0.0.1", port);
            if (!connect.Wait(3000))
            {
                Dispose();
                throw new IOException(
                    "OpenRGB's local SDK is unavailable. Start its service or enable the SDK server on 127.0.0.1:6742."
                );
            }
            connect.GetAwaiter().GetResult();
            client.NoDelay = true;
            client.ReceiveTimeout = 3000;
            client.SendTimeout = 3000;
            stream = client.GetStream();
            Send(0, 40, BitConverter.GetBytes((uint)2));
            ServerVersion = BitConverter.ToUInt32(Receive(0, 40), 0);
            if (ServerVersion < 2)
                throw new IOException("OpenRGB SDK version 2 or later is required.");
            Send(0, 50, Encoding.UTF8.GetBytes("EmberRGB\0"));
        }

        void Send(uint device, uint command, byte[] body)
        {
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(Encoding.ASCII.GetBytes("ORGB"));
                w.Write(device);
                w.Write(command);
                w.Write((uint)body.Length);
                w.Write(body);
                var p = m.ToArray();
                stream.Write(p, 0, p.Length);
            }
        }

        byte[] Exact(int length)
        {
            byte[] b = new byte[length];
            int p = 0;
            while (p < length)
            {
                int n = stream.Read(b, p, length - p);
                if (n == 0)
                    throw new IOException("OpenRGB disconnected.");
                p += n;
            }
            return b;
        }

        byte[] Receive(uint device, uint command)
        {
            for (int i = 0; i < 128; i++)
            {
                var h = Exact(16);
                if (Encoding.ASCII.GetString(h, 0, 4) != "ORGB")
                    throw new IOException("Invalid OpenRGB header.");
                uint length = BitConverter.ToUInt32(h, 12);
                if (length > 4 * 1024 * 1024)
                    throw new IOException("OpenRGB packet exceeds the size limit.");
                var b = Exact((int)length);
                if (BitConverter.ToUInt32(h, 8) == command && BitConverter.ToUInt32(h, 4) == device)
                    return b;
            }
            throw new IOException("OpenRGB did not return the requested data.");
        }

        public List<RgbDevice> Discover()
        {
            Send(0, 0, new byte[0]);
            var data = Receive(0, 0);
            if (data.Length != 4)
                throw new IOException("Invalid controller count.");
            uint count = BitConverter.ToUInt32(data, 0);
            if (count > 128)
                throw new IOException("Too many OpenRGB controllers.");
            var devices = new List<RgbDevice>();
            for (uint i = 0; i < count; i++)
                devices.Add(ReadDevice(i));
            return devices;
        }

        public RgbDevice ReadDevice(uint id)
        {
            Send(id, 1, BitConverter.GetBytes((uint)2));
            return Parse(id, Receive(id, 1));
        }

        static string Text(BinaryReader r)
        {
            int length = r.ReadUInt16();
            if (length < 1 || length > 16384 || length > r.BaseStream.Length - r.BaseStream.Position)
                throw new IOException("Invalid OpenRGB string.");
            byte[] b = r.ReadBytes(length);
            if (b[length - 1] != 0)
                throw new IOException("Unterminated OpenRGB string.");
            return Encoding.UTF8.GetString(b, 0, length - 1);
        }

        public static RgbDevice Parse(uint id, byte[] data)
        {
            using (var m = new MemoryStream(data))
            using (var r = new BinaryReader(m))
            {
                if (r.ReadUInt32() != data.Length)
                    throw new IOException("Invalid controller payload size.");
                var d = new RgbDevice
                {
                    Id = id,
                    Type = r.ReadUInt32(),
                    Name = Text(r),
                    Vendor = Text(r),
                    Description = Text(r),
                    Version = Text(r),
                    Serial = Text(r),
                    Location = Text(r),
                };
                int identityEnd = (int)m.Position;
                int modes = r.ReadUInt16();
                if (modes > 256)
                    throw new IOException("Too many modes.");
                d.Active = r.ReadUInt32();
                for (int i = 0; i < modes; i++)
                {
                    var mode = new RgbMode { Name = Text(r), Fields = new uint[9] };
                    for (int j = 0; j < 9; j++)
                        mode.Fields[j] = r.ReadUInt32();
                    int colours = r.ReadUInt16();
                    if (colours > 4096)
                        throw new IOException("Too many mode colours.");
                    mode.Colours = new uint[colours];
                    for (int j = 0; j < colours; j++)
                        mode.Colours[j] = r.ReadUInt32();
                    d.Modes.Add(mode);
                }
                int layoutStart = (int)m.Position;
                int zones = r.ReadUInt16(),
                    offset = 0;
                if (zones > 256)
                    throw new IOException("Too many zones.");
                for (int i = 0; i < zones; i++)
                {
                    string name = Text(r);
                    r.ReadUInt32();
                    uint minimum = r.ReadUInt32(),
                        maximum = r.ReadUInt32();
                    uint count = r.ReadUInt32();
                    if (count > 4096 || offset + count > 16384)
                        throw new IOException("Too many LEDs.");
                    int matrix = r.ReadUInt16();
                    if (matrix > m.Length - m.Position)
                        throw new IOException("Invalid matrix.");
                    r.ReadBytes(matrix);
                    d.Zones.Add(
                        new RgbZone
                        {
                            Name = name,
                            Start = offset,
                            Count = (int)count,
                            Minimum = minimum,
                            Maximum = maximum,
                        }
                    );
                    offset += (int)count;
                }
                int leds = r.ReadUInt16();
                if (leds > 16384)
                    throw new IOException("Too many LEDs.");
                for (int i = 0; i < leds; i++)
                {
                    Text(r);
                    r.ReadUInt32();
                }
                int layoutEnd = (int)m.Position;
                int n = r.ReadUInt16();
                if (n != leds || n != offset)
                    throw new IOException("Inconsistent LED/zone counts.");
                d.Colours = new uint[n];
                for (int i = 0; i < n; i++)
                    d.Colours[i] = r.ReadUInt32();
                if (m.Position != m.Length)
                    throw new IOException("Unexpected controller data.");
                if (!d.VerifiedBoard && !d.VerifiedMemory && d.StaticCapability() != null)
                {
                    // Hash validated, length-delimited v2 identity/firmware and the ordered zone, matrix and LED descriptors.
                    // SDK index, active mode, palette and current LED colours change during normal use.
                    using (var sha = SHA256.Create())
                    {
                        sha.TransformBlock(data, 4, identityEnd - 4, data, 4);
                        sha.TransformBlock(data, layoutStart, layoutEnd - layoutStart, data, layoutStart);
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        d.LayoutFingerprint = BitConverter.ToString(sha.Hash).Replace("-", "");
                    }
                }
                using (var sha = SHA256.Create())
                    d.Key = BitConverter
                        .ToString(
                            sha.ComputeHash(
                                Encoding.UTF8.GetBytes(
                                    d.Name + "|" + d.Vendor + "|" + d.Serial + "|" + d.Location
                                )
                            )
                        )
                        .Replace("-", "")
                        .Substring(0, 24);
                return d;
            }
        }

        public static byte[] ModePacket(int index, RgbMode mode, uint colour)
        {
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write((uint)0);
                w.Write(index);
                byte[] name = Encoding.UTF8.GetBytes(mode.Name + "\0");
                w.Write((ushort)name.Length);
                w.Write(name);
                foreach (uint field in mode.Fields)
                    w.Write(field);
                w.Write((ushort)mode.Colours.Length);
                foreach (uint ignored in mode.Colours)
                    w.Write(colour);
                m.Position = 0;
                w.Write((uint)m.Length);
                return m.ToArray();
            }
        }

        public sealed class ZoneUpdate
        {
            public RgbDevice Current;
            public int ModeIndex;
            public RgbMode Mode;
            public uint[] Colours;
            public Dictionary<int, uint> Selected;
        }

        public static ZoneUpdate PrepareZones(
            RgbDevice device,
            RgbDevice current,
            IDictionary<int, uint> zoneColours,
            string effect
        )
        {
            if (!current.Allowed || current.Key != device.Key || !device.SameLayout(current))
                throw new IOException("This controller is not enabled or changed identity.");
            var capability = current.StaticCapability();
            if (
                !current.VerifiedBoard
                && !current.VerifiedMemory
                && (capability == null || capability.Name != effect)
            )
                throw new IOException(
                    "The controller no longer reports this writable colour mode. Refresh devices."
                );
            var selected = new Dictionary<int, uint>(zoneColours);
            if (selected.Count == 0)
                throw new InvalidOperationException("Choose at least one zone.");
            foreach (int z in selected.Keys)
                if (
                    z < 0
                    || z >= current.Zones.Count
                    || z >= device.Zones.Count
                    || current.Zones[z].Count <= 0
                    || current.Zones[z].Name != device.Zones[z].Name
                    || current.Zones[z].Count != device.Zones[z].Count
                )
                    throw new IOException("Zone layout changed. Reconnect the backend.");
            int modeIndex = current.Modes.FindIndex(x =>
                String.Equals(x.Name, effect, StringComparison.OrdinalIgnoreCase)
            );
            if (modeIndex < 0)
                throw new InvalidOperationException("This device does not support " + effect + ".");
            var mode = current.Modes[modeIndex];
            bool all = selected.Count == current.Zones.Count(z => z.Count > 0);
            // Device-wide mode changes still require every real zone to be explicitly selected.
            if (
                !all
                && (current.Active != (uint)modeIndex || mode.Fields[8] != 1 || (mode.Fields[1] & 1024) != 0)
            )
                throw new InvalidOperationException(
                    "Select all zones on "
                        + current.Name
                        + " to change its hardware effect. The backend applies this mode to the whole controller."
                );
            if (mode.Fields[8] != 1 && selected.Values.Distinct().Count() > 1)
                throw new InvalidOperationException(
                    "This hardware effect has one controller-wide colour; different zone colours need a per-LED mode."
                );
            var colours = (uint[])current.Colours.Clone();
            foreach (var item in selected)
                for (
                    int i = current.Zones[item.Key].Start;
                    i < current.Zones[item.Key].Start + current.Zones[item.Key].Count;
                    i++
                )
                    colours[i] = item.Value;
            return new ZoneUpdate
            {
                Current = current,
                ModeIndex = modeIndex,
                Mode = mode,
                Colours = colours,
                Selected = selected,
            };
        }

        public static bool CanSizeHeader(RgbDevice expected, RgbDevice current, int index, int size)
        {
            return expected.Key == current.Key
                && expected.Version == current.Version
                && expected.IsAddressableHeader(index)
                && current.IsAddressableHeader(index)
                && current.Zones[index].Name == expected.Zones[index].Name
                && current.Zones[index].Count == 0
                && size > 0
                && size <= current.Zones[index].Maximum;
        }

        internal RgbDevice SizeEmptyHeader(RgbDevice expected, int index, int size)
        {
            var matches = Discover().Where(device => device.Key == expected.Key).ToArray();
            if (matches.Length != 1 || !CanSizeHeader(expected, matches[0], index, size))
                throw new IOException("The header changed or already has an LED count. Refresh devices.");
            byte[] body = new byte[8];
            BitConverter.GetBytes(index).CopyTo(body, 0);
            BitConverter.GetBytes(size).CopyTo(body, 4);
            Send(matches[0].Id, 1000, body);
            var check = ReadDevice(matches[0].Id);
            if (
                check.Key != expected.Key
                || check.Version != expected.Version
                || !check.IsAddressableHeader(index)
                || check.Zones[index].Name != expected.Zones[index].Name
                || check.Zones[index].Count != size
            )
                throw new IOException(
                    "OpenRGB did not confirm the header LED count. Refresh devices before trying again."
                );
            return check;
        }

        public RgbDevice Apply(RgbDevice device, IEnumerable<int> zoneIds, uint colour, string effect)
        {
            return ApplyZones(device, zoneIds.Distinct().ToDictionary(z => z, z => colour), effect);
        }

        public RgbDevice ApplyZones(RgbDevice device, IDictionary<int, uint> zoneColours, string effect)
        {
            // Refresh by stable identity before every write: SDK v2 IDs can change on hotplug.
            var matches = Discover().Where(d => d.Key == device.Key).ToArray();
            if (matches.Length != 1)
                throw new IOException("The selected device changed or disconnected. Reconnect the backend.");
            var plan = PrepareZones(device, matches[0], zoneColours, effect);
            var current = plan.Current;
            uint colour = plan.Selected.Values.First();
            bool generic = !current.VerifiedBoard && !current.VerifiedMemory;
            bool change = current.Active != (uint)plan.ModeIndex;
            if (generic && (change || plan.Mode.Fields[8] == 2))
                Send(current.Id, 1101, ModePacket(plan.ModeIndex, plan.Mode, colour));
            // The tested board stages a Direct frame before entering that mode; generic devices enter their advertised mode first.
            if (plan.Mode.Fields[8] == 1)
            {
                using (var m = new MemoryStream())
                using (var w = new BinaryWriter(m))
                {
                    w.Write((uint)(6 + plan.Colours.Length * 4));
                    w.Write((ushort)plan.Colours.Length);
                    foreach (uint c in plan.Colours)
                        w.Write(c);
                    Send(current.Id, 1050, m.ToArray());
                }
            }
            if (!generic)
                Send(current.Id, 1101, ModePacket(plan.ModeIndex, plan.Mode, colour));
            var check = ReadDevice(current.Id);
            if (
                check.Key != current.Key
                || !current.SameLayout(check)
                || check.Active != (uint)plan.ModeIndex
                || check.Modes.Count <= plan.ModeIndex
                || check.Modes[plan.ModeIndex].Name != plan.Mode.Name
                || check.Modes[plan.ModeIndex].Fields[8] != plan.Mode.Fields[8]
                || check.Zones.Count != current.Zones.Count
                || plan.Selected.Keys.Any(z =>
                    check.Zones[z].Name != current.Zones[z].Name
                    || check.Zones[z].Count != current.Zones[z].Count
                )
            )
                throw new IOException("OpenRGB did not retain the requested mode.");
            if (plan.Mode.Fields[8] == 1)
            {
                foreach (var item in plan.Selected)
                    for (
                        int i = check.Zones[item.Key].Start;
                        i < check.Zones[item.Key].Start + check.Zones[item.Key].Count;
                        i++
                    )
                        if (check.Colours[i] != item.Value)
                            throw new IOException("OpenRGB colour readback did not match.");
            }
            else if (
                plan.Mode.Fields[8] == 2
                && (
                    check.Modes[plan.ModeIndex].Colours.Length == 0
                    || check.Modes[plan.ModeIndex].Colours.Any(c => c != colour)
                )
            )
                throw new IOException("OpenRGB mode colour readback did not match.");
            return check;
        }

        public void Dispose()
        {
            if (client != null)
                client.Close();
            stream = null;
        }
    }
}
