using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace EmberRGB
{
    public static class StartupRegistration
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        static string Shortcut
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                    "EmberRGB.lnk"
                );
            }
        }

        static bool Allowed(string group, string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Approved + group))
            {
                var value = key == null ? null : key.GetValue(name) as byte[];
                return value == null || value.Length == 0 || (value[0] != 3 && value[0] != 7);
            }
        }

        public static bool Enabled
        {
            get
            {
                if (File.Exists(Shortcut) && Allowed("StartupFolder", "EmberRGB.lnk"))
                    return true;
                using (var key = Registry.CurrentUser.OpenSubKey(Run))
                    return key != null && key.GetValue("EmberRGB") != null && Allowed("Run", "EmberRGB");
            }
        }

        public static void Set(bool enabled, string executable)
        {
            if (enabled)
            {
                WriteShortcut(Shortcut, executable);
                using (var key = Registry.CurrentUser.OpenSubKey(Approved + "StartupFolder", true))
                {
                    if (key != null)
                        key.DeleteValue("EmberRGB.lnk", false);
                }
            }
            else if (File.Exists(Shortcut))
                File.Delete(Shortcut);
            // Keep one startup mechanism, including when migrating older previews.
            using (var key = Registry.CurrentUser.OpenSubKey(Run, true))
            {
                if (key != null)
                    key.DeleteValue("EmberRGB", false);
            }
        }

        public static void WriteShortcut(string path, string executable)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            object shell = null,
                shortcut = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                shortcut = shell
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
                        new[] { "TargetPath", Path.GetFullPath(executable) },
                        new[] { "Arguments", "--startup" },
                        new[] { "WorkingDirectory", Path.GetDirectoryName(Path.GetFullPath(executable)) },
                        new[] { "Description", "Start EmberRGB at sign-in" },
                        new[] { "IconLocation", Path.GetFullPath(executable) + ",0" },
                    }
                )
                    shortcut
                        .GetType()
                        .InvokeMember(
                            pair[0],
                            BindingFlags.SetProperty,
                            null,
                            shortcut,
                            new object[] { pair[1] }
                        );
                shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null)
                    Marshal.FinalReleaseComObject(shortcut);
                if (shell != null)
                    Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    public static class StartupLog
    {
        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                string path = Path.Combine(Settings.Folder, "startup.log");
                if (File.Exists(path) && new FileInfo(path).Length > 128 * 1024)
                    File.Move(path, path + "." + DateTime.UtcNow.Ticks + ".old");
                File.AppendAllText(
                    path,
                    DateTimeOffset.Now.ToString("o") + " " + message + Environment.NewLine
                );
            }
            catch { }
        }
    }
}
