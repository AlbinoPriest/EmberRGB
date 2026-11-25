using System;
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

namespace EmberRGB {
 // The scheduled action is fixed and installed in an administrator-owned directory.
 // The broker accepts only a same-session pipe/PID pair, never executable paths or commands.
 public static class NetworkRegistration {
  public static string UserSid {get{return WindowsIdentity.GetCurrent().User.Value;}}
  public static string DirectoryPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"EmberRGB","Network");}}
  public static string HelperPath {get{return Path.Combine(DirectoryPath,"EmberRGB.Network.exe");}}
  static string TaskName(string sid){return "EmberRGB.Network."+sid;}
  static string BrokerName(string sid){return "EmberRGB.Network.Broker.v1."+sid;}
  public static string TaskSecurity(string sid){new SecurityIdentifier(sid);return "O:BAG:SYD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+sid+")";}
  public static string TaskXml(string sid){
   var doc=new XmlDocument();doc.LoadXml("<Task version='1.3' xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><RegistrationInfo><Description>EmberRGB read-only app network accounting. Demand-start only; no boot trigger.</Description></RegistrationInfo><Triggers/><Principals><Principal id='User'><UserId/><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>true</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings><Actions Context='User'><Exec><Command/><Arguments/><WorkingDirectory/></Exec></Actions></Task>");
   var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);doc.SelectSingleNode("//t:UserId",ns).InnerText=new SecurityIdentifier(sid).Value;doc.SelectSingleNode("//t:Command",ns).InnerText=HelperPath;doc.SelectSingleNode("//t:Arguments",ns).InnerText="--broker "+sid;doc.SelectSingleNode("//t:WorkingDirectory",ns).InnerText=DirectoryPath;return doc.OuterXml;
  }
  static dynamic Connect(){dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));service.Connect();return service;}
  static void Release(object item){if(item!=null&&Marshal.IsComObject(item))Marshal.FinalReleaseComObject(item);}
  static void NoLinks(string path){for(var current=new DirectoryInfo(path);current!=null;current=current.Parent)if(current.Exists&&(current.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Network setup does not accept redirected directories.");if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Network setup does not accept redirected files.");}
  static void SecureDirectory(string path){NoLinks(path);System.IO.Directory.CreateDirectory(path);var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null));foreach(var type in new[]{WellKnownSidType.LocalSystemSid,WellKnownSidType.BuiltinAdministratorsSid,WellKnownSidType.BuiltinUsersSid})acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(type,null),type==WellKnownSidType.BuiltinUsersSid?FileSystemRights.ReadAndExecute:FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));System.IO.Directory.SetAccessControl(path,acl);}
  static bool Protected(string path,bool directory){FileSystemSecurity acl=directory?(FileSystemSecurity)System.IO.Directory.GetAccessControl(path):File.GetAccessControl(path);var owner=(SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier));if(!owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)&&!owner.IsWellKnown(WellKnownSidType.LocalSystemSid))return false;foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){var sid=(SecurityIdentifier)rule.IdentityReference;if(rule.AccessControlType==AccessControlType.Allow&&(rule.FileSystemRights&(FileSystemRights.Write|FileSystemRights.Delete|FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership|FileSystemRights.DeleteSubdirectoriesAndFiles))!=0&&!sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)&&!sid.IsWellKnown(WellKnownSidType.LocalSystemSid))return false;}return true;}
  public static bool IsReady(){object service=null,folder=null,task=null;try{NoLinks(HelperPath);if(!File.Exists(HelperPath)||!Protected(Path.GetDirectoryName(DirectoryPath),true)||!Protected(DirectoryPath,true)||!Protected(HelperPath,false))return false;dynamic s=Connect();service=s;dynamic f=s.GetFolder("\\");folder=f;dynamic t=f.GetTask(TaskName(UserSid));task=t;var doc=new XmlDocument{XmlResolver=null};doc.LoadXml((string)t.Xml);var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);return doc.SelectNodes("//t:Actions/*",ns).Count==1&&doc.SelectNodes("//t:Triggers/*",ns).Count==0&&doc.SelectSingleNode("//t:Exec/t:Command",ns).InnerText==HelperPath&&doc.SelectSingleNode("//t:Exec/t:Arguments",ns).InnerText=="--broker "+UserSid&&doc.SelectSingleNode("//t:UserId",ns).InnerText==UserSid&&doc.SelectSingleNode("//t:RunLevel",ns).InnerText=="HighestAvailable"&&doc.SelectSingleNode("//t:LogonType",ns).InnerText=="InteractiveToken"&&doc.SelectSingleNode("//t:WorkingDirectory",ns).InnerText==DirectoryPath;}catch{return false;}finally{Release(task);Release(folder);Release(service);}}
  static string PendingPath {get{return Path.Combine(DirectoryPath,"removing-"+UserSid+".marker");}}
  public static bool PendingRemoval {get{try{NoLinks(PendingPath);return File.Exists(PendingPath)&&Protected(DirectoryPath,true)&&Protected(PendingPath,false);}catch{return false;}}}
  static void RemoveOwnedTask(dynamic folder, string sid) {
   if (IsReady()) {
    dynamic task=folder.GetTask(TaskName(sid));
    try { if ((int)task.State==4) throw new IOException("App traffic collection is still stopping."); }
    finally { Release((object)task); }
    NoLinks(PendingPath);
    File.WriteAllText(PendingPath,sid);
    var journalAcl=File.GetAccessControl(PendingPath);
    journalAcl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null));
    File.SetAccessControl(PendingPath,journalAcl);
    folder.DeleteTask(TaskName(sid),0);
   } else if (!PendingRemoval) throw new IOException("This account has no verified app traffic removal in progress.");
   // The protected executable is shared by the per-user demand tasks.
   dynamic tasks=folder.GetTasks(1);
   try {
    for (int i=1; i<=tasks.Count; i++) {
     dynamic other=tasks.Item(i);
     try {
      if (((string)other.Name).StartsWith("EmberRGB.Network.",StringComparison.OrdinalIgnoreCase)) {
       if(String.Equals((string)other.Name,TaskName(sid),StringComparison.OrdinalIgnoreCase))throw new IOException("The task is still registered.");
       File.Delete(PendingPath);return;
      }
     } finally { Release((object)other); }
    }
   } finally { Release((object)tasks); }
   NoLinks(HelperPath);
   if (!Protected(DirectoryPath,true) || (File.Exists(HelperPath)&&!Protected(HelperPath,false))) throw new IOException("Unexpected helper permissions.");
   File.Delete(HelperPath);File.Delete(PendingPath);
   if (Directory.GetFileSystemEntries(DirectoryPath).Length==0) Directory.Delete(DirectoryPath);
   string parent=Path.GetDirectoryName(DirectoryPath);
   if (Directory.GetFileSystemEntries(parent).Length==0) Directory.Delete(parent);
  }
  public static int Install(string sid,bool remove){object service=null,folder=null,task=null;try{if(sid!=UserSid||!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 2;dynamic s=Connect();service=s;dynamic f=s.GetFolder("\\");folder=f;if(remove){RemoveOwnedTask(f,sid);return 0;}SecureDirectory(Path.GetDirectoryName(DirectoryPath));SecureDirectory(DirectoryPath);NoLinks(HelperPath);File.Copy(Process.GetCurrentProcess().MainModule.FileName,HelperPath,true);var acl=new FileSecurity();acl.SetAccessRuleProtection(false,false);acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null));File.SetAccessControl(HelperPath,acl);task=f.RegisterTask(TaskName(sid),TaskXml(sid),6|16,sid,null,3,TaskSecurity(sid));return IsReady()?0:1;}catch{return 1;}finally{Release(task);Release(folder);Release(service);}}
  public static async Task Setup(){string source=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EmberRGB.Network.exe");using(var process=Process.Start(new ProcessStartInfo(source,"--install "+UserSid){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden})){if(process==null)throw new IOException("Windows did not start network setup.");await Task.Run(()=>process.WaitForExit());if(process.ExitCode!=0||!IsReady())throw new IOException("Automatic app traffic setup did not complete. Approve setup using the same Windows account.");}}
  public static bool ValidPipe(string name){return name!=null&&Regex.IsMatch(name,@"\AEmberRGB\.Network\.[0-9a-f]{32}\z");}
  static PipeSecurity PipeAcl(string sid){var acl=new PipeSecurity();acl.SetAccessRuleProtection(true,false);acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid),PipeAccessRights.FullControl,AccessControlType.Allow));acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));return acl;}
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe,out uint id);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe,out uint id);
  [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref int count);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  public static bool TrustedHelper(uint id){IntPtr handle=OpenProcess(0x1000,false,id);if(handle==IntPtr.Zero)return false;try{var path=new StringBuilder(32768);int length=path.Capacity;using(var process=Process.GetProcessById((int)id))return process.SessionId==Process.GetCurrentProcess().SessionId&&QueryFullProcessImageName(handle,0,path,ref length)&&String.Equals(path.ToString(),HelperPath,StringComparison.OrdinalIgnoreCase);}catch{return false;}finally{CloseHandle(handle);}}
  public static void Request(string name,int parent){if(!ValidPipe(name)||parent<=0||!IsReady())throw new IOException("Set up automatic app traffic in Preferences first.");object service=null,folder=null,task=null,running=null;try{dynamic s=Connect();service=s;dynamic f=s.GetFolder("\\");folder=f;dynamic t=f.GetTask(TaskName(UserSid));task=t;var wait=Stopwatch.StartNew();while((int)t.State==4&&wait.ElapsedMilliseconds<6000)Thread.Sleep(100);if((int)t.State==4)throw new IOException("The previous network session is still closing. Retry in a moment.");running=t.Run(null);using(var pipe=new NamedPipeClientStream(".",BrokerName(UserSid),PipeDirection.InOut,PipeOptions.None)){pipe.Connect(10000);using(var deadline=new Timer(o=>pipe.Dispose(),null,5000,Timeout.Infinite)){uint server;if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out server)||!TrustedHelper(server))throw new IOException("Network broker identity could not be verified.");using(var writer=new BinaryWriter(pipe,Encoding.UTF8,true))using(var reader=new BinaryReader(pipe,Encoding.UTF8,true)){byte[] bytes=Encoding.ASCII.GetBytes(name);writer.Write(bytes.Length);writer.Write(bytes);writer.Write(parent);writer.Flush();if(reader.ReadInt32()!=0x454E5431)throw new IOException("Network broker rejected the connection.");}}}}finally{Release(running);Release(task);Release(folder);Release(service);}}
  public static int Broker(string sid){if(sid!=UserSid)return 2;try{using(var pipe=new NamedPipeServerStream(BrokerName(sid),PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,1024,1024,PipeAcl(sid))){var connected=pipe.WaitForConnectionAsync();if(!connected.Wait(20000))return 1;string name;int parent;using(var deadline=new Timer(o=>pipe.Dispose(),null,5000,Timeout.Infinite))using(var reader=new BinaryReader(pipe,Encoding.UTF8,true))using(var writer=new BinaryWriter(pipe,Encoding.UTF8,true)){int count=reader.ReadInt32();if(count<1||count>128)return 2;byte[] bytes=reader.ReadBytes(count);if(bytes.Length!=count)return 2;name=Encoding.ASCII.GetString(bytes);parent=reader.ReadInt32();uint client;if(!ValidPipe(name)||!GetNamedPipeClientProcessId(pipe.SafePipeHandle,out client)||client!=parent)return 2;using(var process=Process.GetProcessById(parent))if(process.SessionId!=Process.GetCurrentProcess().SessionId)return 2;writer.Write(0x454E5431);writer.Flush();}return NetworkHelper.Run(new[]{name,parent.ToString()});}}catch{return 1;}}
 }
}
