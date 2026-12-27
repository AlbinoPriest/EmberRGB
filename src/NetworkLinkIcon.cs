using System;
using System.Windows;
using System.Windows.Media;

namespace EmberRGB
{
    public enum NetworkLinkKind
    {
        Offline,
        Ethernet,
        Wifi,
        Mixed,
    }

    public sealed class NetworkLinkIcon : FrameworkElement
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            "Kind",
            typeof(NetworkLinkKind),
            typeof(NetworkLinkIcon),
            new FrameworkPropertyMetadata(
                NetworkLinkKind.Offline,
                FrameworkPropertyMetadataOptions.AffectsRender
            )
        );
        public NetworkLinkKind Kind
        {
            get { return (NetworkLinkKind)GetValue(KindProperty); }
            set { SetValue(KindProperty, value); }
        }

        static Geometry Shape(string data)
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        static readonly Geometry ethernet = Shape(
                "M 2.5,3.5 L 13.5,3.5 L 13.5,11.5 L 10.5,11.5 L 10.5,14 L 5.5,14 L 5.5,11.5 L 2.5,11.5 Z M 5,4 L 5,7 M 8,4 L 8,7 M 11,4 L 11,7"
            ),
            wifi = Shape("M 1.5,5.5 Q 8,-0.5 14.5,5.5 M 4,8 Q 8,4 12,8 M 6.5,10.5 Q 8,9 9.5,10.5"),
            mixed = Shape(
                "M 2,3 L 6,3 L 6,7 L 2,7 Z M 10,9 L 14,9 L 14,13 L 10,13 Z M 4,7 L 4,11 L 10,11 M 6,5 L 12,5 L 12,9"
            );

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double scale = Math.Min(ActualWidth / 16, ActualHeight / 16);
            if (scale <= 0)
                return;
            var ink = AppearancePalette.DrawingBrush(this, "MutedBrush");
            var pen = new Pen(ink, 1.25)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(
                null,
                pen,
                Kind == NetworkLinkKind.Wifi ? wifi
                    : Kind == NetworkLinkKind.Mixed ? mixed
                    : ethernet
            );
            if (Kind == NetworkLinkKind.Wifi)
                dc.DrawEllipse(ink, null, new Point(8, 13), 1, 1);
            dc.Pop();
        }
    }
}
