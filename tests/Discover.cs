using System;
using EmberRGB;

class Discover
{
    static void Main()
    {
        foreach (var d in Hid.Enumerate())
        {
            Console.WriteLine(d);
            Console.WriteLine(d.Path);
        }
    }
}
