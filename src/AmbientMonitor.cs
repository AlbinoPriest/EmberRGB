using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using AmbientLite.Control;

namespace EmberRGB {
 internal sealed class AmbientMonitorSnapshotException:IOException {
  internal readonly Reply Current;
  internal AmbientMonitorSnapshotException(Reply current):base("The ambient engine's display list is out of date. Refreshing its hidden capture worker."){Current=current;}
 }
 [DataContract] internal sealed class AmbientMonitorPreference {
  [DataMember] public int Version=1;
  [DataMember] public string Identity,Name;
  internal static string FileName {get{return Path.Combine(Settings.Folder,"ambient-monitor.json");}}
  internal static AmbientMonitorPreference Load(){
   if(!File.Exists(FileName))return null;
   using(var stream=File.OpenRead(FileName)){if(stream.Length>8192)throw new IOException("The saved ambient monitor preference is invalid.");var value=(AmbientMonitorPreference)new DataContractJsonSerializer(typeof(AmbientMonitorPreference)).ReadObject(stream);if(value==null||value.Version!=1||String.IsNullOrWhiteSpace(value.Identity)||value.Identity.Length>1024)throw new IOException("The saved ambient monitor preference is invalid.");return value;}
  }
  internal static void Save(AmbientMonitorPreference value){
   Directory.CreateDirectory(Settings.Folder);string temporary=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{using(var stream=File.Create(temporary))new DataContractJsonSerializer(typeof(AmbientMonitorPreference)).WriteObject(stream,value);if(File.Exists(FileName))File.Replace(temporary,FileName,null);else File.Move(temporary,FileName);}finally{if(File.Exists(temporary))File.Delete(temporary);}
  }
  internal DisplayScreen Resolve(IEnumerable<DisplayScreen> screens){var matches=screens.Where(s=>String.Equals(s.Id,Identity,StringComparison.OrdinalIgnoreCase)).ToList();if(matches.Count!=1)return null;var match=matches[0];return screens.Count(s=>s.DeviceName==match.DeviceName)==1?match:null;}
 }
 public sealed partial class App {
  internal Func<AmbientMonitorPreference> ambientMonitorLoad=AmbientMonitorPreference.Load;
  internal Action<AmbientMonitorPreference> ambientMonitorSave=AmbientMonitorPreference.Save;
  internal Func<Task<List<DisplayScreen>>> ambientMonitorRead=()=>Task.Run(()=>new DisplayNative().Read());
  int ambientMonitorIntentVersion;
  async Task RememberAmbientMonitor(string device,bool explicitChoice=false){
   if(!explicitChoice&&ambientMonitorLoad()!=null)return;
   var matches=(await ambientMonitorRead()).Where(s=>String.Equals(s.DeviceName,device,StringComparison.OrdinalIgnoreCase)).ToList();
   if(matches.Count!=1||String.IsNullOrWhiteSpace(matches[0].Id))throw new IOException("Could not identify the selected physical monitor. Refresh your displays and select it again.");
   ambientMonitorSave(new AmbientMonitorPreference{Identity=matches[0].Id,Name=matches[0].Name});
  }
  async Task<Reply> AmbientMonitorCall(string command,Reply current,Options options=null){
   var request=new Request{Command=command,ExpectedKey=current.SettingsKey,Settings=options};var reply=ambientTransport==null?await Wire.Call(request):await ambientTransport(request);if(reply==null||!reply.Ok)throw new IOException(reply==null?"AmbientLite disconnected.":reply.Error);return reply;
  }
  async Task<Reply> RestoreAmbientMonitor(Reply current){
   var preference=ambientMonitorLoad();if(preference==null){await RememberAmbientMonitor(current.Settings.Monitor);return current;}
   var target=preference.Resolve(await ambientMonitorRead());
   if(target==null){
    if(current.Running)await AmbientMonitorCall("pause",current);
    throw new IOException("Your saved ambient monitor ("+preference.Name+") is unavailable. Its selection is preserved; reconnect it or choose another monitor.");
   }
   if(current.Displays==null||!current.Displays.Any(d=>String.Equals(d.Id,target.DeviceName,StringComparison.OrdinalIgnoreCase))){if(current.Running)current=await AmbientMonitorCall("pause",current);throw new AmbientMonitorSnapshotException(current);}
   if(String.Equals(target.DeviceName,current.Settings.Monitor,StringComparison.OrdinalIgnoreCase))return current;
   bool running=current.Running;int intent=ambientMonitorIntentVersion;
   if(running)current=await AmbientMonitorCall("pause",current);
   var options=Wire.Decode<Options>(Wire.Encode(current.Settings));options.Monitor=target.DeviceName;
   current=await AmbientMonitorCall("apply",current,options);
   if(running&&intent==ambientMonitorIntentVersion&&!quitting&&!exitDraining&&!ambientSuspended)current=await AmbientMonitorCall("start",current);
   ambientRecoveryLog("Ambient monitor restored by physical identity; device="+target.DeviceName);
   return current;
  }
 }
}
