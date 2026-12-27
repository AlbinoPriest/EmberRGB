using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmberRGB;

class ProbeMonitor
{
    static int Main()
    {
        try
        {
            var d = Hid.Enumerate().Single(x => x.Vid == 0x0B05 && x.Pid == 0x1D38 && x.UsagePage == 0xFF72);
            using (var s = Hid.OpenExclusive(d))
            {
                Query(s).GetAwaiter().GetResult();
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    static async Task Query(FileStream s)
    {
        byte[] b = new byte[65];
        var read = s.ReadAsync(b, 0, 65);
        byte[] req = new byte[65];
        req[0] = 0xEC;
        req[1] = 0xB0;
        await s.WriteAsync(req, 0, 65);
        if (await Task.WhenAny(read, Task.Delay(1500)) != read)
        {
            s.Dispose();
            throw new IOException("Monitor query timeout");
        }
        Console.WriteLine("Config (" + (await read) + " bytes): " + BitConverter.ToString(b));
    }
}
