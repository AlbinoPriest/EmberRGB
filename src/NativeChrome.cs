using System;
using System.Runtime.InteropServices;

namespace EmberRGB
{
    static class NativeChrome
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void Apply(IntPtr window)
        {
            int dark = 1;
            DwmSetWindowAttribute(window, 20, ref dark, 4);
        }
    }
}
