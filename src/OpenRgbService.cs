using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace EmberRGB
{
    internal static class OpenRgbService
    {
        // The pinned x64 1.1 MSI service image and portable archive carry identical executable bytes.
        const string ImageHash = "E26AE71162795A8ABCFB90C05C1572A00BA06CA63B886ACA57392A0138963B1E";
        const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\OpenRGB";
        const string ManagedDirectory = "EmberRGB OpenRGB";

        [DataContract]
        sealed class Configuration
        {
            [DataMember(Name = "Server")]
            public ServerConfiguration Server;
        }

        [DataContract]
        sealed class ServerConfiguration
        {
            [DataMember(Name = "default_host")]
            public string Host;

            [DataMember(Name = "default_port")]
            public int Port;

            [DataMember(Name = "all_controllers")]
            public bool AllControllers;
        }

        static bool Administrator(SecurityIdentifier sid)
        {
            return sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
                || sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        }

        internal static bool ExactCommand(string registered, string image)
        {
            return String.Equals(registered, "\"" + image + "\"", StringComparison.OrdinalIgnoreCase)
                || (
                    image.IndexOf(' ') < 0
                    && String.Equals(registered, image, StringComparison.OrdinalIgnoreCase)
                );
        }

        static bool ProtectedFile(string path, bool directory)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                return false;
            FileSystemSecurity acl = directory
                ? (FileSystemSecurity)Directory.GetAccessControl(path)
                : File.GetAccessControl(path);
            if (!Administrator((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier))))
                return false;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (
                    rule.AccessControlType != AccessControlType.Allow
                    || (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0
                )
                    continue;
                if (
                    (
                        rule.FileSystemRights
                        & (
                            FileSystemRights.Write
                            | FileSystemRights.Delete
                            | FileSystemRights.DeleteSubdirectoriesAndFiles
                            | FileSystemRights.ChangePermissions
                            | FileSystemRights.TakeOwnership
                        )
                    ) != 0
                    && !Administrator((SecurityIdentifier)rule.IdentityReference)
                )
                    return false;
            }
            return true;
        }

        static bool ProtectedTree(string dir, ref int remaining)
        {
            if (remaining-- <= 0 || !ProtectedFile(dir, true))
                return false;
            foreach (var file in Directory.EnumerateFiles(dir))
                if (remaining-- <= 0 || !ProtectedFile(file, false))
                    return false;
            foreach (var child in Directory.EnumerateDirectories(dir))
                if (!ProtectedTree(child, ref remaining))
                    return false;
            return true;
        }

        static string Programs
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); }
        }

        static string ImagePath(string folder)
        {
            return Path.Combine(Programs, folder, "OpenRGB.exe");
        }

        internal static bool ManagedRegistered()
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(ServiceKey))
                    return key != null
                        && ExactCommand(key.GetValue("ImagePath") as string, ImagePath(ManagedDirectory));
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (System.Security.SecurityException)
            {
                return false;
            }
        }

        internal static bool LoopbackConfiguration(Stream stream)
        {
            if (stream.Length > 256 * 1024)
                return false;
            try
            {
                var config = (Configuration)
                    new DataContractJsonSerializer(typeof(Configuration)).ReadObject(stream);
                return config != null
                    && config.Server != null
                    && config.Server.Host == "127.0.0.1"
                    && config.Server.Port == 6742
                    && !config.Server.AllControllers;
            }
            catch (SerializationException)
            {
                return false;
            }
        }

        internal static bool Verified()
        {
            try
            {
                string image;
                bool managed;
                using (var key = Registry.LocalMachine.OpenSubKey(ServiceKey))
                {
                    if (key == null || Convert.ToInt32(key.GetValue("Type", 0)) != 16)
                        return false;
                    int start = Convert.ToInt32(key.GetValue("Start", 4));
                    var registered = key.GetValue("ImagePath") as string;
                    managed = ExactCommand(registered, ImagePath(ManagedDirectory));
                    image = ImagePath(managed ? ManagedDirectory : "OpenRGB");
                    if ((managed ? start != 3 : start != 2 && start != 3) || !ExactCommand(registered, image))
                        return false;
                    var acl = key.GetAccessControl();
                    if (!Administrator((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier))))
                        return false;
                    foreach (
                        RegistryAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                    )
                    {
                        if (
                            rule.AccessControlType == AccessControlType.Allow
                            && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0
                            && (
                                rule.RegistryRights
                                & (
                                    RegistryRights.SetValue
                                    | RegistryRights.CreateSubKey
                                    | RegistryRights.Delete
                                    | RegistryRights.ChangePermissions
                                    | RegistryRights.TakeOwnership
                                )
                            ) != 0
                            && !Administrator((SecurityIdentifier)rule.IdentityReference)
                        )
                            return false;
                    }
                }
                var folder = Path.GetDirectoryName(image);
                int remaining = 512;
                if (!ProtectedFile(Programs, true) || !ProtectedTree(folder, ref remaining))
                    return false;
                if (managed)
                    using (var config = File.OpenRead(Path.Combine(folder, "service_config", "OpenRGB.json")))
                        if (!LoopbackConfiguration(config))
                            return false;
                using (var file = File.OpenRead(image))
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") == ImageHash;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (System.Security.SecurityException)
            {
                return false;
            }
        }

        internal static void TryStartManaged()
        {
            try
            {
                if (!ManagedRegistered())
                    return;
                LightingOwnership.CheckOpenRgb();
                using (var service = new ServiceController("OpenRGB"))
                {
                    if (
                        !LightingOwnership.MayStartService(
                            service.Status == ServiceControllerStatus.Stopped,
                            LightingOwnership.ProcessCount("OpenRGB")
                        ) || !Verified()
                    )
                        return;
                    service.Refresh();
                    if (service.Status != ServiceControllerStatus.Stopped || !ManagedRegistered())
                        return;
                    service.Start();
                    // Discovery can continue even when OpenRGB needs longer to enumerate devices.
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(4));
                }
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.ServiceProcess.TimeoutException) { }
        }
    }
}
