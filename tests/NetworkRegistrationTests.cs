using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Xml;
using EmberRGB;
static class NetworkRegistrationTests {
 static void Check(bool good,string message){if(!good)throw new Exception(message);}
 static int Main(string[] args){try{
  string sid=NetworkRegistration.UserSid;var doc=new XmlDocument{XmlResolver=null};doc.LoadXml(NetworkRegistration.TaskXml(sid));var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);
  Check(doc.SelectNodes("//t:Actions/*",ns).Count==1&&doc.SelectNodes("//t:Triggers/*",ns).Count==0,"The task must have one fixed action and no boot/logon trigger");
  Check(doc.SelectSingleNode("//t:Command",ns).InnerText==NetworkRegistration.HelperPath&&!NetworkRegistration.HelperPath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),"Elevated action must not point to user-writable LocalAppData");
  Check(doc.SelectSingleNode("//t:Arguments",ns).InnerText=="--broker "+sid&&!doc.OuterXml.Contains("$(Arg"),"Task must not substitute caller-controlled arguments");
  Check(doc.SelectSingleNode("//t:LogonType",ns).InnerText=="InteractiveToken"&&doc.SelectSingleNode("//t:UserId",ns).InnerText==sid,"Use the same interactive account without stored credentials");
  var acl=new RawSecurityDescriptor(NetworkRegistration.TaskSecurity(sid));Check(acl.DiscretionaryAcl.Count==3,"Unexpected task ACL");var user=(CommonAce)acl.DiscretionaryAcl[2];Check(user.SecurityIdentifier.Value==sid&&(user.AccessMask&0x10000000)==0&&(unchecked((uint)user.AccessMask)&0xA0000000)==0xA0000000,"User should have read/run, never task modification rights");
  Check(NetworkRegistration.ValidPipe("EmberRGB.Network."+Guid.NewGuid().ToString("N")),"Valid random session name rejected");foreach(string name in new[]{null,"", "EmberRGB.Network.foo","EmberRGB.Network."+new string('a',33),"EmberRGB.Network."+new string('a',32)+"\n","../EmberRGB.Network."+new string('a',32)})Check(!NetworkRegistration.ValidPipe(name),"Unbounded/invalid broker request accepted");
  Check(!NetworkRegistration.TrustedHelper((uint)Process.GetCurrentProcess().Id),"An arbitrary process must not pass the protected helper check");
  Console.WriteLine("PASS: fixed protected task action, no triggers/substitution/password, read/run-only user ACL, bounded session names and helper identity rejection.");
  if(args.Contains("--status"))Console.WriteLine("Automatic registration ready: "+NetworkRegistration.IsReady());
  return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}

