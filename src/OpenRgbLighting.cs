using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
namespace EmberRGB {
 public sealed class OpenRgbLighting : ILighting,IMultiZoneLighting {
  readonly OpenRgb sdk;
  readonly Dictionary<AuraZone,Tuple<RgbDevice,int>> map=new Dictionary<AuraZone,Tuple<RgbDevice,int>>();
  public List<RgbDevice> Devices {get;private set;}
  public string Firmware {get{return "OpenRGB SDK "+sdk.ServerVersion+" · local backend";}}
  public List<AuraZone> Zones {get;private set;}
  public bool HardwareEffects {get{return true;}}
  internal bool IsConnected { get { return sdk.IsConnected; } }
  public OpenRgbLighting() : this(new OpenRgb()) { }
  internal OpenRgbLighting(OpenRgb sdk){this.sdk=sdk;Zones=new List<AuraZone>();}
  public Task DiscoverAsync(){return Task.Run(()=>{sdk.Connect();Devices=sdk.Discover();foreach(var d in Devices.Where(x=>x.Allowed))for(int i=0;i<d.Zones.Count;i++){var z=d.Zones[i];if(z.Count==0)continue;string name=z.Name=="Unknown"?"GPU lighting":z.Name=="Aura Mainboard"?"Motherboard lighting":z.Name;var zone=new AuraZone {Name=name,DeviceName=d.DisplayName,Key="openrgb:"+d.Key+":"+i,Start=z.Start,Count=z.Count,Colour=ZoneColour.FromRgbDevice(d,z)};Zones.Add(zone);map.Add(zone,Tuple.Create(d,i));}});}
  public bool Supports(IEnumerable<AuraZone> zones,string effect){var groups=zones.Where(map.ContainsKey).Select(z=>map[z].Item1).Distinct().ToArray();return groups.Length>0 && groups.All(d=>d.Type==0?effect=="Static"||effect=="Off":d.Modes.Any(m=>m.Name==effect));}
  public Task ApplyAsync(IEnumerable<AuraZone> selection,byte r,byte g,byte b,int mode){var selected=selection.ToArray();if(selected.Length==0)throw new InvalidOperationException("Choose at least one lighting zone.");foreach(var z in selected)if(!map.ContainsKey(z))throw new InvalidOperationException("The selected zone is no longer connected.");string effect=mode==0?"Off":mode==1?"Static":mode==2?"Breathing":mode==4?"Spectrum Cycle":null;if(effect==null || !Supports(selected,effect))throw new InvalidOperationException("The selected devices do not share this hardware effect.");return Task.Run(()=>{uint colour=(uint)(r|(g<<8)|(b<<16));int completed=0;try{foreach(var group in selected.GroupBy(z=>map[z].Item1)){bool board=group.Key.Type==0;var readback=sdk.Apply(group.Key,group.Select(z=>map[z].Item2),mode==0?0:colour,board?"Direct":effect);UpdateColours(group.Key,readback);completed++;}}catch(Exception e){throw new IOException("Verified "+completed+" device(s) before stopping; settings may be partial. "+e.Message,e);}});}
  public Task ApplyValuesAsync(IEnumerable<LightingValue> values){
   var edits=values.ToArray();if(edits.Length==0)throw new InvalidOperationException("Choose at least one lighting zone.");foreach(var edit in edits)if(!map.ContainsKey(edit.Zone))throw new InvalidOperationException("The selected zone is no longer connected.");
   return Task.Run(()=>{foreach(var group in edits.GroupBy(v=>map[v.Zone].Item1)){
    bool board=group.Key.Type==0,staticColours=group.All(v=>v.Mode==0||v.Mode==1);int mode=group.First().Mode;
    if(board&&!staticColours)throw new InvalidOperationException("Motherboard lighting supports Static and Off only.");
    if(!staticColours&&group.Any(v=>v.Mode!=mode))throw new InvalidOperationException("A controller cannot restore different hardware effects at the same time.");
    string effect=board&&staticColours?"Direct":staticColours&&group.Any(v=>v.Mode==1)?"Static":mode==0?"Off":mode==1?"Static":mode==2?"Breathing":mode==4?"Spectrum Cycle":null;
    if(effect==null)throw new InvalidOperationException("Unknown saved lighting effect.");
    var colours=group.ToDictionary(v=>map[v.Zone].Item2,v=>v.Mode==0?0u:(uint)(v.Red|(v.Green<<8)|(v.Blue<<16)));UpdateColours(group.Key,sdk.ApplyZones(group.Key,colours,effect));
   }});
  }
  void UpdateColours(RgbDevice device, RgbDevice readback) {
   foreach(var entry in map.Where(entry => entry.Value.Item1 == device)) {
    int index = entry.Value.Item2;
    entry.Key.Colour = index < readback.Zones.Count ? ZoneColour.FromRgbDevice(readback, readback.Zones[index]) : null;
   }
  }
  public void Dispose(){sdk.Dispose();}
 }
}
