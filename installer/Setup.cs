using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("EmberRGB Setup")]
[assembly: AssemblyVersion("0.20.0.0")]
[assembly: AssemblyFileVersion("0.20.0.0")]

internal static class Setup
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (BundledHardwareSetup.IsProvisioning(args))
        {
            try
            {
                return BundledHardwareSetup.Run();
            }
            catch
            {
                return 1603;
            }
        }
        bool quiet = false,
            launch = true,
            cleanup = false,
            hardware = true,
            explicitHardware = false;
        foreach (string arg in args)
        {
            if (String.Equals(arg, "/quiet", StringComparison.OrdinalIgnoreCase))
                quiet = true;
            else if (String.Equals(arg, "/nolaunch", StringComparison.OrdinalIgnoreCase))
                launch = false;
            else if (String.Equals(arg, "/cleanup", StringComparison.OrdinalIgnoreCase))
                cleanup = true;
            else if (String.Equals(arg, "/hardware", StringComparison.OrdinalIgnoreCase))
            {
                hardware = true;
                explicitHardware = true;
            }
            else if (String.Equals(arg, "/nohardware", StringComparison.OrdinalIgnoreCase))
            {
                hardware = false;
                explicitHardware = true;
            }
            else
                return 87;
        }
        hardware = hardware && (!quiet || explicitHardware);
        Application.EnableVisualStyles();
        try
        {
            if (!Environment.Is64BitOperatingSystem)
                throw new IOException("EmberRGB needs 64-bit Windows.");
            int build;
            if (
                !Int32.TryParse(
                    Registry.GetValue(
                        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                        "CurrentBuildNumber",
                        ""
                    ) as string,
                    out build
                )
                || build < 10240
            )
                throw new IOException("EmberRGB requires Windows 10 or later.");
            object net = Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full",
                "Release",
                0
            );
            if (Convert.ToInt32(net) < 528040)
                throw new IOException(
                    "EmberRGB needs Microsoft .NET Framework 4.8 or later. Install Microsoft's runtime, then open setup again."
                );
            bool pending;
            using (var state = Registry.CurrentUser.OpenSubKey(@"Software\EmberRGB\PendingRemoval"))
                pending = state != null;
            if (pending && !cleanup && !quiet)
            {
                var choice = MessageBox.Show(
                    "Finish the cleanup left by the previous EmberRGB uninstall? Choose No to install EmberRGB again.",
                    "EmberRGB Setup",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question
                );
                if (choice == DialogResult.Cancel)
                    return 1602;
                cleanup = choice == DialogResult.Yes;
            }
            string installPrompt = hardware
                ? "Install EmberRGB for this Windows account? Windows will ask for administrator approval to set up the bundled hardware components."
                : "Install EmberRGB for this Windows account?";
            if (
                !quiet
                && !cleanup
                && MessageBox.Show(
                    installPrompt,
                    "EmberRGB Setup",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information
                ) != DialogResult.OK
            )
                return 1602;
            using (var gate = new Mutex(false, @"Local\EmberRGB.Update"))
            {
                try
                {
                    if (!gate.WaitOne(0))
                        throw new IOException("An EmberRGB setup or update is already running.");
                }
                catch (AbandonedMutexException)
                { /* The previous operation has ended. */
                }
                try
                {
                    return cleanup ? ResumeCleanup(quiet) : Install(quiet, launch, hardware);
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
        }
        catch (Exception error)
        {
            if (!quiet)
                MessageBox.Show(
                    error.GetBaseException().Message,
                    "EmberRGB Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            return 1603;
        }
    }

    private static int ResumeCleanup(bool quiet)
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "EmberRGB.Resume." + Guid.NewGuid().ToString("N") + ".exe"
        );
        try
        {
            using (
                var source = Assembly
                    .GetExecutingAssembly()
                    .GetManifestResourceStream("Ember.Setup.Lifecycle")
            )
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
            using (
                var process = Process.Start(
                    new ProcessStartInfo(path, quiet ? "resume 2" : "resume 5") { UseShellExecute = false }
                )
            )
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static int Install(bool quiet, bool launch, bool hardware)
    {
        string cache = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EmberRGB",
            "SetupCache"
        );
        Directory.CreateDirectory(cache);
        if ((File.GetAttributes(cache) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("EmberRGB setup cannot store installation media in a redirected cache.");
        string msi;
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.Setup.Msi"))
        using (var hash = SHA256.Create())
        {
            string digest = BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
            msi = Path.Combine(cache, digest + ".msi");
            if (!File.Exists(msi))
            {
                input.Position = 0;
                string temporary = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (
                        var output = new FileStream(
                            temporary,
                            FileMode.CreateNew,
                            FileAccess.Write,
                            FileShare.None
                        )
                    )
                        input.CopyTo(output);
                    File.Move(temporary, msi);
                }
                finally
                {
                    File.Delete(temporary);
                }
            }
            using (var media = new FileStream(msi, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (BitConverter.ToString(hash.ComputeHash(media)).Replace("-", "") != digest)
                    throw new IOException("The local setup cache failed its integrity check.");
                return RunInstaller(msi, quiet, launch, hardware);
            }
        }
    }

    // Read the identity from the digest-checked media. Query only unmanaged MSI
    // registrations for the invoking SID; different products take the normal
    // Windows Installer upgrade/downgrade path.
    private static string ExistingProductOptions(string msi)
    {
        uint database = 0,
            view = 0,
            record = 0;
        try
        {
            CheckMsi(MsiOpenDatabase(msi, IntPtr.Zero, out database));
            CheckMsi(
                MsiDatabaseOpenView(
                    database,
                    "SELECT `Value` FROM `Property` WHERE `Property` = 'ProductCode'",
                    out view
                )
            );
            CheckMsi(MsiViewExecute(view, 0));
            CheckMsi(MsiViewFetch(view, out record));
            uint size = 39;
            var code = new StringBuilder((int)size);
            CheckMsi(MsiRecordGetString(record, 1, code, ref size));
            const uint userUnmanaged = 2;
            int featureState;
            uint result = MsiQueryFeatureStateEx(
                code.ToString(),
                null,
                userUnmanaged,
                "Complete",
                out featureState
            );
            if (result == 1605)
                return ""; // no registration for this product and user
            // Avoid forcing a recache of an advertised product during recovery.
            // RegisterProduct may survive a rollback even when the feature was never published.
            if (result == 1606)
                return "ADDLOCAL=Complete REINSTALLMODE=emus ";
            CheckMsi(result);
            const int installedLocally = 3,
                installedFromSource = 4;
            if (featureState == installedLocally || featureState == installedFromSource)
                return "REINSTALL=Complete REINSTALLMODE=vemus ";
            // REINSTALL would override ADDLOCAL for an absent or advertised feature.
            return "ADDLOCAL=Complete REINSTALLMODE=emus ";
        }
        finally
        {
            if (record != 0)
                MsiCloseHandle(record);
            if (view != 0)
                MsiCloseHandle(view);
            if (database != 0)
                MsiCloseHandle(database);
        }
    }

    private static void CheckMsi(uint code)
    {
        if (code != 0)
            throw new Win32Exception((int)code);
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiOpenDatabase(string path, IntPtr readOnly, out uint database);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiDatabaseOpenView(uint database, string query, out uint view);

    [DllImport("msi.dll")]
    private static extern uint MsiViewExecute(uint view, uint parameters);

    [DllImport("msi.dll")]
    private static extern uint MsiViewFetch(uint view, out uint record);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiRecordGetString(
        uint record,
        uint field,
        StringBuilder value,
        ref uint length
    );

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiQueryFeatureStateEx(
        string code,
        string userSid,
        uint context,
        string feature,
        out int state
    );

    [DllImport("msi.dll")]
    private static extern uint MsiCloseHandle(uint handle);

    private static int RunInstaller(string msi, bool quiet, bool launch, bool hardware)
    {
        string log = Path.Combine(
            Path.GetTempPath(),
            "EmberRGB-Setup-" + Guid.NewGuid().ToString("N") + ".log"
        );
        string options =
            "/i \""
            + msi
            + "\" "
            + ExistingProductOptions(msi)
            + (quiet ? "/qn " : "/qb ")
            + "/norestart /l*v \""
            + log
            + "\"";
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), options)
        {
            UseShellExecute = false,
        };
        int result;
        using (var process = Process.Start(start))
        {
            process.WaitForExit();
            result = process.ExitCode;
        }
        if (result == 0)
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "EmberRGB"
            );
            Version expected = Assembly.GetExecutingAssembly().GetName().Version;
            foreach (
                string name in new[]
                {
                    "EmberRGB.exe",
                    "EmberRGB.Network.exe",
                    "EmberRGB.Update.exe",
                    "EmberRGB.HomeAssistant.exe",
                }
            )
            {
                string path = Path.Combine(dir, name);
                if (!File.Exists(path) || AssemblyName.GetAssemblyName(path).Version < expected)
                    throw new IOException(
                        "Windows Installer completed without installing the required " + name + ". See " + log
                    );
            }
            string companion = Path.Combine(dir, "AmbientLite", "AmbientLite.exe");
            if (!File.Exists(companion))
                throw new IOException("The installed companion is missing. See " + log);
            var engine = FileVersionInfo.GetVersionInfo(companion);
            var engineVersion = new Version(
                engine.FileMajorPart,
                engine.FileMinorPart,
                engine.FileBuildPart,
                engine.FilePrivatePart
            );
            if (engineVersion < new Version(0, 4, 1, 1))
                throw new IOException(
                    "The installed companion lacks the required capture revision. See " + log
                );
            Registry.CurrentUser.DeleteSubKey(@"Software\EmberRGB\PendingRemoval", false);
            if (hardware)
            {
                int provision = BundledHardwareSetup.Request();
                if (provision == BundledHardwareSetup.RestartRequired)
                {
                    if (!quiet)
                        MessageBox.Show(
                            "Restart Windows to finish hardware setup.",
                            "EmberRGB Setup",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information
                        );
                    return provision;
                }
                if (provision != 0)
                {
                    if (quiet)
                        return provision;
                    string message;
                    switch (provision)
                    {
                        case BundledHardwareSetup.Cancelled:
                            message = "EmberRGB is installed. Run setup again to grant hardware access.";
                            break;
                        case BundledHardwareSetup.SensorsFailed:
                            message =
                                "EmberRGB is installed. The sensor helper or PawnIO could not be set up.";
                            break;
                        case BundledHardwareSetup.LightingFailed:
                            message =
                                "EmberRGB is installed. The device lighting backend could not be set up. If the Microsoft runtime is missing, run setup again with an internet connection.";
                            break;
                        case BundledHardwareSetup.BothFailed:
                            message =
                                "EmberRGB is installed. Hardware sensor and lighting setup both need attention.";
                            break;
                        default:
                            message =
                                "EmberRGB is installed. Windows returned "
                                + provision
                                + " during hardware setup.";
                            break;
                    }
                    MessageBox.Show(
                        message,
                        "EmberRGB Setup",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }
            }
            if (!quiet && launch)
                Process.Start(
                    new ProcessStartInfo(Path.Combine(dir, "EmberRGB.exe"))
                    {
                        WorkingDirectory = dir,
                        UseShellExecute = false,
                    }
                );
        }
        if (result != 0 && result != 1602 && !quiet)
        {
            string reason =
                result == 1625
                    ? "Windows Installer policy on this computer prevents this installation. Contact your Windows administrator."
                    : "Windows Installer returned " + result + ".";
            MessageBox.Show(reason + " The installation log is at " + log, "EmberRGB Setup");
        }
        return result;
    }
}
