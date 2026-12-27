using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;

namespace EmberRGB
{
    static class AppIcon
    {
        public static ImageSource Mark(Brush brush)
        {
            var drawing = new DrawingGroup();
            var xml = new XmlDocument();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.Mark"))
                xml.Load(stream);
            // Transparent bounds keep the same optical spacing at every UI size.
            drawing.Children.Add(
                new GeometryDrawing(
                    Brushes.Transparent,
                    null,
                    new RectangleGeometry(new System.Windows.Rect(0, 0, 100, 100))
                )
            );
            foreach (XmlNode node in xml.DocumentElement.ChildNodes)
            {
                var path = node as XmlElement;
                if (path == null || path.LocalName != "path")
                    continue;
                drawing.Children.Add(
                    new GeometryDrawing(brush, null, Geometry.Parse(path.GetAttribute("d")))
                );
            }
            return new DrawingImage(drawing);
        }

        public static ImageSource WindowIcon()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.Icon"))
            {
                var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                bitmap.Freeze();
                return bitmap;
            }
        }

        public static System.Drawing.Icon TrayIcon()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.TrayIcon"))
            using (
                var icon = new System.Drawing.Icon(
                    stream,
                    System.Windows.Forms.SystemInformation.SmallIconSize
                )
            )
                return (System.Drawing.Icon)icon.Clone();
        }
    }
}
