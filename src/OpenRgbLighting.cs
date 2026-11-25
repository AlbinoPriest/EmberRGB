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
  readonly string headerFile;
  readonly Func<bool> restoreSizes;
  ArgbHeaderSizes sizes;
  internal int SavedSize(RgbDevice device, int index) { return sizes == null ? 0 : sizes.Saved(device,index); }
  internal string HeaderNote { get; private set; }

  public OpenRgbLighting() : this(new OpenRgb()) { }
  internal OpenRgbLighting(OpenRgb sdk, string headerFile = null, Func<bool> restoreSizes = null) {
   this.sdk = sdk;
   this.headerFile = headerFile;
   this.restoreSizes = restoreSizes;
   Zones = new List<AuraZone>();
  }
  public Task DiscoverAsync() {
   return Task.Run(() => {
    sdk.Connect();
    Devices = sdk.Discover();
    if (headerFile != null) ReadHeaderSizes();
    foreach (var device in Devices.Where(d => d.Allowed && Devices.Count(other => other.Key == d.Key) == 1))
     for (int index = 0; index < device.Zones.Count; index++) {
      var physical = device.Zones[index];
      if (physical.Count == 0) continue;
      var zone = new AuraZone { Name = physical.Name == "Aura Mainboard" ? "Motherboard lighting" : physical.Name,
       DeviceName = device.DisplayName, Key = "openrgb:" + device.Key + ":" + index, Start = physical.Start,
       Count = physical.Count, Colour = ZoneColour.FromRgbDevice(device, physical) };
      Zones.Add(zone);
      map.Add(zone, Tuple.Create(device,index));
     }
   });
  }
  void ReadHeaderSizes() {
   try {
    sizes = new ArgbHeaderSizes(headerFile);
    for (int d = 0; d < Devices.Count; d++) {
     var device = Devices[d];
     if (Devices.Count(other => other.Key == device.Key) != 1) continue;
     for (int i = 0; i < device.Zones.Count; i++) {
      if (!device.IsAddressableHeader(i)) continue;
      int saved = sizes.Saved(device,i);
      if (device.Zones[i].Count == 0 && saved > 0 && restoreSizes != null && restoreSizes()) {
       LightingOwnership.CheckOpenRgb();
       device = sdk.SizeEmptyHeader(device, i, saved);
       Devices[d] = device;
      }
      sizes.Remember(device,i);
     }
    }
    sizes.Save();
   } catch (Exception e) {
    HeaderNote = "Check the ARGB header sizes. " + e.GetBaseException().Message;
   }
  }

  internal List<RgbDevice> CurrentControllers() { return sdk.Discover(); }

  internal Task SizeHeader(RgbDevice device, int index, int count) {
   return Task.Run(() => {
    if (headerFile == null) throw new InvalidOperationException("Header settings are unavailable.");
    sizes = new ArgbHeaderSizes(headerFile);
    LightingOwnership.CheckOpenRgb();
    var confirmed = sdk.SizeEmptyHeader(device,index,count);
    sizes.Remember(confirmed,index);
    sizes.Save();
   });
  }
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
