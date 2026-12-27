using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.Win32;

namespace EmberRGB
{
    public sealed class HardwarePackage
    {
        public readonly string Name,
            FileName,
            Url,
            Sha256,
            Manifest,
            Publisher;

        internal HardwarePackage(
            string name,
            string fileName,
            string url,
            string sha256,
            string manifest,
            string publisher
        )
        {
            Name = name;
            FileName = fileName;
            Url = url;
            Sha256 = sha256;
            Manifest = manifest;
            Publisher = publisher;
        }
    }

    public static class HardwarePackages
    {
        public const string ManifestRevision = "dc7ee445a88016b80301c20343c20665e8d2f7e5";
        public static readonly HardwarePackage OpenRgb = new HardwarePackage(
            "OpenRGB 1.1",
            "OpenRGB.msi",
            "https://github.com/CalcProgrammer1/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.msi",
            "A4CE48A5E1532750AD4F5248424D42F7F2C710775CEE88DB070CCDB63C549CAA",
            "o/OpenRGB/OpenRGB/1.1.0/OpenRGB.OpenRGB.installer.yaml",
            null
        );
        public static readonly HardwarePackage PawnIo = new HardwarePackage(
            "PawnIO 2.2.0",
            "PawnIO_setup.exe",
            "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",
            "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032",
            "n/namazso/PawnIO/2.2.0/namazso.PawnIO.installer.yaml",
            "namazso.eu"
        );
        public static readonly HardwarePackage VisualCpp = new HardwarePackage(
            "Microsoft Visual C++ x64 runtime",
            "VC_redist.x64.exe",
            "https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9/VC_redist.x64.exe",
            "9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9",
            "m/Microsoft/VCRedist/2015+/x64/14.52.37029.0/Microsoft.VCRedist.2015+.x64.installer.yaml",
            "Microsoft Corporation"
        );

        internal static bool HasVisualCpp()
        {
            return File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140_1.dll"))
                && File.Exists(Path.Combine(Environment.SystemDirectory, "msvcp140.dll"));
        }

        [DllImport(
            "msi.dll",
            CharSet = CharSet.Unicode,
            EntryPoint = "MsiEnumRelatedProductsW",
            ExactSpelling = true
        )]
        static extern uint RelatedProducts(
            string upgrade,
            uint reserved,
            uint index,
            System.Text.StringBuilder product
        );

        internal static bool OpenRgbInstallAbsent()
        {
            // No related installed or advertised MSI. Other results may indicate access problems.
            return RelatedProducts(
                    "{FA294ED8-733C-5537-A372-04467571A167}",
                    0,
                    0,
                    new System.Text.StringBuilder(39)
                ) == 259;
        }

        internal static bool HasPawnIo()
        {
            try
            {
                using (
                    var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")
                )
                    return key != null;
            }
            catch (System.Security.SecurityException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        // This call never trusts a remote manifest as an authority to change the package pin.
        internal static int Install(HardwarePackage package, CancellationToken cancellation)
        {
            var dir = Path.Combine(Path.GetTempPath(), "EmberRGB-hardware-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, package.FileName);
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(package.Url);
                request.UserAgent = "EmberRGB-hardware-setup";
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                using (cancellation.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var input = response.GetResponseStream())
                using (
                    var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                )
                {
                    if (response.ResponseUri.Scheme != Uri.UriSchemeHttps)
                        throw new IOException("The package requires HTTPS.");
                    byte[] buffer = new byte[81920];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (output.Position + count > 64 * 1024 * 1024)
                            throw new IOException("Hardware setup exceeds its size limit.");
                        output.Write(buffer, 0, count);
                    }
                }
                // Keep the verified bytes locked against write/delete until setup has opened and consumed them.
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Verify(package, path, locked);
                    cancellation.ThrowIfCancellationRequested();
                    if (
                        package == OpenRgb
                        && (!OpenRgbInstallAbsent() || LightingOwnership.ProcessCount("OpenRGB") > 0)
                    )
                        throw new IOException(
                            "OpenRGB is already installed or running. Refresh devices to use the existing backend."
                        );
                    if (package == PawnIo && HasPawnIo())
                        throw new IOException(
                            "A PawnIO service is already registered. Check the existing installation."
                        );
                    string executable =
                        package == OpenRgb ? Path.Combine(Environment.SystemDirectory, "msiexec.exe") : path;
                    string args =
                        package == OpenRgb ? "/i \"" + path + "\" /norestart"
                        : package == PawnIo ? "-install -silent"
                        : "/install /passive /norestart";
                    var info = new ProcessStartInfo(executable, args)
                    {
                        WorkingDirectory = dir,
                        UseShellExecute = true,
                        Verb = "runas",
                    };
                    using (var setup = Process.Start(info))
                    {
                        if (setup == null)
                            throw new IOException("Windows did not return a setup process.");
                        setup.WaitForExit();
                        if (setup.ExitCode != 0 && setup.ExitCode != 3010)
                            throw new IOException("Windows setup ended with code " + setup.ExitCode + ".");
                        return setup.ExitCode;
                    }
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(path))
                        File.Delete(path);
                    Directory.Delete(dir);
                }
                catch (IOException) { }
            }
        }

        internal static void Verify(HardwarePackage package, string path, Stream input)
        {
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != package.Sha256)
                    throw new InvalidDataException(
                        package.Name + " did not match the pinned package checksum."
                    );
            if (package.Publisher == null)
                return;
            if (!AuthenticodeValid(path))
                throw new InvalidDataException(package.Name + " failed Windows Authenticode verification.");
            using (var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
            {
                if (cert.GetNameInfo(X509NameType.SimpleName, false) != package.Publisher)
                    throw new InvalidDataException(package.Name + " has an unexpected signer.");
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public uint Size;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Path;
            public IntPtr Handle,
                Subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr Policy,
                Client;
            public uint Ui,
                Revocation,
                Choice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr State,
                Reference;
            public uint Flags,
                Context;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

        static bool AuthenticodeValid(string path)
        {
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            var pointer = Marshal.AllocHGlobal((int)file.Size);
            try
            {
                Marshal.StructureToPtr(file, pointer, false);
                var trust = new TrustData
                {
                    Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                    Ui = 2,
                    Revocation = 1,
                    Choice = 1,
                    File = pointer,
                    Flags = 0x80,
                };
                var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                return WinVerifyTrust(new IntPtr(-1), ref action, ref trust) == 0;
            }
            finally
            {
                Marshal.DestroyStructure(pointer, typeof(FileInfo));
                Marshal.FreeHGlobal(pointer);
            }
        }
    }
}
