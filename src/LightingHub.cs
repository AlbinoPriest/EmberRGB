using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EmberRGB {
 // OpenRGB owns its controllers. VIA owns only the tested raw-HID keyboard
 // collection, independently of the normal keyboard/input collections.
 public sealed class LightingHub : ILighting,IMultiZoneLighting {
  OpenRgbLighting rgb;
  ViaKeyboard keyboard;
  readonly Dictionary<AuraZone,ILighting> owners=new Dictionary<AuraZone,ILighting>();
  public readonly List<string> Notes=new List<string>();
  public List<RgbDevice> Devices {get{return rgb==null?new List<RgbDevice>():rgb.Devices;}}
  public List<AuraZone> Zones {get;private set;}
  public bool HardwareEffects {get{return rgb!=null;}}
  public string Firmware {get{return String.Join("\r\n",new[]{rgb==null?"OpenRGB unavailable":rgb.Firmware,keyboard==null?"VIA keyboard unavailable":keyboard.Firmware});}}
  public LightingHub(){Zones=new List<AuraZone>();}
  public async Task DiscoverAsync(){
   rgb=new OpenRgbLighting();
   try{await rgb.DiscoverAsync();}catch(Exception e){rgb.Dispose();rgb=null;Notes.Add("OpenRGB: "+e.GetBaseException().Message);}
   if(rgb!=null&&rgb.Devices.Any(d=>d.Incomplete))Notes.Add("OpenRGB returned an unnamed controller with no lighting zones. Its device detection is incomplete; restart the OpenRGB lighting service, then refresh devices.");
   bool backendOwnsKeyboard=Devices.Any(d=>d.Location.IndexOf("vid_320f&pid_5044",StringComparison.OrdinalIgnoreCase)>=0);
   if(backendOwnsKeyboard)Notes.Add("Keyboard is listed by OpenRGB; its direct VIA adapter stays disconnected to avoid competing access.");
   else {
    var candidates=await Task.Run(()=>Hid.Enumerate().Where(d=>d.Vid==0x320F&&d.Pid==0x5044&&d.UsagePage==0xFF60&&d.Usage==0x61).ToArray());
    if(candidates.Length==1){
     try{keyboard=new ViaKeyboard(candidates[0]);await keyboard.DiscoverAsync();}catch(Exception e){if(keyboard!=null)keyboard.Dispose();keyboard=null;Notes.Add("Keyboard: "+e.GetBaseException().Message);}
    }else Notes.Add(candidates.Length==0?"VIA keyboard is absent or its raw interface is held by another application.":"Multiple matching VIA keyboards found; direct control is disabled until one can be identified uniquely.");
   }
   if(keyboard!=null)foreach(var z in keyboard.Zones){Zones.Add(z);owners.Add(z,keyboard);}
   if(rgb!=null)foreach(var z in rgb.Zones){Zones.Add(z);owners.Add(z,rgb);}
   if(Zones.Count==0)throw new IOException("No supported lighting is available. "+String.Join(" ",Notes));
  }
  public bool Supports(IEnumerable<AuraZone> selection,string effect){
   var zones=selection.ToArray();if(zones.Length==0||zones.Any(z=>!owners.ContainsKey(z)))return false;
   return zones.GroupBy(z=>owners[z]).All(group=>group.Key==keyboard?(effect=="Static"||effect=="Off"):rgb.Supports(group,effect));
  }
  public async Task ApplyAsync(IEnumerable<AuraZone> selection,byte r,byte g,byte b,int mode){
   var zones=selection.ToArray();string effect=mode==0?"Off":mode==1?"Static":mode==2?"Breathing":mode==4?"Spectrum Cycle":null;
   if(effect==null||!Supports(zones,effect))throw new InvalidOperationException("Choose lighting zones that support this effect. Keyboard lighting currently supports Static and Off.");
   try{foreach(var group in zones.GroupBy(z=>owners[z]))await group.Key.ApplyAsync(group,r,g,b,mode);}
   catch(Exception e){throw new IOException("Lighting update stopped; some selected devices may already have changed. "+e.Message,e);}
  }
  public async Task ApplyValuesAsync(IEnumerable<LightingValue> values){
   var edits=values.ToArray();foreach(var value in edits)if(!owners.ContainsKey(value.Zone))throw new InvalidOperationException("A saved zone is no longer connected.");
   foreach(var owner in edits.GroupBy(v=>owners[v.Zone])){var batch=owner.Key as IMultiZoneLighting;if(batch!=null)await batch.ApplyValuesAsync(owner);else foreach(var group in owner.GroupBy(v=>v.Red+":"+v.Green+":"+v.Blue+":"+v.Mode)){var first=group.First();await owner.Key.ApplyAsync(group.Select(v=>v.Zone),first.Red,first.Green,first.Blue,first.Mode);}}
  }
  public void Dispose(){if(keyboard!=null)keyboard.Dispose();if(rgb!=null)rgb.Dispose();}
 }
}
