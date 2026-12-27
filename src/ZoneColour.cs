using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    public sealed class ZoneColour
    {
        public readonly string Hex,
            Label;

        public ZoneColour(string hex, string label)
        {
            Hex = hex;
            Label = label;
        }

        public static ZoneColour FromOutput(byte red, byte green, byte blue, int mode)
        {
            if (mode == 0 || (mode == 1 && red == 0 && green == 0 && blue == 0))
                return new ZoneColour(null, "Off");
            if (mode != 1)
                return new ZoneColour(null, mode == 2 ? "Breathing" : "Colour cycle");
            string hex = String.Format("#{0:X2}{1:X2}{2:X2}", red, green, blue);
            return new ZoneColour(hex, hex);
        }

        public static ZoneColour Summarize(IEnumerable<AuraZone> zones)
        {
            var values = zones.Select(zone => zone.Colour).ToArray();
            if (values.Length == 0 || values.All(value => value == null))
                return new ZoneColour(null, "Colour unknown");
            if (values.Any(value => value == null))
                return new ZoneColour(null, "Partial colour data");
            var first = values[0];
            return values.All(value => value.Hex == first.Hex && value.Label == first.Label)
                ? first
                : new ZoneColour(null, "Mixed colours");
        }

        public static ZoneColour FromRgbDevice(RgbDevice device, RgbZone zone)
        {
            if (device.Active >= device.Modes.Count)
                return null;
            var mode = device.Modes[(int)device.Active];
            if (String.Equals(mode.Name, "Off", StringComparison.OrdinalIgnoreCase))
                return FromOutput(0, 0, 0, 0);
            bool direct = String.Equals(mode.Name, "Direct", StringComparison.OrdinalIgnoreCase);
            if (!direct && !String.Equals(mode.Name, "Static", StringComparison.OrdinalIgnoreCase))
                return new ZoneColour(null, mode.Name);
            IEnumerable<uint> pixels =
                !direct && mode.Fields[8] == 2 && mode.Colours.Length > 0
                    ? mode.Colours
                    : device.Colours.Skip(zone.Start).Take(zone.Count);
            var colours = pixels.Select(pixel => pixel & 0x00FFFFFF).Distinct().Take(2).ToArray();
            if (colours.Length == 0)
                return null;
            if (colours.Length != 1)
                return new ZoneColour(null, "Mixed colours");
            var colour = colours[0];
            return FromOutput((byte)colour, (byte)(colour >> 8), (byte)(colour >> 16), 1);
        }

        public static ZoneColour FromVia(ViaLightingState state)
        {
            if (state.Effect == 0 || state.Brightness == 0)
                return FromOutput(0, 0, 0, 0);
            if (state.Effect != 1)
                return new ZoneColour(null, "Keyboard effect");
            double sector = state.Hue / 255.0 * 6;
            int hue = (int)sector % 6;
            double value = state.Brightness;
            double saturation = state.Saturation / 255.0;
            double low = value * (1 - saturation);
            double down = value * (1 - (sector % 1) * saturation);
            double up = value * (1 - (1 - sector % 1) * saturation);
            double[][] rgb =
            {
                new[] { value, up, low },
                new[] { down, value, low },
                new[] { low, value, up },
                new[] { low, down, value },
                new[] { up, low, value },
                new[] { value, low, down },
            };
            return FromOutput(
                (byte)Math.Round(rgb[hue][0]),
                (byte)Math.Round(rgb[hue][1]),
                (byte)Math.Round(rgb[hue][2]),
                1
            );
        }
    }
}
