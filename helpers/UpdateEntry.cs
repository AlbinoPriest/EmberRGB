using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using EmberRGB;

[assembly: System.Reflection.AssemblyVersion("0.19.5.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.19.5.0")]

static class UpdateEntry
{
    [STAThread]
    static int Main(string[] args)
    {
        bool restart = false;
        try
        {
            if (UpdateFiles.SetupManaged)
                throw new IOException("Use EmberRGB Setup to update this Windows Installer installation.");
            Guid stage;
            int parent;
            if (
                args.Length != 2
                || !Guid.TryParseExact(args[0], "N", out stage)
                || !Int32.TryParse(args[1], out parent)
            )
                return 2;
            string folder = UpdateFiles.Within(UpdateFiles.CacheRoot, stage.ToString("N"));
            var manifest = UpdateFiles.Decode<UpdateManifest>(
                File.ReadAllBytes(Path.Combine(folder, "plan.json"))
            );
            UpdateFiles.Validate(manifest, manifest.Product, new Version(0, 12, 0));
            string exe = Path.Combine(UpdateFiles.InstallRoot, "EmberRGB.exe");
            using (var process = Process.GetProcessById(parent))
            {
                if (
                    process.SessionId != Process.GetCurrentProcess().SessionId
                    || !String.Equals(process.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)
                )
                    throw new IOException("The update was not started by the installed EmberRGB app.");
                restart = true;
                using (
                    var ready = EventWaitHandle.OpenExisting(
                        "Local\\EmberRGB.UpdateReady." + stage.ToString("N")
                    )
                )
                    ready.Set();
                if (!process.WaitForExit(45000))
                    throw new IOException(
                        "EmberRGB did not finish closing. Quit it and try the update again."
                    );
            }
            using (var gate = new Mutex(false, "Local\\EmberRGB.Update"))
            {
                if (!gate.WaitOne(0))
                    throw new IOException("Another update is already running.");
                try
                {
                    if (UpdateFiles.SetupManaged)
                        throw new IOException(
                            "Windows Installer now owns this installation. Use EmberRGB Setup to update it."
                        );
                    string companion = Path.Combine(
                        UpdateFiles.InstallRoot,
                        "AmbientLite",
                        "AmbientLite.exe"
                    );
                    foreach (var process in Process.GetProcessesByName("AmbientLite"))
                        using (process)
                        {
                            try
                            {
                                if (
                                    String.Equals(
                                        process.MainModule.FileName,
                                        companion,
                                        StringComparison.OrdinalIgnoreCase
                                    ) && !process.WaitForExit(10000)
                                )
                                    throw new IOException(
                                        "The bundled AmbientLite is still running. Close it before updating."
                                    );
                            }
                            catch (System.ComponentModel.Win32Exception)
                            {
                                throw new IOException("Close AmbientLite before updating.");
                            }
                        }
                    string destination =
                        manifest.Product == "AmbientLite"
                            ? Path.Combine(UpdateFiles.InstallRoot, "AmbientLite")
                            : UpdateFiles.InstallRoot;
                    UpdateFiles.Apply(
                        Path.Combine(folder, "payload"),
                        destination,
                        Path.Combine(folder, "backup"),
                        manifest
                    );
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
            Start(exe);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(
                "Nothing else will be downloaded. "
                    + e.GetBaseException().Message
                    + "\nIf files were replaced, the previous files were retained in the update backup.",
                "EmberRGB update did not complete",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            if (restart)
                try
                {
                    Start(Path.Combine(UpdateFiles.InstallRoot, "EmberRGB.exe"));
                }
                catch { }
            return 1;
        }
    }

    static void Start(string file)
    {
        Process.Start(
            new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                WorkingDirectory = UpdateFiles.InstallRoot,
                WindowStyle = ProcessWindowStyle.Hidden,
            }
        );
    }
}
