using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EmberRGB
{
    public sealed class ColourWheel : FrameworkElement
    {
        readonly WriteableBitmap bitmap;
        Point marker = new Point(0.65, 0.35);
        public event Action<Color> ColourChanged;

        public ColourWheel()
        {
            Width = 220;
            Height = 220;
            Focusable = true;
            Cursor = Cursors.Cross;
            const int size = 220;
            byte[] pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double dx = (x - 109.5) / 108,
                    dy = (y - 109.5) / 108,
                    s = Math.Sqrt(dx * dx + dy * dy);
                if (s > 1)
                    continue;
                Color c = FromHsv((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360, s);
                int i = (y * size + x) * 4;
                pixels[i] = c.B;
                pixels[i + 1] = c.G;
                pixels[i + 2] = c.R;
                pixels[i + 3] = 255;
            }
            bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
            bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
            bitmap.Freeze();
            MouseLeftButtonDown += (s, e) =>
            {
                Focus();
                CaptureMouse();
                Pick(e.GetPosition(this));
            };
            MouseMove += (s, e) =>
            {
                if (IsMouseCaptured)
                    Pick(e.GetPosition(this));
            };
            MouseLeftButtonUp += (s, e) => ReleaseMouseCapture();
            KeyDown += (s, e) =>
            {
                double step = e.KeyboardDevice.Modifiers == ModifierKeys.Shift ? 0.05 : 0.015;
                if (e.Key == Key.Left)
                    marker.X -= step;
                else if (e.Key == Key.Right)
                    marker.X += step;
                else if (e.Key == Key.Up)
                    marker.Y -= step;
                else if (e.Key == Key.Down)
                    marker.Y += step;
                else
                    return;
                Pick(new Point(marker.X * 220, marker.Y * 220));
                e.Handled = true;
            };
            System.Windows.Automation.AutomationProperties.SetName(
                this,
                "Colour wheel. Use arrow keys to choose a colour."
            );
        }

        public static Color FromHsv(double h, double s)
        {
            double c = s,
                x = c * (1 - Math.Abs((h / 60) % 2 - 1)),
                m = 1 - c,
                r = 0,
                g = 0,
                b = 0;
            if (h < 60)
            {
                r = c;
                g = x;
            }
            else if (h < 120)
            {
                r = x;
                g = c;
            }
            else if (h < 180)
            {
                g = c;
                b = x;
            }
            else if (h < 240)
            {
                g = x;
                b = c;
            }
            else if (h < 300)
            {
                r = x;
                b = c;
            }
            else
            {
                r = c;
                b = x;
            }
            return Color.FromRgb(
                (byte)Math.Round((r + m) * 255),
                (byte)Math.Round((g + m) * 255),
                (byte)Math.Round((b + m) * 255)
            );
        }

        public void SetColour(Color colour)
        {
            double r = colour.R / 255.0,
                g = colour.G / 255.0,
                b = colour.B / 255.0,
                max = Math.Max(r, Math.Max(g, b)),
                min = Math.Min(r, Math.Min(g, b)),
                delta = max - min,
                hue = 0,
                saturation = max == 0 ? 0 : delta / max;
            if (delta > 0)
            {
                if (max == r)
                    hue = 60 * ((g - b) / delta % 6);
                else if (max == g)
                    hue = 60 * ((b - r) / delta + 2);
                else
                    hue = 60 * ((r - g) / delta + 4);
            }
            double radians = hue * Math.PI / 180;
            marker = new Point(
                (110 + 108 * saturation * Math.Cos(radians)) / 220,
                (110 + 108 * saturation * Math.Sin(radians)) / 220
            );
            InvalidateVisual();
        }

        void Pick(Point p)
        {
            double dx = (p.X - 110) / 108,
                dy = (p.Y - 110) / 108,
                s = Math.Sqrt(dx * dx + dy * dy);
            if (s > 1)
            {
                dx /= s;
                dy /= s;
                s = 1;
            }
            marker = new Point((110 + 108 * dx) / 220, (110 + 108 * dy) / 220);
            InvalidateVisual();
            if (ColourChanged != null)
                ColourChanged(FromHsv((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360, s));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawImage(bitmap, new Rect(0, 0, 220, 220));
            dc.DrawEllipse(null, new Pen(Brushes.Black, 4), new Point(marker.X * 220, marker.Y * 220), 6, 6);
            dc.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(marker.X * 220, marker.Y * 220), 6, 6);
            if (IsKeyboardFocused)
                dc.DrawEllipse(null, new Pen(Brushes.White, 1), new Point(110, 110), 109, 109);
        }
    }
}
