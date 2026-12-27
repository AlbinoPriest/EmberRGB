using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    // The scheduled action is fixed and installed in an administrator-owned directory.
    // The broker accepts only a same-session pipe/PID pair, never executable paths or commands.
    public static class NetworkRegistration
    {
        const string LocalServiceSid = "S-1-5-19";
        const string ImpersonatePrivilege = "SeImpersonatePrivilege";
        public static string UserSid
        {
            get { return WindowsIdentity.GetCurrent().User.Value; }
        }
        public static string DirectoryPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "EmberRGB",
                    "Network"
                );
            }
        }
        public static string HelperPath
        {
            get { return Path.Combine(DirectoryPath, "EmberRGB.Network.exe"); }
        }

        static string TaskName(string sid)
        {
            return "EmberRGB.Network." + sid;
        }

        static string BrokerName(string sid)
        {
            return "EmberRGB.Network.Broker.v1." + sid;
        }

        public static string TaskSecurity(string sid)
        {
            new SecurityIdentifier(sid);
            return "O:BAG:SYD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;" + sid + ")";
        }

        public static string TaskXml(string sid, bool serviceAccount = false)
        {
            var doc = new XmlDocument();
            doc.LoadXml(
                "<Task version='1.3' xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><RegistrationInfo><Description>EmberRGB read-only app network accounting. Demand-start only; no boot trigger.</Description></RegistrationInfo><Triggers/><Principals><Principal id='User'><UserId/><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>true</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings><Actions Context='User'><Exec><Command/><Arguments/><WorkingDirectory/></Exec></Actions></Task>"
            );
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", doc.DocumentElement.NamespaceURI);
            new SecurityIdentifier(sid);
            doc.SelectSingleNode("//t:UserId", ns).InnerText = serviceAccount ? LocalServiceSid : sid;
            if (serviceAccount)
            {
                var logon = doc.SelectSingleNode("//t:LogonType", ns);
                logon.ParentNode.RemoveChild(logon);
                doc.SelectSingleNode("//t:RunLevel", ns).InnerText = "LeastPrivilege";
                // Task Scheduler strips this privilege unless the task requests it explicitly.
                var required = doc.CreateElement("RequiredPrivileges", doc.DocumentElement.NamespaceURI);
                var privilege = doc.CreateElement("Privilege", doc.DocumentElement.NamespaceURI);
                privilege.InnerText = ImpersonatePrivilege;
                required.AppendChild(privilege);
                doc.SelectSingleNode("//t:Principal", ns).AppendChild(required);
            }
            doc.SelectSingleNode("//t:Command", ns).InnerText = HelperPath;
            doc.SelectSingleNode("//t:Arguments", ns).InnerText =
                (serviceAccount ? "--account-broker " : "--broker ") + sid;
            doc.SelectSingleNode("//t:WorkingDirectory", ns).InnerText = DirectoryPath;
            return doc.OuterXml;
        }

        static dynamic Connect()
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            return service;
        }

        static void Release(object item)
        {
            if (item != null && Marshal.IsComObject(item))
                Marshal.FinalReleaseComObject(item);
        }

        static void NoLinks(string path)
        {
            for (var current = new DirectoryInfo(path); current != null; current = current.Parent)
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Network setup does not accept redirected directories.");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Network setup does not accept redirected files.");
        }

        static void SecureDirectory(string path)
        {
            NoLinks(path);
            System.IO.Directory.CreateDirectory(path);
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            foreach (
                var type in new[]
                {
                    WellKnownSidType.LocalSystemSid,
                    WellKnownSidType.BuiltinAdministratorsSid,
                    WellKnownSidType.BuiltinUsersSid,
                }
            )
                acl.AddAccessRule(
                    new FileSystemAccessRule(
                        new SecurityIdentifier(type, null),
                        type == WellKnownSidType.BuiltinUsersSid
                            ? FileSystemRights.ReadAndExecute
                            : FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow
                    )
                );
            System.IO.Directory.SetAccessControl(path, acl);
        }

        static bool Protected(string path, bool directory)
        {
            FileSystemSecurity acl = directory
                ? (FileSystemSecurity)System.IO.Directory.GetAccessControl(path)
                : File.GetAccessControl(path);
            var owner = (SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier));
            if (
                !owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                && !owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
            )
                return false;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (
                    rule.AccessControlType == AccessControlType.Allow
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
                    && !sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                    && !sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
                )
                    return false;
            }
            return true;
        }

        public static bool IsReady()
        {
            return RegistrationMode(UserSid) != 0;
        }

        public static bool HasOwnedRegistration
        {
            get { return RegistrationMode(UserSid, false) != 0; }
        }

        static bool OwnedTaskSecurity(string descriptor)
        {
            var acl = new RawSecurityDescriptor(descriptor);
            if (
                acl.Owner == null
                || acl.DiscretionaryAcl == null
                || (
                    !acl.Owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                    && !acl.Owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
                )
            )
                return false;
            foreach (GenericAce item in acl.DiscretionaryAcl)
            {
                var ace = item as CommonAce;
                if (ace == null)
                    return false;
                if (
                    ace.AceQualifier == AceQualifier.AccessAllowed
                    && (ace.AccessMask & 0x500d0116) != 0
                    && !ace.SecurityIdentifier.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                    && !ace.SecurityIdentifier.IsWellKnown(WellKnownSidType.LocalSystemSid)
                )
                    return false;
            }
            return true;
        }

        static int RegistrationMode(string sid, bool requireReady = true)
        {
            object service = null,
                folder = null,
                task = null;
            try
            {
                new SecurityIdentifier(sid);
                NoLinks(HelperPath);
                string parent = Path.GetDirectoryName(DirectoryPath);
                if (
                    (requireReady && !File.Exists(HelperPath))
                    || (Directory.Exists(parent) && !Protected(parent, true))
                    || (Directory.Exists(DirectoryPath) && !Protected(DirectoryPath, true))
                    || (File.Exists(HelperPath) && !Protected(HelperPath, false))
                )
                    return 0;
                dynamic scheduler = Connect();
                service = scheduler;
                dynamic root = scheduler.GetFolder("\\");
                folder = root;
                dynamic registered = root.GetTask(TaskName(sid));
                task = registered;
                if (!OwnedTaskSecurity((string)registered.GetSecurityDescriptor(5)))
                    return 0;
                var doc = new XmlDocument { XmlResolver = null };
                doc.LoadXml((string)registered.Xml);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("t", doc.DocumentElement.NamespaceURI);
                if (
                    doc.SelectNodes("//t:Actions/*", ns).Count != 1
                    || doc.SelectNodes("//t:Triggers/*", ns).Count != 0
                    || doc.SelectSingleNode("//t:Exec/t:Command", ns).InnerText != HelperPath
                    || doc.SelectSingleNode("//t:WorkingDirectory", ns).InnerText != DirectoryPath
                )
                    return 0;
                string user = doc.SelectSingleNode("//t:UserId", ns).InnerText;
                string args = doc.SelectSingleNode("//t:Exec/t:Arguments", ns).InnerText;
                var logonNode = doc.SelectSingleNode("//t:LogonType", ns);
                string logon = logonNode == null ? "" : logonNode.InnerText;
                if (
                    args == "--broker " + sid
                    && user == sid
                    && logon == "InteractiveToken"
                    && doc.SelectSingleNode("//t:RunLevel", ns).InnerText == "HighestAvailable"
                )
                    return 1;
                if (args != "--account-broker " + sid || (int)registered.Definition.Principal.LogonType != 5)
                    return 0;
                // Older registrations remain owned so setup can repair them and uninstall can remove them.
                var privileges = doc.SelectNodes("//t:Principal/t:RequiredPrivileges/t:Privilege", ns);
                if (
                    requireReady && (privileges.Count != 1 || privileges[0].InnerText != ImpersonatePrivilege)
                )
                    return 0;
                var expected = new SecurityIdentifier(LocalServiceSid);
                return
                    user == LocalServiceSid
                    || expected.Equals(new NTAccount(user).Translate(typeof(SecurityIdentifier)))
                    ? 2
                    : 0;
            }
            catch
            {
                return 0;
            }
            finally
            {
                Release(task);
                Release(folder);
                Release(service);
            }
        }

        public static bool AccountBroker
        {
            get { return RegistrationMode(UserSid) == 2; }
        }

        static string PendingFile(string sid)
        {
            return Path.Combine(DirectoryPath, "removing-" + new SecurityIdentifier(sid).Value + ".marker");
        }

        static bool HasJournal(string sid)
        {
            try
            {
                var file = PendingFile(sid);
                NoLinks(file);
                return File.Exists(file) && Protected(DirectoryPath, true) && Protected(file, false);
            }
            catch
            {
                return false;
            }
        }

        public static bool PendingRemoval
        {
            get { return HasJournal(UserSid); }
        }

        static void RemoveOwnedTask(dynamic folder, string sid)
        {
            string PendingPath = PendingFile(sid);
            if (RegistrationMode(sid, false) != 0)
            {
                dynamic task = folder.GetTask(TaskName(sid));
                try
                {
                    if ((int)task.State == 4)
                        throw new IOException("App traffic collection is still stopping.");
                }
                finally
                {
                    Release((object)task);
                }
                if (!Directory.Exists(DirectoryPath))
                {
                    SecureDirectory(Path.GetDirectoryName(DirectoryPath));
                    SecureDirectory(DirectoryPath);
                }
                NoLinks(PendingPath);
                File.WriteAllText(PendingPath, sid);
                var journalAcl = File.GetAccessControl(PendingPath);
                journalAcl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                File.SetAccessControl(PendingPath, journalAcl);
                folder.DeleteTask(TaskName(sid), 0);
            }
            else if (!HasJournal(sid))
                throw new IOException("This account has no verified app traffic removal in progress.");
            // The protected executable is shared by the per-user demand tasks.
            dynamic tasks = folder.GetTasks(1);
            try
            {
                for (int i = 1; i <= tasks.Count; i++)
                {
                    dynamic other = tasks.Item(i);
                    try
                    {
                        if (
                            ((string)other.Name).StartsWith(
                                "EmberRGB.Network.",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            if (
                                String.Equals(
                                    (string)other.Name,
                                    TaskName(sid),
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                                throw new IOException("The task is still registered.");
                            File.Delete(PendingPath);
                            return;
                        }
                    }
                    finally
                    {
                        Release((object)other);
                    }
                }
            }
            finally
            {
                Release((object)tasks);
            }
            NoLinks(HelperPath);
            if (!Protected(DirectoryPath, true) || (File.Exists(HelperPath) && !Protected(HelperPath, false)))
                throw new IOException("Unexpected helper permissions.");
            File.Delete(HelperPath);
            File.Delete(PendingPath);
            if (Directory.GetFileSystemEntries(DirectoryPath).Length == 0)
                Directory.Delete(DirectoryPath);
            string parent = Path.GetDirectoryName(DirectoryPath);
            if (Directory.GetFileSystemEntries(parent).Length == 0)
                Directory.Delete(parent);
        }

        public static int Install(string sid, bool remove)
        {
            return sid == UserSid ? InstallVerified(sid, remove, false) : 2;
        }

        static FileStream AcquireRegistrationLock()
        {
            // The parent outlives every per-user registration and shared component.
            // CreateNew never opens or deletes another installer's existing file.
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                ".EmberRGB.Network.Registration.lock"
            );
            var wait = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    return new FileStream(
                        path,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None,
                        1,
                        FileOptions.DeleteOnClose
                    );
                }
                catch (IOException)
                {
                    if (wait.ElapsedMilliseconds >= 15000)
                        throw new IOException("Another app traffic registration is in progress.");
                    Thread.Sleep(100);
                }
            }
        }

        static string registrationError;

        static int InstallVerified(string sid, bool remove, bool standardAccount)
        {
            try
            {
                using (AcquireRegistrationLock())
                    return ChangeRegistration(sid, remove, standardAccount);
            }
            catch (Exception error)
            {
                registrationError = error.GetBaseException().Message;
                return 1;
            }
        }

        static bool HasManagedTask(dynamic root)
        {
            dynamic tasks = root.GetTasks(1);
            try
            {
                for (int i = 1; i <= tasks.Count; i++)
                {
                    dynamic entry = tasks.Item(i);
                    try
                    {
                        if (
                            ((string)entry.Name).StartsWith(
                                "EmberRGB.Network.",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                            return true;
                    }
                    finally
                    {
                        Release((object)entry);
                    }
                }
                return false;
            }
            finally
            {
                Release((object)tasks);
            }
        }

        internal static void PublishWithRegistration(
            string stage,
            string target,
            Action register,
            Func<bool> stillReferenced
        )
        {
            bool replacing = File.Exists(target);
            string backup = stage + ".previous";
            if (replacing)
                File.Replace(stage, target, backup);
            else
                File.Move(stage, target);
            try
            {
                register();
            }
            catch
            {
                // Roll back the exact previous bytes if other accounts already shared the
                // helper. Keep a new copy only if a task still refers to it.
                if (replacing)
                    File.Replace(backup, target, null);
                else if (!stillReferenced())
                    File.Delete(target);
                throw;
            }
            if (replacing)
                File.Delete(backup);
        }

        static int ChangeRegistration(string sid, bool remove, bool standardAccount)
        {
            object service = null,
                folder = null,
                task = null;
            try
            {
                if (
                    !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(
                        WindowsBuiltInRole.Administrator
                    )
                )
                    return 2;
                dynamic scheduler = Connect();
                service = scheduler;
                dynamic root = scheduler.GetFolder("\\");
                folder = root;
                if (remove)
                {
                    RemoveOwnedTask(root, sid);
                    return 0;
                }
                object existing = null;
                try
                {
                    existing = root.GetTask(TaskName(sid));
                }
                // Automation may surface WIN32_FILE_NOT_FOUND as FileNotFoundException
                // instead of COMException. Only this exact status permits first creation.
                catch (Exception missing)
                {
                    if (missing.GetBaseException().HResult != unchecked((int)0x80070002))
                        throw;
                }
                if (existing != null)
                {
                    Release(existing);
                    if (RegistrationMode(sid, false) == 0)
                        throw new IOException("The existing task is not an owned EmberRGB registration.");
                }
                SecureDirectory(Path.GetDirectoryName(DirectoryPath));
                SecureDirectory(DirectoryPath);
                NoLinks(HelperPath);
                string source = Process.GetCurrentProcess().MainModule.FileName;
                string temp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.Copy(source, temp, false);
                    var acl = File.GetAccessControl(temp);
                    acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                    File.SetAccessControl(temp, acl);
                    if (File.Exists(HelperPath) && !Protected(HelperPath, false))
                        throw new IOException("Unexpected helper permissions.");
                    PublishWithRegistration(
                        temp,
                        HelperPath,
                        () =>
                        {
                            string principal = standardAccount ? LocalServiceSid : sid;
                            task = root.RegisterTask(
                                TaskName(sid),
                                TaskXml(sid, standardAccount),
                                6 | 16,
                                principal,
                                null,
                                standardAccount ? 5 : 3,
                                TaskSecurity(sid)
                            );
                            if (RegistrationMode(sid) != (standardAccount ? 2 : 1))
                                throw new IOException(
                                    "Windows did not confirm the protected task identity, action or permissions."
                                );
                        },
                        () => HasManagedTask(root)
                    );
                }
                finally
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                return 0;
            }
            finally
            {
                Release(task);
                Release(folder);
                Release(service);
            }
        }

        public static async Task Setup()
        {
            string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EmberRGB.Network.exe");
            int code = await Task.Run(() => Approve(source, "install"));
            if (code != 0 || !IsReady())
                throw new IOException(
                    "App traffic setup did not finish. Retry and approve the protected collector."
                );
        }

        public static int Approve(string image, string action)
        {
            return Approve(
                image,
                action,
                (file, args) =>
                {
                    using (
                        var child = Process.Start(
                            new ProcessStartInfo(file, args)
                            {
                                UseShellExecute = true,
                                Verb = "runas",
                                WindowStyle = ProcessWindowStyle.Hidden,
                            }
                        )
                    )
                        return child == null ? 0 : child.Id;
                }
            );
        }

        internal static int Approve(string image, string action, Func<string, string, int> launch)
        {
            if (action != "install" && action != "remove")
                return 2;
            string name = "EmberRGB.Network." + Guid.NewGuid().ToString("N");
            var acl = PipeAcl(UserSid);
            acl.SetOwner(new SecurityIdentifier(UserSid));
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions,
                    AccessControlType.Allow
                )
            );
            using (
                var server = new NamedPipeServerStream(
                    name,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    64,
                    64,
                    acl
                )
            )
            {
                var connection = server.WaitForConnectionAsync();
                string args =
                    "--approved-"
                    + action
                    + " "
                    + UserSid
                    + " "
                    + Process.GetCurrentProcess().Id
                    + " "
                    + name;
                using (var locked = File.Open(image, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int child = launch(image, args);
                    if (child == 0 || !connection.Wait(15000))
                        return 1;
                    uint id;
                    if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out id) || id != child)
                        return 2;
                    using (var deadline = new Timer(o => server.Dispose(), null, 60000, Timeout.Infinite))
                    {
                        server.WriteByte(action == "install" ? (byte)1 : (byte)2);
                        server.Flush();
                        var reader = new BinaryReader(server, Encoding.UTF8, true);
                        int result = reader.ReadInt32();
                        if (result != 0)
                        {
                            string detail = reader.ReadString();
                            throw new IOException("Protected app traffic setup failed. " + detail);
                        }
                        return result;
                    }
                }
            }
        }

        public static int Approved(string[] args)
        {
            try
            {
                if (
                    args.Length != 4
                    || !ValidPipe(args[3])
                    || (args[0] != "--approved-install" && args[0] != "--approved-remove")
                )
                    return 2;
                var owner = new SecurityIdentifier(args[1]);
                if (!owner.IsAccountSid())
                    return 2;
                int parent;
                if (!Int32.TryParse(args[2], out parent) || parent <= 0)
                    return 2;
                bool remove = args[0] == "--approved-remove";
                using (
                    var pipe = new NamedPipeClientStream(
                        ".",
                        args[3],
                        PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions,
                        PipeOptions.None,
                        TokenImpersonationLevel.Identification,
                        HandleInheritability.None
                    )
                )
                {
                    pipe.Connect(10000);
                    using (var deadline = new Timer(o => pipe.Dispose(), null, 5000, Timeout.Infinite))
                    {
                        uint actual;
                        if (
                            !GetNamedPipeServerProcessId(pipe.SafePipeHandle, out actual)
                            || actual != parent
                            || !owner.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))
                            || !ProcessOwnedBy(parent, owner)
                        )
                            return 2;
                        if (pipe.ReadByte() != (remove ? 2 : 1))
                            return 2;
                    }
                    int result = InstallVerified(owner.Value, remove, owner.Value != UserSid);
                    var writer = new BinaryWriter(pipe, Encoding.UTF8, true);
                    writer.Write(result);
                    if (result != 0)
                    {
                        string detail = registrationError ?? "Access denied.";
                        writer.Write(detail.Substring(0, Math.Min(480, detail.Length)));
                    }
                    writer.Flush();
                    return result;
                }
            }
            catch
            {
                return 1;
            }
        }

        public static bool ValidPipe(string name)
        {
            return name != null && Regex.IsMatch(name, @"\AEmberRGB\.Network\.[0-9a-f]{32}\z");
        }

        static PipeSecurity PipeAcl(string sid)
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(sid),
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow
                )
            );
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Deny
                )
            );
            return acl;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle pipe,
            out uint id
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle pipe,
            out uint id
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(
            IntPtr process,
            uint flags,
            StringBuilder path,
            ref int count
        );

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);

        static SafeWaitHandle OwnedProcess(int id, SecurityIdentifier owner)
        {
            if (id <= 0)
                return null;
            var process = new SafeWaitHandle(OpenProcess(0x1000 | 0x100000, false, (uint)id), true);
            try
            {
                IntPtr token;
                if (!process.IsInvalid && OpenProcessToken(process.DangerousGetHandle(), 8, out token))
                {
                    try
                    {
                        using (var identity = new WindowsIdentity(token))
                        {
                            if (owner.Equals(identity.User))
                            {
                                var result = process;
                                process = null;
                                return result;
                            }
                        }
                    }
                    finally
                    {
                        CloseHandle(token);
                    }
                }
                return null;
            }
            finally
            {
                if (process != null)
                    process.Dispose();
            }
        }

        static bool ProcessOwnedBy(int id, SecurityIdentifier owner)
        {
            using (var process = OwnedProcess(id, owner))
                return process != null;
        }

        // An open process handle pins the PID until the process object is released.
        // Publish only PIDs observed alive for the entire sampling interval. New
        // processes warm for one interval; pause and disconnect release every handle.
        internal static bool EventIsEligible(Dictionary<int, long> eligible, int pid, long eventQpc)
        {
            long since;
            return eventQpc > 0 && eligible.TryGetValue(pid, out since) && eventQpc >= since;
        }

        sealed class AccountProcessWindow : IDisposable
        {
            readonly NamedPipeServerStream pipe;
            readonly SecurityIdentifier owner;
            readonly uint session;
            readonly Dictionary<int, SafeWaitHandle> tracked = new Dictionary<int, SafeWaitHandle>();
            volatile Dictionary<int, long> eligible = new Dictionary<int, long>();

            public bool AcceptEvent(int pid, long eventQpc)
            {
                return EventIsEligible(eligible, pid, eventQpc);
            }

            public AccountProcessWindow(NamedPipeServerStream pipe, SecurityIdentifier owner, uint session)
            {
                this.pipe = pipe;
                this.owner = owner;
                this.session = session;
            }

            public HashSet<int> Filter(int[] candidates)
            {
                var current = new HashSet<int>(candidates);
                var known = new HashSet<int>();
                var remove = new List<int>();
                foreach (var pair in tracked)
                {
                    if (current.Contains(pair.Key) && WaitForSingleObject(pair.Value, 0) == 258)
                        known.Add(pair.Key);
                    else
                        remove.Add(pair.Key);
                }
                var next = new Dictionary<int, long>(eligible);
                foreach (int pid in remove)
                {
                    next.Remove(pid);
                    tracked[pid].Dispose();
                    tracked.Remove(pid);
                }
                RunAsAccountClient(
                    pipe,
                    owner,
                    () =>
                    {
                        foreach (int pid in current)
                        {
                            if (tracked.ContainsKey(pid) || pid <= 0)
                                continue;
                            var process = OwnedProcess(pid, owner);
                            if (process == null)
                                continue;
                            uint located;
                            if (ProcessIdToSessionId((uint)pid, out located) && located == session)
                            {
                                tracked.Add(pid, process);
                                next[pid] = Stopwatch.GetTimestamp();
                            }
                            else
                                process.Dispose();
                        }
                    }
                );
                eligible = next;
                return known;
            }

            public void Dispose()
            {
                eligible = new Dictionary<int, long>();
                foreach (var process in tracked.Values)
                    process.Dispose();
                tracked.Clear();
            }
        }

        static string AccountPipe(string sid)
        {
            return "EmberRGB.Network.Account.v1." + sid;
        }

        static void RunAsAccountClient(NamedPipeServerStream pipe, SecurityIdentifier owner, Action action)
        {
            // Keep authorization and handle opens inside the scope created by the pipe.
            pipe.RunAsClient(() =>
            {
                using (var caller = WindowsIdentity.GetCurrent(TokenAccessLevels.Query))
                {
                    if (
                        !owner.Equals(caller.User)
                        || caller.ImpersonationLevel != TokenImpersonationLevel.Impersonation
                    )
                        throw new IOException(
                            "The app traffic broker could not impersonate the requesting account."
                        );
                    action();
                }
            });
        }

        public static NamedPipeClientStream ConnectAccount()
        {
            string sid = UserSid;
            if (RegistrationMode(sid) != 2)
                throw new IOException("The protected app traffic task needs setup.");
            object service = null,
                folder = null,
                task = null,
                running = null;
            try
            {
                dynamic scheduler = Connect();
                service = scheduler;
                dynamic root = scheduler.GetFolder("\\");
                folder = root;
                dynamic registered = root.GetTask(TaskName(sid));
                task = registered;
                running = registered.Run(null);
                var pipe = new NamedPipeClientStream(
                    ".",
                    AccountPipe(sid),
                    PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions,
                    PipeOptions.None,
                    TokenImpersonationLevel.Impersonation,
                    HandleInheritability.None
                );
                try
                {
                    pipe.Connect(12000);
                    var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
                    if (!new SecurityIdentifier(LocalServiceSid).Equals(owner))
                        throw new IOException("App traffic broker ownership changed.");
                    using (var deadline = new Timer(o => pipe.Dispose(), null, 5000, Timeout.Infinite))
                    {
                        var writer = new BinaryWriter(pipe, Encoding.UTF8, true);
                        var reader = new BinaryReader(pipe, Encoding.UTF8, true);
                        writer.Write(Process.GetCurrentProcess().Id);
                        writer.Flush();
                        int response = reader.ReadInt32();
                        if (response == 0x454E5430)
                            throw new IOException(reader.ReadString());
                        if (response != 0x454E5431)
                            throw new IOException("App traffic broker rejected the connection.");
                    }
                    return pipe;
                }
                catch
                {
                    pipe.Dispose();
                    throw;
                }
            }
            finally
            {
                Release(running);
                Release(task);
                Release(folder);
                Release(service);
            }
        }

        public static int AccountWorker(string sid)
        {
            try
            {
                if (
                    UserSid != LocalServiceSid
                    || !String.Equals(
                        Process.GetCurrentProcess().MainModule.FileName,
                        HelperPath,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return 2;
                var owner = new SecurityIdentifier(sid);
                var acl = new PipeSecurity();
                acl.SetAccessRuleProtection(true, false);
                acl.SetOwner(new SecurityIdentifier(LocalServiceSid));
                acl.AddAccessRule(
                    new PipeAccessRule(
                        new SecurityIdentifier(LocalServiceSid),
                        PipeAccessRights.FullControl,
                        AccessControlType.Allow
                    )
                );
                acl.AddAccessRule(
                    new PipeAccessRule(
                        owner,
                        PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions,
                        AccessControlType.Allow
                    )
                );
                acl.AddAccessRule(
                    new PipeAccessRule(
                        new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                        PipeAccessRights.FullControl,
                        AccessControlType.Deny
                    )
                );
                using (
                    var pipe = new NamedPipeServerStream(
                        AccountPipe(sid),
                        PipeDirection.InOut,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        65536,
                        65536,
                        acl
                    )
                )
                {
                    if (!pipe.WaitForConnectionAsync().Wait(20000))
                        return 1;
                    uint session = 0;
                    using (var deadline = new Timer(o => pipe.Dispose(), null, 5000, Timeout.Infinite))
                    {
                        var writer = new BinaryWriter(pipe, Encoding.UTF8, true);
                        try
                        {
                            int parent = new BinaryReader(pipe, Encoding.UTF8, true).ReadInt32();
                            uint client;
                            if (
                                parent <= 0
                                || !GetNamedPipeClientProcessId(pipe.SafePipeHandle, out client)
                                || client != parent
                            )
                                throw new IOException(
                                    "The app traffic broker could not verify the requesting process ID."
                                );
                            RunAsAccountClient(
                                pipe,
                                owner,
                                () =>
                                {
                                    if (!ProcessIdToSessionId(client, out session))
                                        throw new IOException(
                                            "The app traffic broker could not verify the requesting Windows session."
                                        );
                                }
                            );
                        }
                        catch (Exception error)
                        {
                            writer.Write(0x454E5430);
                            string detail = error.GetBaseException().Message;
                            writer.Write(
                                "App traffic broker handshake failed. "
                                    + detail.Substring(0, Math.Min(480, detail.Length))
                            );
                            writer.Flush();
                            return 2;
                        }
                        writer.Write(0x454E5431);
                        writer.Flush();
                    }
                    using (var window = new AccountProcessWindow(pipe, owner, session))
                        return NetworkHelper.Serve(pipe, window.Filter, window.Dispose, window.AcceptEvent);
                }
            }
            catch
            {
                return 1;
            }
        }

        [DllImport("kernel32.dll")]
        static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

        public static bool TrustedHelper(uint id)
        {
            IntPtr handle = OpenProcess(0x1000, false, id);
            if (handle == IntPtr.Zero)
                return false;
            try
            {
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                using (var process = Process.GetProcessById((int)id))
                    return process.SessionId == Process.GetCurrentProcess().SessionId
                        && QueryFullProcessImageName(handle, 0, path, ref length)
                        && String.Equals(path.ToString(), HelperPath, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        public static void Request(string name, int parent)
        {
            if (!ValidPipe(name) || parent <= 0 || !IsReady())
                throw new IOException("Set up automatic app traffic in Preferences first.");
            object service = null,
                folder = null,
                task = null,
                running = null;
            try
            {
                dynamic s = Connect();
                service = s;
                dynamic f = s.GetFolder("\\");
                folder = f;
                dynamic t = f.GetTask(TaskName(UserSid));
                task = t;
                var wait = Stopwatch.StartNew();
                while ((int)t.State == 4 && wait.ElapsedMilliseconds < 6000)
                    Thread.Sleep(100);
                if ((int)t.State == 4)
                    throw new IOException(
                        "The previous network session is still closing. Retry in a moment."
                    );
                running = t.Run(null);
                using (
                    var pipe = new NamedPipeClientStream(
                        ".",
                        BrokerName(UserSid),
                        PipeDirection.InOut,
                        PipeOptions.None
                    )
                )
                {
                    pipe.Connect(10000);
                    using (var deadline = new Timer(o => pipe.Dispose(), null, 5000, Timeout.Infinite))
                    {
                        uint server;
                        if (
                            !GetNamedPipeServerProcessId(pipe.SafePipeHandle, out server)
                            || !TrustedHelper(server)
                        )
                            throw new IOException("Network broker identity could not be verified.");
                        using (var writer = new BinaryWriter(pipe, Encoding.UTF8, true))
                        using (var reader = new BinaryReader(pipe, Encoding.UTF8, true))
                        {
                            byte[] bytes = Encoding.ASCII.GetBytes(name);
                            writer.Write(bytes.Length);
                            writer.Write(bytes);
                            writer.Write(parent);
                            writer.Flush();
                            if (reader.ReadInt32() != 0x454E5431)
                                throw new IOException("Network broker rejected the connection.");
                        }
                    }
                }
            }
            finally
            {
                Release(running);
                Release(task);
                Release(folder);
                Release(service);
            }
        }

        public static int Broker(string sid)
        {
            if (sid != UserSid)
                return 2;
            try
            {
                using (
                    var pipe = new NamedPipeServerStream(
                        BrokerName(sid),
                        PipeDirection.InOut,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        1024,
                        1024,
                        PipeAcl(sid)
                    )
                )
                {
                    var connected = pipe.WaitForConnectionAsync();
                    if (!connected.Wait(20000))
                        return 1;
                    string name;
                    int parent;
                    using (var deadline = new Timer(o => pipe.Dispose(), null, 5000, Timeout.Infinite))
                    using (var reader = new BinaryReader(pipe, Encoding.UTF8, true))
                    using (var writer = new BinaryWriter(pipe, Encoding.UTF8, true))
                    {
                        int count = reader.ReadInt32();
                        if (count < 1 || count > 128)
                            return 2;
                        byte[] bytes = reader.ReadBytes(count);
                        if (bytes.Length != count)
                            return 2;
                        name = Encoding.ASCII.GetString(bytes);
                        parent = reader.ReadInt32();
                        uint client;
                        if (
                            !ValidPipe(name)
                            || !GetNamedPipeClientProcessId(pipe.SafePipeHandle, out client)
                            || client != parent
                        )
                            return 2;
                        using (var process = Process.GetProcessById(parent))
                            if (process.SessionId != Process.GetCurrentProcess().SessionId)
                                return 2;
                        writer.Write(0x454E5431);
                        writer.Flush();
                    }
                    return NetworkHelper.Run(new[] { name, parent.ToString() });
                }
            }
            catch
            {
                return 1;
            }
        }
    }
}
