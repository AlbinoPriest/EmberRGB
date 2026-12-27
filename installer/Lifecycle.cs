using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Forms;
using EmberRGB;
using Microsoft.Win32;

internal static class Lifecycle
{
    private static readonly string Local = Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData
    );
    private static readonly string AppDir = Path.Combine(Local, "Programs", "EmberRGB");
    private static readonly string AppExe = Path.Combine(AppDir, "EmberRGB.exe");

    [STAThread]
    private static int Main(string[] args)
    {
        bool interactive = args.Length > 1 && (args[1] == "3" || args[1] == "4" || args[1] == "5");
        try
        {
            if (args.Length < 2)
                return 87;
            switch (args[0])
            {
                case "check":
                    return CheckRunning(interactive);
                case "preflight":
                    return Preflight(interactive);
                case "resume":
                    using (
                        var tracked = Registry.CurrentUser.OpenSubKey(@"Software\EmberRGB\Installer\Files")
                    )
                    {
                        if (File.Exists(AppExe) || (tracked != null && tracked.ValueCount > 0))
                            throw new IOException("Uninstall EmberRGB before retrying cleanup.");
                    }
                    using (var pending = Registry.CurrentUser.OpenSubKey(PendingKey))
                    {
                        bool removeSettings =
                            pending != null && Object.Equals(pending.GetValue("RemoveSettings"), 1);
                        return FinishUninstall(interactive, removeSettings);
                    }
                case "--approved-remove":
                    return NetworkRegistration.Approved(args);
                case "protected":
                    return RemoveProtected(args[1]);
                case "cleanup":
                    // This action runs only after MSI has committed the desktop uninstall.
                    bool purge = args.Length == 3 && args[2] == "1";
                    if (!purge && interactive && Directory.Exists(Path.Combine(Local, "EmberRGB")))
                        purge =
                            MessageBox.Show(
                                "Also delete this account’s EmberRGB settings, scenes, profiles and update cache? Choose No to keep them.",
                                "Uninstall EmberRGB",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question,
                                MessageBoxDefaultButton.Button2
                            ) == DialogResult.Yes;
                    FinishUninstall(interactive, purge);
                    return 0;
                default:
                    return 87;
            }
        }
        catch (Exception error)
        {
            if (interactive)
                MessageBox.Show(
                    error.GetBaseException().Message,
                    "EmberRGB Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            return 1;
        }
    }

    private static int CheckRunning(bool interactive)
    {
        while (LegacyUpdaterRunning())
        {
            if (
                !interactive
                || MessageBox.Show(
                    "A previous EmberRGB update is waiting or replacing files. Let it finish before continuing.",
                    "EmberRGB Setup",
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Information
                ) != DialogResult.Retry
            )
                return 1;
        }
        string[] paths = { AppExe, Path.Combine(AppDir, "AmbientLite", "AmbientLite.exe") };
        foreach (string path in paths)
        {
            if (!File.Exists(path))
                continue;
            while (IsRunning(path))
            {
                if (
                    !interactive
                    || MessageBox.Show(
                        "Exit "
                            + Path.GetFileNameWithoutExtension(path)
                            + " from its tray menu, then choose Retry to continue setup.",
                        "EmberRGB Setup",
                        MessageBoxButtons.RetryCancel,
                        MessageBoxIcon.Information
                    ) != DialogResult.Retry
                )
                    return 1;
            }
        }
        return 0;
    }

    private static bool LegacyUpdaterRunning()
    {
        string updates = Path.GetFullPath(Path.Combine(Local, "EmberRGB", "Updates"));
        foreach (var process in Process.GetProcessesByName("Updater"))
            using (process)
            {
                try
                {
                    string path = process.MainModule.FileName;
                    if (
                        !String.Equals(
                            Path.GetFileName(path),
                            "Updater.exe",
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        continue;
                    string folder = Path.GetDirectoryName(path);
                    Guid id;
                    if (
                        String.Equals(
                            Path.GetDirectoryName(folder),
                            updates,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && Guid.TryParseExact(Path.GetFileName(folder), "N", out id)
                        && IsUpdatePlan(Path.Combine(folder, "plan.json"))
                    )
                        return true;
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        return false;
    }

    [DataContract]
    private sealed class StageManifest
    {
        [DataMember]
        public int Schema { get; set; }

        [DataMember]
        public int ControlProtocol { get; set; }

        [DataMember]
        public string Product { get; set; }
    }

    private static bool IsUpdatePlan(string file)
    {
        if (!File.Exists(file) || new FileInfo(file).Length > 1024 * 1024)
            return false;
        try
        {
            using (var stream = File.OpenRead(file))
            {
                var manifest = (StageManifest)
                    new DataContractJsonSerializer(typeof(StageManifest)).ReadObject(stream);
                return manifest != null
                    && manifest.Schema == 1
                    && manifest.ControlProtocol == 1
                    && (manifest.Product == "EmberRGB" || manifest.Product == "AmbientLite");
            }
        }
        catch (SerializationException)
        {
            return false;
        }
    }

    private static bool IsRunning(string path)
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using (process)
            {
                try
                {
                    if (String.Equals(process.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (InvalidOperationException)
                { /* process exited */
                }
                catch (Win32Exception)
                { /* different account or inaccessible process: MSI also checks files in use */
                }
            }
        return false;
    }

    private const string PendingKey = @"Software\EmberRGB\PendingRemoval";

    private static bool HasIntegrations(string sid)
    {
        return NetworkRegistration.HasOwnedRegistration
            || NetworkRegistration.PendingRemoval
            || HomeAssistantSetup.OwnerSid == sid;
    }

    private static int Preflight(bool interactive)
    {
        string sid = WindowsIdentity.GetCurrent().User.Value;
        if (!HasIntegrations(sid))
            return 0;
        if (!HomeAssistantSetup.CanRemoveOwnedService(sid))
            throw new IOException(
                "The Home Assistant bridge has a pending operation or its installation could not be verified. Finish that operation and retry uninstall."
            );
        if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            return 0;
        if (!interactive)
            return 1;
        return
            MessageBox.Show(
                "After EmberRGB is uninstalled, Windows will ask permission to remove this account's optional registrations and bridge credentials. If you decline, run EmberRGB Setup again to finish cleanup.",
                "Uninstall EmberRGB",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information
            ) == DialogResult.OK
            ? 0
            : 1;
    }

    private static int FinishUninstall(bool interactive, bool purge)
    {
        // Persist only the explicitly selected cleanup scope. After a committed
        // uninstall an access-denied/locked file must be recoverable by Setup.
        using (var state = Registry.CurrentUser.CreateSubKey(PendingKey))
            state.SetValue("RemoveSettings", purge ? 1 : 0);
        string problem = null;
        try
        {
            RemoveStartup();
            RemoveSetupCache();
            string sid = WindowsIdentity.GetCurrent().User.Value;
            if (HasIntegrations(sid))
            {
                var principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
                int result =
                    principal.IsInRole(WindowsBuiltInRole.Administrator) ? RemoveProtected(sid)
                    : interactive ? ElevateRemoval(sid)
                    : 1;
                if (result != 0)
                    throw new IOException(
                        "Optional registrations still need Windows approval or are in use."
                    );
            }
            if (purge)
                RemoveSettings(Path.Combine(Local, "EmberRGB"));
            Registry.CurrentUser.DeleteSubKey(PendingKey, false);
            return 0;
        }
        catch (Exception error)
        {
            problem = error.GetBaseException().Message;
        }
        if (interactive)
            MessageBox.Show(
                "The desktop uninstall has finished. "
                    + problem
                    + "\nOpen the original EmberRGB Setup again to finish cleanup for this account.",
                "EmberRGB cleanup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
        return 1;
    }

    private static int ElevateRemoval(string sid)
    {
        // Windows Installer extracts Binary actions with a .tmp suffix. Start an
        // identical .exe and deny changes to it through the approval and execution.
        string image = Path.Combine(
            Path.GetTempPath(),
            "EmberRGB.Uninstall." + Guid.NewGuid().ToString("N") + ".exe"
        );
        string original = Assembly.GetExecutingAssembly().Location;
        File.Copy(original, image, false);
        try
        {
            using (var locked = new FileStream(image, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var packaged = File.OpenRead(original))
            using (var sha = SHA256.Create())
            {
                if (
                    Convert.ToBase64String(sha.ComputeHash(locked))
                    != Convert.ToBase64String(sha.ComputeHash(packaged))
                )
                    throw new IOException("The uninstall helper did not match the installed package.");
                if (HomeAssistantSetup.OwnerSid != sid)
                    return NetworkRegistration.Approve(image, "remove");
                using (
                    var process = Process.Start(
                        new ProcessStartInfo(image, "protected " + sid)
                        {
                            UseShellExecute = true,
                            Verb = "runas",
                        }
                    )
                )
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
        }
        finally
        {
            File.Delete(image);
        }
    }

    private static int RemoveProtected(string sid)
    {
        if (
            sid != WindowsIdentity.GetCurrent().User.Value
            || !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)
        )
            return 2;
        if (!HomeAssistantSetup.CanRemoveOwnedService(sid))
            return 1;
        if (HomeAssistantSetup.OwnerSid == sid && HomeAssistantSetup.Install(sid, true) != 0)
            return 1;
        if (
            (NetworkRegistration.HasOwnedRegistration || NetworkRegistration.PendingRemoval)
            && NetworkRegistration.Install(sid, true) != 0
        )
            return 1;
        return 0;
    }

    private static void RemoveStartup()
    {
        string link = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            "EmberRGB.lnk"
        );
        if (File.Exists(link))
        {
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
                        new object[] { link }
                    );
                var target = (string)
                    shortcut
                        .GetType()
                        .InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                if (String.Equals(target, AppExe, StringComparison.OrdinalIgnoreCase))
                    File.Delete(link);
            }
            finally
            {
                if (shortcut != null)
                    Marshal.FinalReleaseComObject(shortcut);
                if (shell != null)
                    Marshal.FinalReleaseComObject(shell);
            }
        }
        using (
            var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)
        )
        {
            if (key == null)
                return;
            RemoveRunValue(key, "EmberRGB", AppExe, new[] { "", " --startup", " --tray" });
            RemoveRunValue(
                key,
                "AmbientLite",
                Path.Combine(AppDir, "AmbientLite", "AmbientLite.exe"),
                new[] { " --startup" }
            );
        }
    }

    private static void RemoveRunValue(RegistryKey key, string name, string exe, string[] suffixes)
    {
        var command = key.GetValue(name) as string;
        if (command == null)
            return;
        foreach (string suffix in suffixes)
        {
            if (
                String.Equals(command.Trim(), "\"" + exe + "\"" + suffix, StringComparison.OrdinalIgnoreCase)
                || String.Equals(command.Trim(), exe + suffix, StringComparison.OrdinalIgnoreCase)
            )
            {
                key.DeleteValue(name, false);
                return;
            }
        }
    }

    private static void RemoveSetupCache()
    {
        string root = Path.Combine(Local, "EmberRGB");
        string cache = Path.Combine(root, "SetupCache");
        if (
            !Directory.Exists(cache)
            || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0
            || (File.GetAttributes(cache) & FileAttributes.ReparsePoint) != 0
        )
            return;
        foreach (string media in Directory.GetFiles(cache, "*.msi"))
        {
            if (
                System.Text.RegularExpressions.Regex.IsMatch(
                    Path.GetFileName(media),
                    @"\A[0-9A-F]{64}\.msi\z"
                )
            )
            {
                File.Delete(media);
            }
        }
        if (Directory.GetFileSystemEntries(cache).Length == 0)
            Directory.Delete(cache);
    }

    private static void RemoveSettings(string directory)
    {
        if (!Directory.Exists(directory))
            return;
        // A redirected settings root or nested junction may point into a shared program.
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Settings contain a redirected directory and were retained.");
        foreach (string path in Directory.GetFiles(directory))
            File.Delete(path);
        foreach (string child in Directory.GetDirectories(directory))
        {
            if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(child);
            else
                RemoveSettings(child);
        }
        Directory.Delete(directory);
    }
}
