using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace EmberRGB {
 // A restore owns an immutable snapshot; discovery must never shrink Last.Zones.
 public sealed class LightingRestore {
  readonly HashSet<string> requested,applied=new HashSet<string>();
  readonly byte red,green,blue;readonly int mode;
  public string Error {get;private set;}
  public int Remaining {get{return requested.Except(applied).Count();}}
  public int Applied {get{return applied.Count;}}
  public LightingRestore(LightingPreset preset){
   if(preset==null||preset.Zones==null||preset.Zones.Count==0)throw new ArgumentException("No saved lighting targets.");
   requested=new HashSet<string>(preset.Zones);mode=preset.Mode;
   string hex=preset.Colour;if(hex==null||!System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$")||preset.Brightness<0||preset.Brightness>100)throw new ArgumentException("Invalid saved lighting colour.");
   double scale=preset.Brightness/100.0;red=(byte)Math.Round(Byte.Parse(hex.Substring(1,2),NumberStyles.HexNumber)*scale);green=(byte)Math.Round(Byte.Parse(hex.Substring(3,2),NumberStyles.HexNumber)*scale);blue=(byte)Math.Round(Byte.Parse(hex.Substring(5,2),NumberStyles.HexNumber)*scale);
  }
  public async Task ApplyAvailable(ILighting lighting,Func<bool> cancelled){
   Error=null;
   foreach(var group in lighting.Zones.Where(z=>requested.Contains(z.Key)&&!applied.Contains(z.Key)).GroupBy(z=>z.DeviceName)){
    if(cancelled())return;
    try{var zones=group.ToArray();await lighting.ApplyAsync(zones,red,green,blue,mode);foreach(var zone in zones)applied.Add(zone.Key);}
    catch(Exception e){Error=e.GetBaseException().Message;}
   }
  }
 }
 public sealed partial class App {
  int restoreGeneration;
  void CancelRestore(){restoreGeneration++;}
  async Task RestoreSavedLighting(){
   if(!settings.Restore||settings.Last==null||quitting)return;
   int generation=++restoreGeneration;var restore=new LightingRestore(settings.Last);
   Func<bool> cancelled=()=>generation!=restoreGeneration||quitting||!settings.Restore;
   int[] delays={0,2000,4000,8000,15000,30000,30000};
   StartupLog.Write("RGB restore requested; targets="+restore.Remaining);
   for(int attempt=0;attempt<delays.Length;attempt++){
    if(delays[attempt]>0)await Task.Delay(delays[attempt]);if(cancelled())return;
    await Connect(false,true);if(cancelled())return;
    await operation.WaitAsync();
    try{
     if(cancelled())return;
     busy=true;SelectionChanged();
     if(aura!=null)await restore.ApplyAvailable(aura,cancelled);
     StartupLog.Write("RGB restore attempt="+(attempt+1)+"; applied="+restore.Applied+"; remaining="+restore.Remaining+"; error="+(restore.Error??(aura==null?"lighting backend unavailable":"none")));
     if(cancelled())return;
     if(restore.Remaining==0){dirty=false;State("Lighting restored","Your saved colours are applied.");return;}
     State("Waiting for saved lighting devices",restore.Remaining+" saved zone(s) still unavailable. "+(restore.Error??"Retrying shortly."));
    }finally{busy=false;SelectionChanged();operation.Release();}
   }
   if(!cancelled())State("Some saved lighting could not be restored","Refresh devices when they are ready. Your saved selection is preserved.");
  }
 }
}
