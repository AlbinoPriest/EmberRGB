using System;
using System.Collections.Generic;
using System.Globalization;

namespace EmberRGB
{
    // Transport allowlist, not a motherboard database. Matches LHM 0.9.6
    // LpcIO, Nct677X, IT87XX and F718XX. Only tachometer paths are used.
    internal static class BoardFanChip
    {
        static readonly Dictionary<int, string> chips = new Dictionary<int, string>
        {
            {0xc560,"NCT6779D"}, {0xc803,"NCT6791D"}, {0xc911,"NCT6792D"},
            {0xc913,"NCT6792DA"}, {0xd121,"NCT6793D"}, {0xd352,"NCT6795D"},
            {0xd423,"NCT6796D"}, {0xd451,"NCT6797D"}, {0xd42b,"NCT6798D"},
            {0xd806,"NCT6701D"},
            {0x0507,"F71858"}, {0x0541,"F71882"}, {0x0601,"F71862"},
            {0x0723,"F71889F"}, {0x0814,"F71869"}, {0x0901,"F71808E"},
            {0x0909,"F71889ED"}, {0x1005,"F71889AD"}, {0x1106,"F71878AD"},
            {0x8613,"IT8613E"}, {0x8620,"IT8620E"}, {0x8625,"IT8625E"},
            {0x8628,"IT8628E"}, {0x8631,"IT8631E"}, {0x8638,"IT8638E"},
            {0x8686,"IT8686E"}, {0x8688,"IT8688E"}, {0x8689,"IT8689E"},
            {0x8696,"IT8696E"}, {0x8716,"IT8716F"}, {0x8718,"IT8718F"},
            {0x8720,"IT8720F"}, {0x8721,"IT8721F"}, {0x8726,"IT8726F"},
            {0x8728,"IT8728F"}, {0x8771,"IT8771E"}, {0x8772,"IT8772E"},
            {0x8790,"IT8790E"}, {0x8695,"IT87952E"}
        };

        internal static string Identify(int id, string model)
        {
            // Shared IDs must be disambiguated exactly as in the pinned driver.
            if (id == 0xd42a || id == 0xd802)
            {
                if (String.IsNullOrEmpty(model) || model == "Unknown")
                    return null;
                if (model == "X870E_NOVA_WIFI")
                    return id == 0xd42a ? "NCT5585D" : "NCT6796DS";
                return id == 0xd42a ? "NCT6796DR" : "NCT6799D";
            }
            string chip;
            return chips.TryGetValue(id, out chip) ? chip : null;
        }

        internal static bool ValidChannel(string path)
        {
            int split = path.IndexOf("/fan/", StringComparison.Ordinal);
            if (split < 1 || path.Length != split + 6)
                return false;
            string name = path.Substring(0, split).ToUpperInvariant();
            int index = path[split + 5] - '0';
            return index >= 0 && index < (name[0] == 'F' ? 4 : name[0] == 'I' ? 6 : 7)
                && (chips.ContainsValue(name) || name == "NCT6796DR" || name == "NCT6799D"
                    || name == "NCT5585D" || name == "NCT6796DS");
        }

        internal static string Channel(string chip, int channel)
        {
            return chip.ToLowerInvariant() + "/fan/" + channel.ToString(CultureInfo.InvariantCulture);
        }

        internal static double? Fintek(int count)
        {
            if (count <= 0 || count > 0xfff)
                return null;
            return count == 0xfff ? 0 : 1500000.0 / count;
        }

        internal static double? Ite(int count)
        {
            if (count <= 0x3f || count > 0xffff)
                return null;
            return count == 0xffff ? 0 : 675000.0 / count;
        }

        static readonly byte[] low = { 0x0d, 0x0e, 0x0f, 0x80, 0x82, 0x4c };
        static readonly byte[] high = { 0x18, 0x19, 0x1a, 0x81, 0x83, 0x4d };

        internal static double? ReadCounter(string chip, int index, int modes, Func<byte,byte> read)
        {
            if (chip[0] == 'F')
            {
                byte reg = (byte)(0xa0 + index * 16);
                byte first = read(reg);
                int count = first * 256 + read((byte)(reg + 1));
                return read(reg) == first ? Fintek(count) : null;
            }
            if (modes == 255 || (index == 3 && (modes & 16) == 0)
                || (index == 4 && (modes & 32) == 0) || (index == 5 && (modes & 4) == 0))
                return null;
            bool special = index == 5 && chip == "IT8625E";
            byte hi = special ? (byte)0x94 : high[index], lo = special ? (byte)0x93 : low[index];
            byte upper = read(hi);
            int raw = upper * 256 + read(lo);
            return read(hi) == upper ? Ite(raw) : null;
        }
    }
}
