using System.Windows;
using System.Windows.Media;

namespace EmberRGB
{
    // Small line icon at the same visual weight as the other navigation glyphs.
    public sealed class GraphicsCardIcon : FrameworkElement
    {
        static readonly Pen outline = new Pen(new SolidColorBrush(Color.FromRgb(241, 237, 232)), 1.1);

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRoundedRectangle(null, outline, new Rect(0.8, 3.2, 12.7, 8.6), 1, 1);
            dc.DrawEllipse(null, outline, new Point(5.2, 7.5), 2.6, 2.6);
            dc.DrawLine(outline, new Point(3.4, 5.7), new Point(7, 9.3));
            dc.DrawLine(outline, new Point(3.4, 9.3), new Point(7, 5.7));
            dc.DrawLine(outline, new Point(9.4, 5.7), new Point(11.5, 5.7));
            dc.DrawLine(outline, new Point(9.4, 8), new Point(11.5, 8));
            dc.DrawLine(outline, new Point(14.8, 1.5), new Point(14.8, 14.3));
            dc.DrawLine(outline, new Point(13.6, 1.5), new Point(15.5, 1.5));
            dc.DrawLine(outline, new Point(4, 12.3), new Point(10.6, 12.3));
        }
    }
}
