// SPDX-License-Identifier: GPL-2.0-or-later
// ASUS packet layout adapted from OpenRGB's AuraUSB/Mainboard controllers.
// Copyright (c) 2020 Martin Hartl (inlart) and OpenRGB contributors.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EmberRGB
{
    public sealed class AuraZone
    {
        public ZoneColour Colour;
        public bool SelectExplicitly;
        public string Name,
            Key,
            DeviceName;
        public int Channel,
            Start,
            Count;

        public override string ToString()
        {
            return Name;
        }
    }

    public sealed class Aura : ILighting
    {
        readonly FileStream stream;
        public string Firmware { get; private set; }
        public List<AuraZone> Zones { get; private set; }
        public bool HardwareEffects
        {
            get { return true; }
        }

        public Aura(HidInfo device)
        {
            if (
                device.Vid != 0x0B05
                || device.Pid != 0x18F3
                || device.UsagePage != 0xFF72
                || device.Usage != 0xA1
                || device.OutputLength != 65
                || device.InputLength != 65
            )
                throw new IOException("Unrecognised Aura interface; no commands sent.");
            stream = Hid.OpenExclusive(device);
            Zones = new List<AuraZone>();
        }

        public async Task DiscoverAsync()
        {
            byte[] version = await Query(0x82, 0x02);
            Firmware = Encoding.ASCII.GetString(version, 2, 16).TrimEnd('\0');
            byte[] response = await Query(0xB0, 0x30);
            byte[] config = new byte[60];
            Array.Copy(response, 4, config, 0, 60);
            int fixedCount = config[0x1B],
                headers = config[0x1D],
                argb = config[2];
            if (
                fixedCount < 1
                || fixedCount > 16
                || headers > fixedCount
                || argb > 3
                || fixedCount + argb > 20
            )
                throw new IOException("Unexpected Aura configuration; lighting writes disabled.");
            bool zero = Firmware.StartsWith("AULA3-AR32", StringComparison.Ordinal);
            Zones.Clear();
            int board = fixedCount - headers;
            if (board > 0)
                Zones.Add(
                    new AuraZone
                    {
                        Name = "Motherboard lighting",
                        Channel = zero ? argb : 0,
                        Start = 0,
                        Count = board,
                    }
                );
            for (int i = 0; i < headers; i++)
                Zones.Add(
                    new AuraZone
                    {
                        Name = "RGB header " + (i + 1) + " · 12 V",
                        Channel = zero ? argb : 0,
                        Start = board + i,
                        Count = 1,
                    }
                );
            for (int i = 0; i < argb; i++)
                Zones.Add(
                    new AuraZone
                    {
                        Name = "ARGB header " + (i + 1) + " · 5 V",
                        Channel = zero ? i : i + 1,
                        Start = fixedCount + i,
                        Count = 1,
                    }
                );
        }

        async Task<byte[]> Query(byte command, byte reply)
        {
            byte[] request = new byte[65];
            request[0] = 0xEC;
            request[1] = command;
            // Arm the overlapped read first. A timeout closes the handle to cancel I/O.
            byte[] answer = new byte[65];
            Task<int> read = stream.ReadAsync(answer, 0, 65);
            await Send(request);
            if (await Task.WhenAny(read, Task.Delay(1500)) != read)
            {
                Dispose();
                throw new IOException("Aura response timed out. Check other lighting applications.");
            }
            int length = await read;
            if (length != 65 || answer[0] != 0xEC || answer[1] != reply)
                throw new IOException("Unexpected Aura response; no lighting commands sent.");
            return answer;
        }

        async Task Send(byte[] report)
        {
            Task write = stream.WriteAsync(report, 0, report.Length);
            if (await Task.WhenAny(write, Task.Delay(1500)) != write)
            {
                Dispose();
                throw new IOException("Aura write timed out.");
            }
            await write;
        }

        public static byte[] EffectPacket(int channel, int mode)
        {
            if (channel < 0 || channel > 3 || (mode != 0 && mode != 1 && mode != 2 && mode != 4))
                throw new ArgumentOutOfRangeException();
            var packet = new byte[65];
            packet[0] = 0xEC;
            packet[1] = 0x35;
            packet[2] = (byte)channel;
            packet[5] = (byte)mode;
            return packet;
        }

        public static byte[] ColourPacket(IEnumerable<AuraZone> zones, byte red, byte green, byte blue)
        {
            var packet = new byte[65];
            packet[0] = 0xEC;
            packet[1] = 0x36;
            int mask = 0;
            foreach (var zone in zones)
            {
                if (zone.Start < 0 || zone.Count < 1 || zone.Start + zone.Count > 16)
                    throw new IOException("Zone exceeds the verified 16-bit colour mask.");
                for (int i = zone.Start; i < zone.Start + zone.Count; i++)
                {
                    mask |= 1 << i;
                    packet[5 + 3 * i] = red;
                    packet[6 + 3 * i] = green;
                    packet[7 + 3 * i] = blue;
                }
            }
            packet[2] = (byte)(mask >> 8);
            packet[3] = (byte)mask;
            return packet;
        }

        public async Task ApplyAsync(
            IEnumerable<AuraZone> selection,
            byte red,
            byte green,
            byte blue,
            int mode
        )
        {
            var zones = selection.ToArray();
            if (zones.Length == 0)
                throw new IOException("Choose at least one lighting zone.");
            foreach (var zone in zones)
                if (!Zones.Contains(zone))
                    throw new IOException("Zone is no longer connected.");
            // Fixed lighting and 12 V headers share one hardware effect channel.
            var colour = ColourPacket(zones, red, green, blue);
            foreach (int channel in zones.Select(z => z.Channel).Distinct())
                await Send(EffectPacket(channel, mode));
            await Send(colour);
            // Deliberately omit 0x3F/0x55 (nonvolatile commit): daily edits must not wear flash.
        }

        public void Dispose()
        {
            stream.Dispose();
        }
    }
}
