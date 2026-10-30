using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EmberRGB {
 static class AppIcon {
  public static ImageSource WindowIcon() {
   using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.Icon")) {
    var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    bitmap.Freeze(); return bitmap;
   }
  }
  public static System.Drawing.Icon TrayIcon() {
   using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.Icon"))
   using (var icon = new System.Drawing.Icon(stream, 32, 32)) return (System.Drawing.Icon)icon.Clone();
  }
 }
}
