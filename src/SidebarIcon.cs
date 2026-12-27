using System;
using System.Windows;
using System.Windows.Media;

namespace EmberRGB
{
    public enum SidebarIconKind
    {
        Monitoring,
        Specs,
        Lighting,
        Ambient,
        Mouse,
        Preferences,
        Displays,
        HomeAssistant,
        Scenes,
    }

    // Original, shared-weight vector artwork; no font glyph or bitmap scaling.
    public sealed class SidebarIcon : FrameworkElement
    {
        public SidebarIconKind Kind { get; set; }
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
            "IsActive",
            typeof(bool),
            typeof(SidebarIcon),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender)
        );
        public bool IsActive
        {
            get { return (bool)GetValue(IsActiveProperty); }
            set { SetValue(IsActiveProperty, value); }
        }

        static Geometry Shape(string data)
        {
            var shape = Geometry.Parse(data);
            shape.Freeze();
            return shape;
        }

        static readonly Geometry[] shapes =
        {
            Shape("M 3,3 L 3,21 L 24,21 M 7,15 L 11,11 L 15,14 L 22,6"),
            Shape(
                "M 3,6 L 25,6 L 25,18 L 3,18 Z M 1,4 L 1,21 M 7,18 L 7,21 M 11,18 L 11,21 M 15,18 L 15,21 M 6,9 L 8,9 M 6,12 L 8,12 M 6,15 L 8,15 M 16,8 A 4,4 0 1 0 16,16 A 4,4 0 1 0 16,8"
            ),
            Shape(
                "M 11,17 C 11,13 7,13 7,8 C 7,0 21,0 21,8 C 21,13 17,13 17,17 Z M 11,20 L 17,20 M 13,23 L 15,23"
            ),
            Shape(
                "M 7,6 L 21,6 Q 22,6 22,7 L 22,17 Q 22,18 21,18 L 7,18 Q 6,18 6,17 L 6,7 Q 6,6 7,6 Z M 14,18 L 14,22 M 10,22 L 18,22"
            ),
            Shape("M 7,8 C 7,-1 21,-1 21,8 L 21,15 C 21,24 7,24 7,15 Z M 14,3 L 14,8"),
            Shape("M 3,5 L 25,5 M 3,12 L 25,12 M 3,19 L 25,19"),
            Shape("M 3,3 L 25,3 L 25,18 L 3,18 Z M 14,18 L 14,22 M 9,22 L 19,22"),
            Shape("M 3,11 L 14,2 L 25,11 M 6,9 L 6,22 L 22,22 L 22,9 M 11,22 L 11,15 L 17,15 L 17,22"),
            Shape("M 3,7 L 14,2 L 25,7 L 14,12 Z M 3,12 L 14,17 L 25,12 M 3,17 L 14,22 L 25,17"),
        };

        static Pen Ink(Brush brush, double thickness)
        {
            return new Pen(brush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
        }

        static readonly Geometry ambientStrip = Shape("M 2,16 L 2,5 Q 2,2 5,2 L 23,2 Q 26,2 26,5 L 26,16");

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double scale = Math.Min(ActualWidth / 28, ActualHeight / 24);
            if (scale <= 0)
                return;
            dc.PushTransform(
                new TranslateTransform((ActualWidth - 28 * scale) / 2, (ActualHeight - 24 * scale) / 2)
            );
            dc.PushTransform(new ScaleTransform(scale, scale));
            var ink = AppearancePalette.DrawingBrush(this, IsActive ? "AccentBrush" : "MutedBrush");
            var pen = Ink(ink, 1.5);
            dc.DrawGeometry(null, pen, shapes[(int)Kind]);
            if (Kind == SidebarIconKind.Ambient)
                dc.DrawGeometry(null, Ink(ink, 1.7), ambientStrip);
            if (Kind == SidebarIconKind.Preferences)
            {
                var fill = AppearancePalette.DrawingBrush(this, "ChromeBrush");
                dc.DrawEllipse(fill, pen, new Point(10, 5), 2.5, 2.5);
                dc.DrawEllipse(fill, pen, new Point(18, 12), 2.5, 2.5);
                dc.DrawEllipse(fill, pen, new Point(10, 19), 2.5, 2.5);
            }
            dc.Pop();
            dc.Pop();
        }
    }
}
