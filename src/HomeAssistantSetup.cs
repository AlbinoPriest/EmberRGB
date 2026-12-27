using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace EmberRGB
{
    public static class HomeAssistantSetup
    {
        public const string ServiceName = "EmberRGB.HomeAssistant";
        public const string PipeName = "EmberRGB.HomeAssistant.Control.v1";
        public static string DirectoryPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "EmberRGB",
                    "HomeAssistant"
                );
            }
        }
        public static string HelperPath
        {
            get { return Path.Combine(DirectoryPath, "EmberRGB.HomeAssistant.exe"); }
        }
        public static string DataPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "EmberRGB",
                    "HomeAssistant"
                );
            }
        }
        public static string OwnerSid
        {
            get
            {
                try
                {
                    return new SecurityIdentifier(
                        File.ReadAllText(Path.Combine(DirectoryPath, "owner.sid")).Trim()
                    ).Value;
                }
                catch
                {
                    return null;
                }
            }
        }
        public static SecurityIdentifier ServiceSid
        {
            get
            {
                using (var hash = System.Security.Cryptography.SHA1.Create())
                {
                    byte[] value = hash.ComputeHash(
                        Encoding.Unicode.GetBytes(ServiceName.ToUpperInvariant())
                    );
                    return new SecurityIdentifier(
                        "S-1-5-80-"
                            + BitConverter.ToUInt32(value, 0)
                            + "-"
                            + BitConverter.ToUInt32(value, 4)
                            + "-"
                            + BitConverter.ToUInt32(value, 8)
                            + "-"
                            + BitConverter.ToUInt32(value, 12)
                            + "-"
                            + BitConverter.ToUInt32(value, 16)
                    );
                }
            }
        }
        static bool Admin
        {
            get
            {
                return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(
                    WindowsBuiltInRole.Administrator
                );
            }
        }

        static void NoLinks(string path)
        {
            for (var current = new DirectoryInfo(path); current != null; current = current.Parent)
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Setup does not accept redirected folders.");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Setup does not accept redirected files.");
        }

        static bool TrustedOwner(SecurityIdentifier sid)
        {
            return sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
                || sid.Value == ServiceSid.Value
                || sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        }

        internal static void ValidateExistingTree(string path)
        {
            NoLinks(path);
            if (!Directory.Exists(path) && !File.Exists(path))
                return;
            bool directory = Directory.Exists(path);
            var acl = directory
                ? (FileSystemSecurity)Directory.GetAccessControl(path)
                : File.GetAccessControl(path);
            if (!TrustedOwner((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier))))
                throw new IOException(
                    "Existing helper data has an unexpected owner. Setup has stopped without using it."
                );
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (
                    rule.AccessControlType == AccessControlType.Allow
                    && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0
                    && (
                        rule.FileSystemRights
                        & (
                            FileSystemRights.Write
                            | FileSystemRights.Delete
                            | FileSystemRights.ChangePermissions
                            | FileSystemRights.TakeOwnership
                            | FileSystemRights.DeleteSubdirectoriesAndFiles
                        )
                    ) != 0
                    && !TrustedOwner((SecurityIdentifier)rule.IdentityReference)
                )
                    throw new IOException(
                        "Existing helper files are writable by an unexpected account. Setup has stopped."
                    );
            if (directory)
            {
                foreach (string child in Directory.GetFileSystemEntries(path))
                    ValidateExistingTree(child);
            }
            else
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    FileInformation info;
                    if (!GetFileInformationByHandle(file.SafeFileHandle, out info) || info.Links != 1)
                        throw new IOException("Setup does not accept linked helper files.");
                }
            }
        }

        static void SecureFile(string path, bool serviceWrite)
        {
            NoLinks(path);
            var acl = new FileSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            foreach (
                var sid in new[]
                {
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                }
            )
                acl.AddAccessRule(
                    new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow)
                );
            acl.AddAccessRule(
                new FileSystemAccessRule(
                    ServiceSid,
                    serviceWrite ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute,
                    AccessControlType.Allow
                )
            );
            if (!serviceWrite)
                acl.AddAccessRule(
                    new FileSystemAccessRule(
                        new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                        FileSystemRights.ReadAndExecute,
                        AccessControlType.Allow
                    )
                );
            File.SetAccessControl(path, acl);
        }

        static void Secure(string path, bool serviceWrite)
        {
            NoLinks(path);
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            foreach (
                var sid in new[]
                {
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                }
            )
                acl.AddAccessRule(
                    new FileSystemAccessRule(
                        sid,
                        FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow
                    )
                );
            acl.AddAccessRule(
                new FileSystemAccessRule(
                    ServiceSid,
                    serviceWrite ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                )
            );
            if (!serviceWrite)
                acl.AddAccessRule(
                    new FileSystemAccessRule(
                        new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                        FileSystemRights.ReadAndExecute,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow
                    )
                );
            Directory.CreateDirectory(path, acl);
            ValidateExistingTree(path);
            Directory.SetAccessControl(path, acl);
            ValidateExistingTree(path);
        }

        static void Sc(string args)
        {
            using (
                var process = Process.Start(
                    new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    }
                )
            )
            {
                process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                if (!process.WaitForExit(15000) || process.ExitCode != 0)
                    throw new IOException("Windows service setup failed.");
            }
        }

        static bool ServiceMatchesInstallation()
        {
            using (
                var key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\" + ServiceName
                )
            )
            {
                if (key == null)
                    return true;
                var image = key.GetValue("ImagePath") as string;
                var account = key.GetValue("ObjectName") as string;
                return String.Equals(
                        (image ?? "").Trim().Trim('"'),
                        HelperPath,
                        StringComparison.OrdinalIgnoreCase
                    )
                    && String.Equals(
                        account,
                        @"NT SERVICE\" + ServiceName,
                        StringComparison.OrdinalIgnoreCase
                    );
            }
        }

        public static bool CanRemoveOwnedService(string sid)
        {
            if (OwnerSid != sid)
                return true;
            if (!ServiceMatchesInstallation())
                return false;
            using (
                var registration = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\" + ServiceName
                )
            )
            {
                if (registration == null)
                    return true;
            }
            try
            {
                using (var service = new ServiceController(ServiceName))
                {
                    if (service.Status == ServiceControllerStatus.Stopped)
                        return true;
                    return service.Status == ServiceControllerStatus.Running
                        && !Call(new HomeAssistantPipeRequest { Operation = "status" }).ShutdownPending;
                }
            }
            catch
            {
                return false;
            }
        }

        static void RemoveKnownFiles(string directory, params string[] names)
        {
            if (!Directory.Exists(directory))
                return;
            ValidateExistingTree(directory);
            foreach (string name in names)
                File.Delete(Path.Combine(directory, name));
            if (Directory.GetFileSystemEntries(directory).Length == 0)
                Directory.Delete(directory);
            string parent = Path.GetDirectoryName(directory);
            if (Directory.GetFileSystemEntries(parent).Length == 0)
                Directory.Delete(parent);
        }

        public static int Install(string owner, bool remove)
        {
            bool created = false;
            try
            {
                if (!Admin || new SecurityIdentifier(owner).Value != WindowsIdentity.GetCurrent().User.Value)
                    return 2;
                if (
                    !ServiceMatchesInstallation()
                    || (OwnerSid != null && OwnerSid != owner)
                    || (remove && OwnerSid != owner)
                )
                    return 2;
                ValidateExistingTree(Path.GetDirectoryName(DirectoryPath));
                ValidateExistingTree(Path.GetDirectoryName(DataPath));
                if (!remove)
                {
                    Secure(Path.GetDirectoryName(DirectoryPath), false);
                    Secure(DirectoryPath, false);
                    Secure(Path.GetDirectoryName(DataPath), false);
                    Secure(DataPath, true);
                }
                bool exists;
                using (var service = new ServiceController(ServiceName))
                {
                    try
                    {
                        var state = service.Status;
                        exists = true;
                        if (
                            state == ServiceControllerStatus.Running
                            && Call(new HomeAssistantPipeRequest { Operation = "status" }).ShutdownPending
                        )
                            return 3;
                        if (state != ServiceControllerStatus.Stopped)
                        {
                            service.Stop();
                            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        using (
                            var registered = Registry.LocalMachine.OpenSubKey(
                                @"SYSTEM\CurrentControlSet\Services\" + ServiceName
                            )
                        )
                        {
                            if (registered != null)
                                throw;
                        }
                        exists = false;
                    }
                }
                if (remove)
                {
                    if (exists)
                        Sc("delete " + ServiceName);
                    SetRustDeskAccess(ServiceSid, false);
                    SetShutdownAccess(ServiceSid, false);
                    RemoveKnownFiles(DataPath, "configuration.dpapi", "receipts.json");
                    RemoveKnownFiles(DirectoryPath, "EmberRGB.HomeAssistant.exe", "owner.sid");
                    return 0;
                }
                // Create the virtual account first so Windows can resolve its isolated SID.
                if (!exists)
                {
                    Sc(
                        "create "
                            + ServiceName
                            + " binPath= \"\\\""
                            + HelperPath
                            + "\\\"\" start= auto obj= \"NT SERVICE\\"
                            + ServiceName
                            + "\" DisplayName= \"EmberRGB Home Assistant\""
                    );
                    created = true;
                }
                else
                    Sc(
                        "config "
                            + ServiceName
                            + " binPath= \"\\\""
                            + HelperPath
                            + "\\\"\" start= auto obj= \"NT SERVICE\\"
                            + ServiceName
                            + "\""
                    );
                ValidateExistingTree(DirectoryPath);
                ValidateExistingTree(DataPath);
                NoLinks(HelperPath);
                File.Copy(Process.GetCurrentProcess().MainModule.FileName, HelperPath, true);
                SecureFile(HelperPath, false);
                string ownerPath = Path.Combine(DirectoryPath, "owner.sid");
                File.WriteAllText(ownerPath, owner, Encoding.ASCII);
                SecureFile(ownerPath, false);
                SetShutdownAccess(ServiceSid, true);
                SetRustDeskAccess(ServiceSid, true);
                Sc(
                    "description "
                        + ServiceName
                        + " \"Optional fixed Home Assistant power and RustDesk controls. No arbitrary commands.\""
                );
                Sc("start " + ServiceName);
                return 0;
            }
            catch
            {
                if (created)
                {
                    try
                    {
                        Sc("delete " + ServiceName);
                    }
                    catch { }
                }
                return 1;
            }
        }

        public static bool Installed
        {
            get
            {
                try
                {
                    using (var service = new ServiceController(ServiceName))
                    {
                        return File.Exists(HelperPath)
                            && OwnerSid == WindowsIdentity.GetCurrent().User.Value
                            && service.Status == ServiceControllerStatus.Running;
                    }
                }
                catch
                {
                    return false;
                }
            }
        }

        public static async Task InstallAsync()
        {
            string helper = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EmberRGB.HomeAssistant.exe");
            if (!File.Exists(helper))
                throw new IOException(
                    "This package does not include the Home Assistant helper. Install a complete EmberRGB package."
                );
            using (
                var process = Process.Start(
                    new ProcessStartInfo(helper, "--install " + WindowsIdentity.GetCurrent().User.Value)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden,
                    }
                )
            )
            {
                if (process == null)
                    throw new IOException("Windows did not start setup.");
                await Task.Run(() => process.WaitForExit());
                if (process.ExitCode == 0)
                    await Task.Run(() =>
                    {
                        for (int attempt = 0; attempt < 20 && !Installed; attempt++)
                            Thread.Sleep(250);
                    });
                if (process.ExitCode != 0 || !Installed)
                    throw new IOException(
                        "Home Assistant setup did not complete. Approve it with this Windows account."
                    );
            }
        }

        public static HomeAssistantStatus Call(HomeAssistantPipeRequest request)
        {
            using (
                var pipe = new NamedPipeClientStream(
                    ".",
                    PipeName,
                    PipeDirection.InOut,
                    PipeOptions.None,
                    TokenImpersonationLevel.Identification
                )
            )
            {
                pipe.Connect(1800);
                uint pid;
                if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid) || pid != ServiceProcessId())
                    throw new IOException("Home Assistant helper identity could not be verified.");
                using (var timeout = new Timer(o => pipe.Dispose(), null, 4000, Timeout.Infinite))
                using (var writer = new BinaryWriter(pipe, Encoding.UTF8, true))
                using (var reader = new BinaryReader(pipe, Encoding.UTF8, true))
                {
                    byte[] bytes = HomeAssistantJson.Write(request);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                    writer.Flush();
                    int count = reader.ReadInt32();
                    if (count < 1 || count > 16384)
                        throw new IOException("Invalid helper response.");
                    bytes = reader.ReadBytes(count);
                    if (bytes.Length != count)
                        throw new IOException("Incomplete helper response.");
                    return HomeAssistantJson.Read<HomeAssistantStatus>(bytes);
                }
            }
        }

        static uint ServiceProcessId()
        {
            IntPtr manager = OpenSCManager(null, null, 1);
            if (manager == IntPtr.Zero)
                return 0;
            try
            {
                IntPtr service = OpenService(manager, ServiceName, 4);
                if (service == IntPtr.Zero)
                    return 0;
                try
                {
                    ServiceStatusProcess status;
                    int needed;
                    if (
                        !QueryServiceStatusEx(
                            service,
                            0,
                            out status,
                            Marshal.SizeOf(typeof(ServiceStatusProcess)),
                            out needed
                        )
                    )
                        return 0;
                    return status.ProcessId;
                }
                finally
                {
                    CloseServiceHandle(service);
                }
            }
            finally
            {
                CloseServiceHandle(manager);
            }
        }

        static void SetShutdownAccess(SecurityIdentifier sid, bool grant)
        {
            IntPtr policy;
            var attributes = new LsaObjectAttributes
            {
                Length = (uint)Marshal.SizeOf(typeof(LsaObjectAttributes)),
            };
            uint result = LsaOpenPolicy(IntPtr.Zero, ref attributes, 0x10 | 0x800, out policy);
            if (result != 0)
                throw new Win32Exception((int)LsaNtStatusToWinError(result));
            try
            {
                byte[] bytes = new byte[sid.BinaryLength];
                sid.GetBinaryForm(bytes, 0);
                IntPtr right = Marshal.StringToHGlobalUni("SeShutdownPrivilege");
                try
                {
                    var value = new LsaUnicodeString
                    {
                        Buffer = right,
                        Length = 38,
                        MaximumLength = 40,
                    };
                    result = grant
                        ? LsaAddAccountRights(policy, bytes, new[] { value }, 1)
                        : LsaRemoveAccountRights(policy, bytes, false, new[] { value }, 1);
                    if (!grant && result == 0xC0000034)
                        return;
                    if (result != 0)
                        throw new Win32Exception((int)LsaNtStatusToWinError(result));
                }
                finally
                {
                    Marshal.FreeHGlobal(right);
                }
            }
            finally
            {
                LsaClose(policy);
            }
        }

        static void SetRustDeskAccess(SecurityIdentifier sid, bool grant)
        {
            if (HomeAssistantWindowsActions.RustDeskExecutable() == null)
                return;
            IntPtr manager = OpenSCManager(null, null, 1);
            if (manager == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                IntPtr service = OpenService(manager, "RustDesk", 0x60000);
                if (service == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    IntPtr security = IntPtr.Zero;
                    uint needed;
                    QueryServiceObjectSecurity(service, 4, IntPtr.Zero, 0, out needed);
                    if (needed < 20 || needed > 65536)
                        throw new IOException("Invalid RustDesk service permissions.");
                    security = Marshal.AllocHGlobal((int)needed);
                    try
                    {
                        if (!QueryServiceObjectSecurity(service, 4, security, needed, out needed))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        var bytes = new byte[needed];
                        Marshal.Copy(security, bytes, 0, bytes.Length);
                        var descriptor = new RawSecurityDescriptor(bytes, 0);
                        var acl = descriptor.DiscretionaryAcl;
                        for (int i = acl.Count - 1; i >= 0; i--)
                        {
                            var ace = acl[i] as CommonAce;
                            if (
                                ace != null
                                && ace.SecurityIdentifier == sid
                                && ace.AceQualifier == AceQualifier.AccessAllowed
                                && ace.AccessMask == 0x20014
                                && ace.AceFlags == AceFlags.None
                            )
                                acl.RemoveAce(i);
                        }
                        if (grant)
                            acl.InsertAce(
                                acl.Count,
                                new CommonAce(
                                    AceFlags.None,
                                    AceQualifier.AccessAllowed,
                                    0x20014,
                                    sid,
                                    false,
                                    null
                                )
                            );
                        bytes = new byte[descriptor.BinaryLength];
                        descriptor.GetBinaryForm(bytes, 0);
                        if (!SetServiceObjectSecurity(service, 4, bytes))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(security);
                    }
                }
                finally
                {
                    CloseServiceHandle(service);
                }
            }
            finally
            {
                CloseServiceHandle(manager);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ServiceStatusProcess
        {
            public uint Type,
                State,
                Accepted,
                Win32Exit,
                Exit,
                Checkpoint,
                WaitHint,
                ProcessId,
                Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileInformation
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created,
                Accessed,
                Written;
            public uint Volume,
                SizeHigh,
                SizeLow,
                Links,
                IndexHigh,
                IndexLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LsaObjectAttributes
        {
            public uint Length;
            public IntPtr Root,
                Name;
            public uint Attributes;
            public IntPtr Security,
                Quality;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LsaUnicodeString
        {
            public ushort Length,
                MaximumLength;
            public IntPtr Buffer;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle pipe,
            out uint pid
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(
            Microsoft.Win32.SafeHandles.SafeFileHandle file,
            out FileInformation info
        );

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool QueryServiceStatusEx(
            IntPtr service,
            int level,
            out ServiceStatusProcess status,
            int size,
            out int needed
        );

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenSCManager(string machine, string database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenService(IntPtr manager, string name, uint access);

        [DllImport("advapi32.dll")]
        static extern bool CloseServiceHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool QueryServiceObjectSecurity(
            IntPtr service,
            uint info,
            IntPtr descriptor,
            uint length,
            out uint needed
        );

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool SetServiceObjectSecurity(IntPtr service, uint info, byte[] descriptor);

        [DllImport("advapi32.dll")]
        static extern uint LsaOpenPolicy(
            IntPtr system,
            ref LsaObjectAttributes attributes,
            uint access,
            out IntPtr handle
        );

        [DllImport("advapi32.dll")]
        static extern uint LsaAddAccountRights(
            IntPtr policy,
            byte[] sid,
            LsaUnicodeString[] rights,
            uint count
        );

        [DllImport("advapi32.dll")]
        static extern uint LsaNtStatusToWinError(uint status);

        [DllImport("advapi32.dll")]
        static extern uint LsaRemoveAccountRights(
            IntPtr policy,
            byte[] sid,
            [MarshalAs(UnmanagedType.U1)] bool all,
            LsaUnicodeString[] rights,
            uint count
        );

        [DllImport("advapi32.dll")]
        static extern uint LsaClose(IntPtr policy);
    }
}
