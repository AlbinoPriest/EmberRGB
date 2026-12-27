using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace EmberRGB
{
    public interface IHomeAssistantActions
    {
        string RustDeskStatus();
        string PrepareRustDesk();
        void Shutdown();
        void CancelShutdown();
    }

    public sealed class HomeAssistantWindowsActions : IHomeAssistantActions
    {
        public string RustDeskStatus()
        {
            try
            {
                using (var service = new ServiceController("RustDesk"))
                    return service.Status == ServiceControllerStatus.Running
                        ? "Service running · connection not verified"
                        : "Service " + service.Status.ToString().ToLowerInvariant();
            }
            catch
            {
                return "Not installed or unavailable";
            }
        }

        public string PrepareRustDesk()
        {
            string path = RustDeskExecutable();
            if (path == null)
                throw new InvalidOperationException(
                    "RustDesk must be installed in a protected Program Files directory first."
                );
            using (var service = new ServiceController("RustDesk"))
            {
                if (service.Status == ServiceControllerStatus.Running)
                    return "RustDesk service running; open RustDesk on your phone. Remote connectivity is not verified.";
                if (service.Status != ServiceControllerStatus.Stopped)
                    throw new InvalidOperationException("RustDesk is changing state. Try again shortly.");
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                return "RustDesk service started; open RustDesk on your phone. Remote connectivity is not verified.";
            }
        }

        public static string RustDeskExecutable()
        {
            try
            {
                string command;
                using (
                    var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\RustDesk")
                )
                    command = key == null ? null : key.GetValue("ImagePath") as string;
                if (String.IsNullOrWhiteSpace(command))
                    return null;
                int count;
                IntPtr args = CommandLineToArgvW(Environment.ExpandEnvironmentVariables(command), out count);
                if (args == IntPtr.Zero)
                    return null;
                string path;
                try
                {
                    path = Marshal.PtrToStringUni(Marshal.ReadIntPtr(args));
                }
                finally
                {
                    LocalFree(args);
                }
                string full = Path.GetFullPath(path),
                    program =
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\')
                        + "\\",
                    programX86 =
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).TrimEnd('\\')
                        + "\\";
                if (
                    !full.StartsWith(program, StringComparison.OrdinalIgnoreCase)
                    && !full.StartsWith(programX86, StringComparison.OrdinalIgnoreCase)
                )
                    return null;
                if (
                    !File.Exists(full)
                    || !String.Equals(
                        Path.GetFileName(full),
                        "rustdesk.exe",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return null;
                for (
                    var item = new DirectoryInfo(Path.GetDirectoryName(full));
                    item != null;
                    item = item.Parent
                )
                {
                    if (
                        (item.Attributes & FileAttributes.ReparsePoint) != 0
                        || !ProtectedAcl(item.FullName, true)
                    )
                        return null;
                    if (
                        String.Equals(
                            item.FullName.TrimEnd('\\') + "\\",
                            program,
                            StringComparison.OrdinalIgnoreCase
                        )
                        || String.Equals(
                            item.FullName.TrimEnd('\\') + "\\",
                            programX86,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        break;
                }
                if (
                    (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0
                    || !ProtectedAcl(full, false)
                )
                    return null;
                return full;
            }
            catch
            {
                return null;
            }
        }

        static bool ProtectedAcl(string path, bool directory)
        {
            var acl = directory
                ? (FileSystemSecurity)Directory.GetAccessControl(path)
                : File.GetAccessControl(path);
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (
                    (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0
                    || rule.AccessControlType != AccessControlType.Allow
                    || (
                        rule.FileSystemRights
                        & (
                            FileSystemRights.Write
                            | FileSystemRights.Delete
                            | FileSystemRights.ChangePermissions
                            | FileSystemRights.TakeOwnership
                            | FileSystemRights.DeleteSubdirectoriesAndFiles
                        )
                    ) == 0
                )
                    continue;
                if (
                    sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                    || sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
                    || sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"
                )
                    continue;
                return false;
            }
            return true;
        }

        public void Shutdown()
        {
            EnableShutdownPrivilege();
            if (
                !InitiateSystemShutdownEx(
                    null,
                    "Shutdown requested from Home Assistant. Cancel in EmberRGB > Home Assistant within 30 seconds.",
                    30,
                    false,
                    false,
                    0x80000000
                )
            )
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Windows did not accept the shutdown request."
                );
        }

        public void CancelShutdown()
        {
            EnableShutdownPrivilege();
            if (!AbortSystemShutdown(null))
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Windows could not cancel the shutdown request."
                );
        }

        static void EnableShutdownPrivilege()
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x20 | 0x8, out token))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                Luid id;
                if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out id))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var privileges = new TokenPrivileges
                {
                    Count = 1,
                    Id = id,
                    Attributes = 2,
                };
                if (
                    !AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero)
                    || Marshal.GetLastWin32Error() != 0
                )
                    throw new InvalidOperationException(
                        "The bridge does not have shutdown permission. Run its protected setup again."
                    );
            }
            finally
            {
                CloseHandle(token);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Luid
        {
            public uint Low;
            public int High;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TokenPrivileges
        {
            public uint Count;
            public Luid Id;
            public uint Attributes;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CommandLineToArgvW(string command, out int count);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(
            IntPtr token,
            bool all,
            ref TokenPrivileges privileges,
            uint length,
            IntPtr previous,
            IntPtr returned
        );

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool InitiateSystemShutdownEx(
            string machine,
            string message,
            uint timeout,
            bool force,
            bool reboot,
            uint reason
        );

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool AbortSystemShutdown(string machine);
    }
}
