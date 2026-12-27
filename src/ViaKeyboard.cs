// SPDX-License-Identifier: GPL-2.0-or-later
// VIA RGB Matrix protocol based on QMK quantum/via.h and quantum/via.c.
// Copyright 2019 Jason Williams (Wilba) and QMK contributors.
// Only runtime RGB Matrix controls are implemented; no save/reset/keymap API.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EmberRGB
{
    public sealed class ViaLightingState
    {
        public byte Brightness,
            Effect,
            Hue,
            Saturation;
    }

    public sealed class ViaKeyboard : ILighting
    {
        readonly FileStream stream;
        readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        bool verified;
        public List<AuraZone> Zones { get; private set; }
        public bool HardwareEffects
        {
            get { return false; }
        }
        public string Firmware
        {
            get
            {
                return "VIA protocol 11 · RGB Matrix channel 3 verified · build/revision not authoritative";
            }
        }

        public ViaKeyboard(HidInfo info)
        {
            if (
                info.Vid != 0x320F
                || info.Pid != 0x5044
                || info.Release != 1
                || info.Product != "GMMK Pro ISO"
                || info.UsagePage != 0xFF60
                || info.Usage != 0x61
                || info.InputLength != 33
                || info.OutputLength != 33
            )
                throw new IOException(
                    "Keyboard identity differs from the tested GMMK Pro ISO profile. No commands sent."
                );
            stream = Hid.OpenExclusive(info);
            Zones = new List<AuraZone>();
        }

        // Keeping packet creation allowlisted prevents accidentally addressing keymaps,
        // custom-save (0x09), EEPROM reset (0x0A), or bootloader jump (0x0B).
        public static byte[] LightingPacket(bool write, byte value, params byte[] data)
        {
            if (data == null)
                throw new ArgumentNullException("data");
            if (value != 1 && value != 2 && value != 4)
                throw new ArgumentOutOfRangeException("value");
            int length = value == 4 ? 2 : 1;
            if (write && (data == null || data.Length != length))
                throw new ArgumentException("Unexpected lighting value length.");
            if (!write && data.Length != 0)
                throw new ArgumentException("Read queries do not set values.");
            if (write && value == 2 && data[0] > 1)
                throw new ArgumentException("Only Off and Solid are verified for this firmware.");
            var packet = new byte[33];
            packet[1] = (byte)(write ? 7 : 8);
            packet[2] = 3;
            packet[3] = value;
            if (write)
                Array.Copy(data, 0, packet, 4, data.Length);
            return packet;
        }

        public static void ValidateReply(byte[] request, byte[] reply, int length)
        {
            if (
                request == null
                || request.Length != 33
                || reply == null
                || length != 33
                || reply.Length != 33
                || reply[0] != 0
                || reply[1] != request[1]
            )
                throw new IOException("Keyboard did not acknowledge the VIA command.");
            if (request[1] == 7 || request[1] == 8)
            {
                if (reply[2] != 3 || reply[3] != request[3])
                    throw new IOException("Unexpected VIA lighting channel/value reply.");
                if (request[1] == 7)
                    for (int i = 4; i < (request[3] == 4 ? 6 : 5); i++)
                        if (reply[i] != request[i])
                            throw new IOException("VIA lighting write was not acknowledged.");
            }
        }

        async Task<byte[]> Exchange(byte[] request)
        {
            var reply = new byte[33];
            Task<int> read = stream.ReadAsync(reply, 0, 33);
            var write = stream.WriteAsync(request, 0, 33);
            if (await Task.WhenAny(write, Task.Delay(1500)) != write)
            {
                Dispose();
                throw new IOException("Keyboard write timed out.");
            }
            await write;
            if (await Task.WhenAny(read, Task.Delay(1500)) != read)
            {
                Dispose();
                throw new IOException("Keyboard response timed out. Close VIA or other keyboard software.");
            }
            ValidateReply(request, reply, await read);
            return reply;
        }

        async Task<ViaLightingState> ReadState()
        {
            var brightness = await Exchange(LightingPacket(false, 1));
            var effect = await Exchange(LightingPacket(false, 2));
            var colour = await Exchange(LightingPacket(false, 4));
            return new ViaLightingState
            {
                Brightness = brightness[4],
                Effect = effect[4],
                Hue = colour[4],
                Saturation = colour[5],
            };
        }

        public async Task DiscoverAsync()
        {
            await gate.WaitAsync();
            try
            {
                var request = new byte[33];
                request[1] = 1;
                var protocol = await Exchange(request);
                if (protocol[2] != 0 || protocol[3] != 11)
                    throw new IOException("Only the tested VIA protocol 11 is enabled for this keyboard.");
                request = new byte[33];
                request[1] = 2;
                request[2] = 4;
                var firmware = await Exchange(request);
                if (firmware[2] != 4)
                    throw new IOException("Unexpected firmware-version response.");
                var state = await ReadState();
                verified = true;
                Zones.Clear();
                Zones.Add(
                    new AuraZone
                    {
                        Name = "Keyboard lighting",
                        DeviceName = "GMMK Pro ISO",
                        Key = "via:320F:5044:0001:rgb-matrix",
                        Count = 0,
                        Colour = ZoneColour.FromVia(state),
                    }
                );
            }
            finally
            {
                gate.Release();
            }
        }

        public async Task<ViaLightingState> GetStateAsync()
        {
            await gate.WaitAsync();
            try
            {
                return await ReadState();
            }
            finally
            {
                gate.Release();
            }
        }

        public static ViaLightingState ToHsv(byte red, byte green, byte blue)
        {
            double r = red / 255.0,
                g = green / 255.0,
                b = blue / 255.0,
                max = Math.Max(r, Math.Max(g, b)),
                min = Math.Min(r, Math.Min(g, b)),
                delta = max - min,
                hue = 0;
            if (delta > 0)
            {
                if (max == r)
                    hue = 60 * ((g - b) / delta % 6);
                else if (max == g)
                    hue = 60 * ((b - r) / delta + 2);
                else
                    hue = 60 * ((r - g) / delta + 4);
            }
            if (hue < 0)
                hue += 360;
            return new ViaLightingState
            {
                Hue = (byte)Math.Round(hue * 255 / 360),
                Saturation = (byte)Math.Round(max == 0 ? 0 : delta / max * 255),
                Brightness = (byte)Math.Round(max * 255),
                Effect = 1,
            };
        }

        public async Task ApplyAsync(IEnumerable<AuraZone> selection, byte r, byte g, byte b, int mode)
        {
            var chosen = new List<AuraZone>(selection);
            if (!verified || chosen.Count != 1 || !Zones.Contains(chosen[0]))
                throw new InvalidOperationException("Select the verified keyboard lighting zone.");
            if (mode != 0 && mode != 1)
                throw new InvalidOperationException(
                    "Only static colour and Off are enabled for this VIA firmware."
                );
            var desired = ToHsv(r, g, b);
            await gate.WaitAsync();
            try
            {
                if (mode == 0 || desired.Brightness == 0)
                {
                    await Exchange(LightingPacket(true, 2, 0));
                    var off = await ReadState();
                    if (off.Effect != 0)
                        throw new IOException("Keyboard Off readback did not match.");
                    chosen[0].Colour = ZoneColour.FromVia(off);
                    return;
                }
                await Exchange(LightingPacket(true, 4, desired.Hue, desired.Saturation));
                await Exchange(LightingPacket(true, 1, desired.Brightness));
                await Exchange(LightingPacket(true, 2, 1));
                var actual = await ReadState();
                if (
                    actual.Effect != 1
                    || actual.Hue != desired.Hue
                    || actual.Saturation != desired.Saturation
                    || Math.Abs(actual.Brightness - desired.Brightness) > 1
                )
                    throw new IOException(
                        "Keyboard lighting readback did not match; lighting may be partially changed."
                    );
                chosen[0].Colour = ZoneColour.FromVia(actual);
            }
            finally
            {
                gate.Release();
            }
        }

        public void Dispose()
        {
            stream.Dispose();
        }
    }
}
