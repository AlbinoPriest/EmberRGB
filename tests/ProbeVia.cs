// Read-only VIA queries. No keymap, EEPROM, lighting, reset or bootloader commands.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmberRGB;

class ProbeVia
{
    static async Task Query(FileStream s, byte command, byte value)
    {
        byte[] request = new byte[33];
        request[1] = command;
        request[2] = value;
        byte[] answer = new byte[33];
        var read = s.ReadAsync(answer, 0, answer.Length);
        await s.WriteAsync(request, 0, request.Length);
        if (await Task.WhenAny(read, Task.Delay(1500)) != read)
        {
            s.Dispose();
            throw new IOException("VIA query timeout");
        }
        Console.WriteLine(
            "Command "
                + command.ToString("X2")
                + " value "
                + value.ToString("X2")
                + ": "
                + BitConverter.ToString(answer, 0, await read)
        );
    }

    static int Main()
    {
        try
        {
            var d = Hid.Enumerate()
                .Single(x => x.Vid == 0x320F && x.Pid == 0x5044 && x.UsagePage == 0xFF60 && x.Usage == 0x61);
            using (var s = Hid.OpenExclusive(d))
            {
                Query(s, 1, 0).GetAwaiter().GetResult();
                Query(s, 2, 4).GetAwaiter().GetResult();
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
