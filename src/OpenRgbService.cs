using Microsoft.Win32;
using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace EmberRGB {
 internal static class OpenRgbService {
  // File table OpenRGB00_SVC in the exact x64 1.1 MSI. ServiceInstall has no arguments.
  const string ImageHash="E26AE71162795A8ABCFB90C05C1572A00BA06CA63B886ACA57392A0138963B1E";
  static bool Administrator(SecurityIdentifier sid) {
   return sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || sid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
    sid.Value=="S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
  }
  internal static bool ExactCommand(string registered, string image) {
   return String.Equals(registered,"\""+image+"\"",StringComparison.OrdinalIgnoreCase) ||
    (image.IndexOf(' ')<0 && String.Equals(registered,image,StringComparison.OrdinalIgnoreCase));
  }
  static bool ProtectedFile(string path,bool directory) {
   if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return false;
   FileSystemSecurity acl = directory ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
   if (!Administrator((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier)))) return false;
   foreach (FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))) {
    if (rule.AccessControlType!=AccessControlType.Allow || (rule.PropagationFlags&PropagationFlags.InheritOnly)!=0) continue;
    if ((rule.FileSystemRights & (FileSystemRights.Write|FileSystemRights.Delete|FileSystemRights.DeleteSubdirectoriesAndFiles|
        FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership))!=0 && !Administrator((SecurityIdentifier)rule.IdentityReference))
     return false;
   }
   return true;
  }
  static bool ProtectedTree(string dir,ref int remaining) {
   if (remaining--<=0 || !ProtectedFile(dir,true)) return false;
   foreach (var file in Directory.EnumerateFiles(dir))
    if (remaining--<=0 || !ProtectedFile(file,false)) return false;
   foreach (var child in Directory.EnumerateDirectories(dir)) if (!ProtectedTree(child,ref remaining)) return false;
   return true;
  }
  internal static bool Verified() {
   try {
    var programs=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    var folder=Path.Combine(programs,"OpenRGB");
    var image=Path.Combine(folder,"OpenRGB.exe");
    using (var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\OpenRGB")) {
     if(key==null || Convert.ToInt32(key.GetValue("Type",0))!=16) return false;
     int start=Convert.ToInt32(key.GetValue("Start",4));
     if ((start!=2 && start!=3) || !ExactCommand(key.GetValue("ImagePath") as string,image)) return false;
     var acl=key.GetAccessControl();
     if (!Administrator((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier)))) return false;
     foreach (RegistryAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))) {
      if (rule.AccessControlType==AccessControlType.Allow && (rule.PropagationFlags&PropagationFlags.InheritOnly)==0 &&
          (rule.RegistryRights & (RegistryRights.SetValue|RegistryRights.CreateSubKey|RegistryRights.Delete|
           RegistryRights.ChangePermissions|RegistryRights.TakeOwnership))!=0 && !Administrator((SecurityIdentifier)rule.IdentityReference))
       return false;
     }
    }
    int remaining=512;
    if (!ProtectedFile(programs,true) || !ProtectedTree(folder,ref remaining)) return false;
    using (var file=File.OpenRead(image))
    using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==ImageHash;
   } catch (IOException) { return false; }
   catch (UnauthorizedAccessException) { return false; }
   catch (System.Security.SecurityException) { return false; }
  }
 }
}
