// SPDX-License-Identifier: GPL-2.0-or-later
// Protocol adapted from OpenRGB AsusMonitorController, Copyright 2025
// Morgan Guimard (morg) and OpenRGB contributors. See THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EmberRGB
{
    public sealed class AuraMonitor : ILighting
    {
        readonly FileStream stream;
        int ledCount;
        public string Firmware
        {
            get { return "PG34WCDN · " + ledCount + " Aura LEDs · firmware build unknown"; }
        }
        public List<AuraZone> Zones { get; private set; }
        public bool HardwareEffects
        {
            get { return false; }
        }

        public AuraMonitor(HidInfo d)
        {
            if (
                d.Vid != 0x0B05
                || d.Pid != 0x1D38
                || d.UsagePage != 0xFF72
                || d.Usage != 0xA1
                || d.OutputLength != 65
                || d.InputLength != 65
            )
                throw new IOException("Monitor interface does not match the tested model.");
            stream = Hid.OpenExclusive(d);
            Zones = new List<AuraZone>();
        }

        public async Task DiscoverAsync()
        {
            byte[] answer = new byte[65];
            var read = stream.ReadAsync(answer, 0, 65);
            byte[] query = new byte[65];
            query[0] = 0xEC;
            query[1] = 0xB0;
            await Send(query);
            if (await Task.WhenAny(read, Task.Delay(1500)) != read)
            {
                Dispose();
                throw new IOException("Monitor configuration query timed out.");
            }
            int length = await read;
            if (length != 65 || answer[0] != 0xEC || answer[1] != 0x30 || answer[32] < 1 || answer[32] > 20)
                throw new IOException("Unexpected monitor configuration. Lighting is disabled.");
            ledCount = answer[32];
            Zones.Add(
                new AuraZone
                {
                    Name = "Monitor Aura lighting",
                    Start = 0,
                    Count = ledCount,
                }
            );
        }

        public static byte[] DirectPacket(int count, byte r, byte g, byte b)
        {
            if (count < 1 || count > 20)
                throw new ArgumentOutOfRangeException("count");
            var p = new byte[65];
            p[0] = 0xEC;
            p[1] = 0x40;
            p[2] = 0x84;
            p[4] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                p[5 + 3 * i] = r;
                p[6 + 3 * i] = g;
                p[7 + 3 * i] = b;
            }
            return p;
        }

        public async Task ApplyAsync(IEnumerable<AuraZone> selected, byte r, byte g, byte b, int mode)
        {
            var zones = selected.ToArray();
            if (zones.Length != 1 || !Zones.Contains(zones[0]))
                throw new InvalidOperationException("Select the monitor lighting zone.");
            if (mode != 0 && mode != 1)
                throw new InvalidOperationException("Only static colour is verified for this monitor.");
            var init = new byte[65];
            init[0] = 0xEC;
            init[1] = 0x35;
            init[5] = 0xFF;
            init[8] = 1;
            await Send(init);
            await Send(
                DirectPacket(
                    ledCount,
                    mode == 0 ? (byte)0 : r,
                    mode == 0 ? (byte)0 : g,
                    mode == 0 ? (byte)0 : b
                )
            );
        }

        async Task Send(byte[] report)
        {
            var write = stream.WriteAsync(report, 0, 65);
            if (await Task.WhenAny(write, Task.Delay(1500)) != write)
            {
                Dispose();
                throw new IOException("Monitor write timed out.");
            }
            await write;
        }

        public void Dispose()
        {
            stream.Dispose();
        }
    }
}
