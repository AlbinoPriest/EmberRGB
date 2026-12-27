using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using EmberRGB;

class StartupRegistrationTests
{
    [STAThread]
    static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "EmberRGB-startup-" + Guid.NewGuid().ToString("N"));
        object shell = null,
            link = null;
        try
        {
            string exe = Path.Combine(folder, "App with spaces", "EmberRGB.exe"),
                path = Path.Combine(folder, "EmberRGB.lnk");
            StartupRegistration.WriteShortcut(path, exe);
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            link = shell
                .GetType()
                .InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { path }
                );
            foreach (
                var pair in new[]
                {
                    new[] { "TargetPath", exe },
                    new[] { "Arguments", "--startup" },
                    new[] { "WorkingDirectory", Path.GetDirectoryName(exe) },
                }
            )
            {
                string value = (string)
                    link.GetType().InvokeMember(pair[0], BindingFlags.GetProperty, null, link, null);
                if (!String.Equals(value, pair[1], StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Shortcut " + pair[0] + " did not round-trip.");
            }
            Console.WriteLine(
                "PASS: native startup shortcut target, tray arguments and working folder with spaces; isolated temporary shortcut only."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
        finally
        {
            if (link != null)
                Marshal.FinalReleaseComObject(link);
            if (shell != null)
                Marshal.FinalReleaseComObject(shell);
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }
}
