using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;
using EmberRGB;

internal static class Lifecycle {
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string AppDir = Path.Combine(Local, "Programs", "EmberRGB");
    private static readonly string AppExe = Path.Combine(AppDir, "EmberRGB.exe");

    [STAThread]
    private static int Main(string[] args) {
        bool interactive = args.Length > 1 && (args[1] == "3" || args[1] == "4" || args[1] == "5");
        try {
            if (args.Length < 2) return 87;
            switch (args[0]) {
                case "check":
                    return CheckRunning(interactive);
                case "integrations":
                    return RemoveIntegrations(interactive);
                case "protected":
                    return RemoveProtected(args[1]);
                case "cleanup":
                    RemoveStartup();
                    RemoveSetupCache();
                    bool purge = args.Length == 3 && args[2] == "1";
                    if (!purge && interactive && Directory.Exists(Path.Combine(Local, "EmberRGB")))
                        purge = MessageBox.Show("Also delete this account’s EmberRGB settings, scenes, profiles and update cache? Choose No to keep them.",
                            "Uninstall EmberRGB", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                    if (purge) RemoveSettings(Path.Combine(Local, "EmberRGB"));
                    return 0;
                default:
                    return 87;
            }
        } catch (Exception error) {
            if (interactive) MessageBox.Show(error.GetBaseException().Message, "EmberRGB Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int CheckRunning(bool interactive) {
        string[] paths = { AppExe, Path.Combine(AppDir, "AmbientLite", "AmbientLite.exe") };
        foreach (string path in paths) {
            if (!File.Exists(path)) continue;
            while (IsRunning(path)) {
                if (!interactive || MessageBox.Show("Exit " + Path.GetFileNameWithoutExtension(path) +
                    " from its tray menu, then choose Retry to continue setup.", "EmberRGB Setup",
                    MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry) return 1;
            }
        }
        return 0;
    }

    private static bool IsRunning(string path) {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))) using (process) {
            try {
                if (String.Equals(process.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase)) return true;
            } catch (InvalidOperationException) { /* process exited */ }
              catch (Win32Exception) { /* different account or inaccessible process: MSI also checks files in use */ }
        }
        return false;
    }

    private static int RemoveIntegrations(bool interactive) {
        string sid = WindowsIdentity.GetCurrent().User.Value;
        if (!NetworkRegistration.IsReady() && HomeAssistantSetup.OwnerSid != sid) return 0;
        var principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
        if (principal.IsInRole(WindowsBuiltInRole.Administrator)) return RemoveProtected(sid);
        if (!interactive) return 1;
        if (MessageBox.Show("Removing the optional app traffic or Home Assistant registration and its saved bridge credentials needs Windows approval. Cancel to keep this installation.",
                "Uninstall EmberRGB", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return 1;
        // Windows Installer extracts Binary actions with a .tmp suffix. Start an
        // identical .exe and deny changes to it through the approval and execution.
        string image = Path.Combine(Path.GetTempPath(), "EmberRGB.Uninstall." + Guid.NewGuid().ToString("N") + ".exe");
        string original = Assembly.GetExecutingAssembly().Location;
        File.Copy(original, image, false);
        try {
            using (var locked = new FileStream(image, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var packaged = File.OpenRead(original))
            using (var sha = SHA256.Create()) {
                if (Convert.ToBase64String(sha.ComputeHash(locked)) != Convert.ToBase64String(sha.ComputeHash(packaged)))
                    throw new IOException("The uninstall helper did not match the installed package.");
                using (var process = Process.Start(new ProcessStartInfo(image, "protected " + sid)
                        { UseShellExecute = true, Verb = "runas" })) {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
        } finally { File.Delete(image); }
    }

    private static int RemoveProtected(string sid) {
        if (sid != WindowsIdentity.GetCurrent().User.Value || !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return 2;
        if (NetworkRegistration.IsReady() && NetworkRegistration.Install(sid, true) != 0) return 1;
        if (HomeAssistantSetup.OwnerSid == sid && HomeAssistantSetup.Install(sid, true) != 0) return 1;
        return 0;
    }

    private static void RemoveStartup() {
        string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "EmberRGB.lnk");
        if (File.Exists(link)) {
            object shell = null, shortcut = null;
            try {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[]{link});
                var target = (string)shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                if (String.Equals(target, AppExe, StringComparison.OrdinalIgnoreCase)) File.Delete(link);
            } finally {
                if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) {
            if (key == null) return;
            var command = key.GetValue("EmberRGB") as string;
            if (command == null) return;
            foreach (string suffix in new[]{"", " --startup"})
                if (String.Equals(command.Trim(), "\"" + AppExe + "\"" + suffix, StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(command.Trim(), AppExe + suffix, StringComparison.OrdinalIgnoreCase)) {
                    key.DeleteValue("EmberRGB", false);
                    break;
                }
        }
    }

    private static void RemoveSetupCache() {
        string root = Path.Combine(Local, "EmberRGB");
        string cache = Path.Combine(root, "SetupCache");
        if (!Directory.Exists(cache) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(cache) & FileAttributes.ReparsePoint) != 0) return;
        foreach (string media in Directory.GetFiles(cache, "*.msi")) {
            if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(media), @"\A[0-9A-F]{64}\.msi\z")) {
                try { File.Delete(media); } catch (IOException) { /* Windows Installer may still hold its source media. */ }
            }
        }
        if (Directory.GetFileSystemEntries(cache).Length == 0) Directory.Delete(cache);
    }

    private static void RemoveSettings(string directory) {
        if (!Directory.Exists(directory)) return;
        // A redirected settings root or nested junction may point into a shared program.
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Settings contain a redirected directory and were retained.");
        foreach (string path in Directory.GetFiles(directory)) File.Delete(path);
        foreach (string child in Directory.GetDirectories(directory)) {
            if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) Directory.Delete(child);
            else RemoveSettings(child);
        }
        Directory.Delete(directory);
    }
}
