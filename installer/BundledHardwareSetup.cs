using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class BundledHardwareSetup
{
    internal const int RestartRequired = 3010;
    internal const int Cancelled = 1602;
    internal const int SensorsFailed = 45001;
    internal const int LightingFailed = 45002;
    internal const int BothFailed = 45003;
    private const string Mode = "/provision";
    private const string ResourcePrefix = "Ember.Hardware.";
    private static readonly string[] Files =
    {
        "Install-CpuSensors.ps1",
        "PawnIO_setup.exe",
        "EmberRGB.CpuSensors.exe",
        "Provision-Lighting.ps1",
        "LightingBackend/OpenRGB-portable.zip",
        "LightingBackend/openrgb-backend-NOTICES.txt",
        "LightingBackend/qt-GPL-3.0.txt",
        "LightingBackend/qt-LGPL-3.0.txt",
        "LightingBackend/openrgb-GPL-2.0.txt",
        "LightingBackend/openrgb-LGPL-2.1.txt",
        "LightingBackend/hidapi-BSD.txt",
        "LibreHardwareMonitor/LibreHardwareMonitorLib.dll",
        "LibreHardwareMonitor/BlackSharp.Core.dll",
        "LibreHardwareMonitor/DiskInfoToolkit.dll",
        "LibreHardwareMonitor/HidSharp.dll",
        "LibreHardwareMonitor/RAMSPDToolkit-NDD.dll",
        "LibreHardwareMonitor/System.Buffers.dll",
        "LibreHardwareMonitor/System.Memory.dll",
        "LibreHardwareMonitor/System.Numerics.Vectors.dll",
        "LibreHardwareMonitor/System.Runtime.CompilerServices.Unsafe.dll",
    };

    internal static bool IsProvisioning(string[] args)
    {
        return args.Length == 1 && String.Equals(args[0], Mode, StringComparison.OrdinalIgnoreCase);
    }

    internal static int Request()
    {
        var setup = Assembly.GetExecutingAssembly().Location;
        var start = new ProcessStartInfo(setup, Mode)
        {
            Verb = "runas",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Environment.SystemDirectory,
        };
        try
        {
            using (var child = Process.Start(start))
            {
                if (child == null)
                    throw new IOException("Windows did not start hardware setup.");
                child.WaitForExit();
                return child.ExitCode;
            }
        }
        catch (Win32Exception error)
        {
            if (error.NativeErrorCode == 1223)
                return Cancelled;
            throw;
        }
    }

    internal static int Run()
    {
        using (var identity = WindowsIdentity.GetCurrent())
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                return 740;

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (
            String.IsNullOrEmpty(programFiles)
            || (File.GetAttributes(programFiles) & FileAttributes.ReparsePoint) != 0
        )
            throw new IOException("Windows Program Files is unavailable or redirected.");
        string staging = Path.Combine(programFiles, "EmberRGB Setup " + Guid.NewGuid().ToString("N"));
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        security.SetOwner(administrators);
        foreach (var sid in new[] { administrators, system })
            security.AddAccessRule(
                new FileSystemAccessRule(
                    sid,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                )
            );
        if (Directory.Exists(staging))
            throw new IOException("Hardware setup staging already exists.");
        Directory.CreateDirectory(staging, security);
        try
        {
            foreach (string file in Files)
                Extract(staging, file, true);
            Extract(staging, "LightingBackend/VC_redist.x64.exe", false);
            int sensors = RunScript(staging, "Install-CpuSensors.ps1");
            int lighting = RunScript(staging, "Provision-Lighting.ps1");
            bool sensorFailure = sensors != 0 && sensors != RestartRequired;
            bool lightingFailure = lighting != 0 && lighting != RestartRequired;
            if (sensorFailure && lightingFailure)
                return BothFailed;
            if (sensorFailure)
                return SensorsFailed;
            if (lightingFailure)
                return LightingFailed;
            return sensors == RestartRequired || lighting == RestartRequired ? RestartRequired : 0;
        }
        finally
        {
            try
            {
                Directory.Delete(staging, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Extract(string staging, string file, bool required)
    {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + file))
        {
            if (input == null)
            {
                if (required)
                    throw new IOException("Setup is missing its embedded " + file + " payload.");
                return;
            }
            string target = Path.Combine(staging, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
        }
    }

    private static int RunScript(string staging, string file)
    {
        string powershell = Path.Combine(
            Environment.SystemDirectory,
            @"WindowsPowerShell\v1.0\powershell.exe"
        );
        string script = Path.Combine(staging, file);
        var start = new ProcessStartInfo(
            powershell,
            "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \""
                + script
                + "\" -PayloadDirectory \""
                + staging
                + "\""
        )
        {
            WorkingDirectory = staging,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using (var process = Process.Start(start))
        {
            if (process == null)
                throw new IOException("Hardware setup could not start Windows PowerShell.");
            process.WaitForExit();
            return process.ExitCode;
        }
    }
}
