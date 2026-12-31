using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace EmberRGB
{
    internal sealed class AppearancePalette
    {
        internal readonly string Name;
        internal readonly Color Background,
            Chrome,
            Card,
            Text,
            Accent,
            Muted,
            Selection,
            Outline;

        AppearancePalette(
            string name,
            Color background,
            Color chrome,
            Color card,
            Color text,
            Color accent,
            Color muted,
            Color selection,
            Color outline
        )
        {
            Name = name;
            Background = background;
            Chrome = chrome;
            Card = card;
            Text = text;
            Accent = accent;
            Muted = muted;
            Selection = selection;
            Outline = outline;
        }

        static Color Parse(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        static AppearancePalette Preset(
            string name,
            string background,
            string chrome,
            string card,
            string text,
            string accent,
            string muted,
            string selection,
            string outline
        )
        {
            return new AppearancePalette(
                name,
                Parse(background),
                Parse(chrome),
                Parse(card),
                Parse(text),
                Parse(accent),
                Parse(muted),
                Parse(selection),
                Parse(outline)
            );
        }

        internal static readonly AppearancePalette[] Curated =
        {
            Preset(
                "Original",
                "#17191C",
                "#1D1F23",
                "#202328",
                "#F1EDE8",
                "#F39485",
                "#B2B0B0",
                "#413236",
                "#363A41"
            ),
            Preset(
                "Copper Clay",
                "#201D1B",
                "#292522",
                "#302A26",
                "#F8EDE3",
                "#EEA17F",
                "#C6B2A3",
                "#493329",
                "#4D4038"
            ),
            Preset(
                "Juniper",
                "#171E1B",
                "#202925",
                "#25302B",
                "#EDF6F0",
                "#97D8B8",
                "#A9BFB4",
                "#2D493E",
                "#35483F"
            ),
            Preset(
                "Glacier",
                "#171E29",
                "#212936",
                "#242F3F",
                "#EDF4FE",
                "#A2C8FF",
                "#AABDD4",
                "#304662",
                "#394C63"
            ),
            Preset(
                "Mulberry",
                "#1E1923",
                "#2B2330",
                "#302637",
                "#FAEEF8",
                "#DFABE5",
                "#C9AEC7",
                "#4B3451",
                "#4F3C57"
            ),
            Preset(
                "Honeycomb",
                "#1C1C17",
                "#2A2820",
                "#2F2D23",
                "#F6F1DF",
                "#E8CB79",
                "#C8BFA2",
                "#483D26",
                "#4B4635"
            ),
        };

        internal static AppearancePalette Resolve(Settings settings)
        {
            AppearancePalette custom;
            string error;
            if (
                settings.Appearance == "Custom"
                && TryCustom(settings.AppearanceColors, out custom, out error)
            )
                return custom;
            return Array.Find(Curated, palette => palette.Name == settings.Appearance) ?? Curated[0];
        }

        internal string[] EditableColors()
        {
            return new[]
            {
                Background.ToString().Remove(1, 2),
                Chrome.ToString().Remove(1, 2),
                Card.ToString().Remove(1, 2),
                Text.ToString().Remove(1, 2),
                Accent.ToString().Remove(1, 2),
            };
        }

        internal static bool TryCustom(string[] values, out AppearancePalette palette, out string error)
        {
            palette = null;
            error = "Use six-digit hex colours, such as #F39485.";
            if (values == null || values.Length != 5)
                return false;
            var colors = new Color[5];
            for (int i = 0; i < colors.Length; i++)
            {
                string hex = values[i];
                uint rgb;
                if (
                    hex == null
                    || hex.Length != 7
                    || hex[0] != '#'
                    || !UInt32.TryParse(
                        hex.Substring(1),
                        System.Globalization.NumberStyles.AllowHexSpecifier,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out rgb
                    )
                )
                    return false;
                colors[i] = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
            var surfaces = new[] { colors[0], colors[1], colors[2] };
            var text = colors[3];
            var accent = colors[4];
            if (surfaces.Any(surface => Contrast(text, surface) < 4.5))
            {
                error = "Choose text with more contrast against the background, title bar and cards.";
                return false;
            }
            if (surfaces.Any(surface => Contrast(accent, surface) < 3))
            {
                error = "Choose an accent with more contrast against the background, title bar and cards.";
                return false;
            }

            Color muted = Mix(colors[2], text, .66);
            if (surfaces.Any(surface => Contrast(muted, surface) < 4.5))
                muted = text;
            Color selection = Mix(colors[1], accent, .22);
            if (Contrast(text, selection) < 4.5)
                selection = colors[1];

            palette = new AppearancePalette(
                "Custom",
                colors[0],
                colors[1],
                colors[2],
                text,
                accent,
                muted,
                selection,
                Mix(colors[2], text, .19)
            );
            error = null;
            return true;
        }

        static double Linear(byte value)
        {
            double channel = value / 255.0;
            return channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
        }

        static double Luminance(Color color)
        {
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        static double Contrast(Color first, Color second)
        {
            double a = Luminance(first),
                b = Luminance(second);
            return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        }

        static Color Mix(Color start, Color end, double amount)
        {
            return Color.FromRgb(
                (byte)Math.Round(start.R + (end.R - start.R) * amount),
                (byte)Math.Round(start.G + (end.G - start.G) * amount),
                (byte)Math.Round(start.B + (end.B - start.B) * amount)
            );
        }

        internal static readonly Dictionary<string, Color> Original = new Dictionary<string, Color>
        {
            { "SurfaceBrush", Parse("#202328") },
            { "SoftHoverBrush", Parse("#373339") },
            { "SelectionBrush", Parse("#413236") },
            { "StrongOutlineBrush", Parse("#737780") },
            { "FieldHoverBrush", Parse("#777078") },
            { "CanvasBrush", Parse("#17191C") },
            { "ChromeBrush", Parse("#1D1F23") },
            { "OnAccentBrush", Parse("#241B1B") },
            { "FieldBrush", Parse("#25282E") },
            { "RaisedBrush", Parse("#292D33") },
            { "SoftSelectionBrush", Parse("#30292C") },
            { "HoverBrush", Parse("#30343B") },
            { "OutlineBrush", Parse("#363A41") },
            { "ControlOutlineBrush", Parse("#393E46") },
            { "RadioSelectionBrush", Parse("#3C2F32") },
            { "FieldOutlineBrush", Parse("#41464F") },
            { "TrackBrush", Parse("#464B53") },
            { "ScrollTrackBrush", Parse("#484D56") },
            { "ScrollThumbBrush", Parse("#555A63") },
            { "TextSelectionBrush", Parse("#815B58") },
            { "CheckOutlineBrush", Parse("#85858B") },
            { "QuietAccentBrush", Parse("#8A7779") },
            { "QuietTextBrush", Parse("#92959E") },
            { "RadioHoverBrush", Parse("#9C817E") },
            { "SoftAccentBrush", Parse("#A96F69") },
            { "MutedBrush", Parse("#B2B0B0") },
            { "SoftTextBrush", Parse("#C7C3C2") },
            { "RadioOutlineBrush", Parse("#D58C80") },
            { "TextBrush", Parse("#F1EDE8") },
            { "AccentBrush", Parse("#F39485") },
            { "SelectedTextBrush", Parse("#F8E5DE") },
            { "TrayFieldBrush", Parse("#25282C") },
            { "TrayOutlineBrush", Parse("#42464E") },
            { "CardHoverBrush", Parse("#5A4549") },
            { "MeterTrackBrush", Parse("#32363D") },
            { "GraphGridBrush", Parse("#393D44") },
        };

        internal Dictionary<string, Color> Colors()
        {
            if (this == Curated[0])
                return Original;
            var field = Mix(Card, Text, .045);
            var raised = Mix(Card, Text, .07);
            var hover = Mix(Card, Text, .09);
            if (Contrast(Text, field) < 4.5)
                field = Card;
            if (Contrast(Text, raised) < 4.5)
                raised = Card;
            if (Contrast(Text, hover) < 4.5)
                hover = Card;
            var controlOutline = Mix(Card, Text, .25);
            var strongOutline = Mix(Card, Text, .47);
            var selectedOutline = Mix(Card, Accent, .62);
            var onAccent =
                Contrast(ColorsBlack, Accent) >= Contrast(ColorsWhite, Accent) ? ColorsBlack : ColorsWhite;

            return new Dictionary<string, Color>
            {
                { "CanvasBrush", Background },
                { "ChromeBrush", Chrome },
                { "SurfaceBrush", Card },
                { "TextBrush", Text },
                { "MutedBrush", Muted },
                { "QuietTextBrush", Muted },
                { "SoftTextBrush", Muted },
                { "SelectedTextBrush", Text },
                { "AccentBrush", Accent },
                { "OnAccentBrush", onAccent },
                { "SelectionBrush", Selection },
                { "SoftSelectionBrush", Selection },
                { "RadioSelectionBrush", Selection },
                { "FieldBrush", field },
                { "TrayFieldBrush", field },
                { "RaisedBrush", raised },
                { "HoverBrush", hover },
                { "SoftHoverBrush", hover },
                { "OutlineBrush", Outline },
                { "FieldOutlineBrush", controlOutline },
                { "ControlOutlineBrush", controlOutline },
                { "TrayOutlineBrush", controlOutline },
                { "TrackBrush", controlOutline },
                { "MeterTrackBrush", Outline },
                { "GraphGridBrush", Outline },
                { "ScrollTrackBrush", controlOutline },
                { "ScrollThumbBrush", strongOutline },
                { "StrongOutlineBrush", strongOutline },
                { "CheckOutlineBrush", strongOutline },
                { "FieldHoverBrush", strongOutline },
                { "RadioHoverBrush", selectedOutline },
                { "CardHoverBrush", selectedOutline },
                { "RadioOutlineBrush", selectedOutline },
                { "TextSelectionBrush", Selection },
                { "QuietAccentBrush", selectedOutline },
                { "SoftAccentBrush", selectedOutline },
            };
        }

        static readonly Color ColorsBlack = System.Windows.Media.Colors.Black;
        static readonly Color ColorsWhite = System.Windows.Media.Colors.White;

        static readonly Dictionary<string, Brush> DrawingFallbacks = Original.ToDictionary(
            entry => entry.Key,
            entry =>
            {
                var brush = new SolidColorBrush(entry.Value);
                brush.Freeze();
                return (Brush)brush;
            }
        );

        internal static Brush DrawingBrush(FrameworkElement element, string key)
        {
            return element.TryFindResource(key) as Brush ?? DrawingFallbacks[key];
        }
    }

    public sealed partial class App
    {
        readonly Dictionary<string, SolidColorBrush> appearanceSources =
            new Dictionary<string, SolidColorBrush>();

        ResourceDictionary trayResources;

        ResourceDictionary QuickResources
        {
            get
            {
                if (window != null)
                    return window.Resources;
                if (trayResources != null)
                    return trayResources;
                // Load the same styles without constructing a window or its content.
                var doc = new System.Xml.XmlDocument();
                using (var stream = typeof(App).Assembly.GetManifestResourceStream("Ember.UI"))
                    doc.Load(stream);
                var root = doc.DocumentElement;
                var dictionary = doc.CreateElement("ResourceDictionary", root.NamespaceURI);
                foreach (System.Xml.XmlAttribute attribute in root.Attributes)
                    if (attribute.Name == "xmlns" || attribute.Prefix == "xmlns")
                        dictionary.Attributes.Append((System.Xml.XmlAttribute)attribute.CloneNode(true));
                var resources = root.GetElementsByTagName("Window.Resources")[0];
                foreach (System.Xml.XmlNode node in resources.ChildNodes)
                    dictionary.AppendChild(node.CloneNode(true));
                trayResources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(dictionary.OuterXml);
                InitializeAppearance();
                return trayResources;
            }
        }

        void InitializeAppearance()
        {
            var resources = window == null ? trayResources : window.Resources;
            // WPF can freeze brushes shared by a resource dictionary or style.
            // Binding their colours keeps the displayed brushes live.
            foreach (var entry in AppearancePalette.Original)
            {
                var source = new SolidColorBrush(entry.Value);
                var brush = new SolidColorBrush();
                BindingOperations.SetBinding(
                    brush,
                    SolidColorBrush.ColorProperty,
                    new Binding("Color") { Source = source }
                );
                resources[entry.Key] = brush;
                appearanceSources.Add(entry.Key, source);
            }
            ApplyAppearance(AppearancePalette.Resolve(settings));
        }

        internal Brush ThemeBrush(string key)
        {
            return (Brush)QuickResources[key];
        }

        void ApplyAppearance(AppearancePalette palette)
        {
            foreach (var entry in palette.Colors())
            {
                appearanceSources[entry.Key].Color = entry.Value;
            }
        }
    }
}
