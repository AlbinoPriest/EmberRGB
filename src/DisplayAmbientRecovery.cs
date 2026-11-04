using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB {
 public sealed partial class App {
  DispatcherTimer ambientDisplayRecoveryTimer;bool ambientDisplayRecovering;
  void QueueAmbientDisplayRecovery(){
   if(quitting||exitDraining||ambient==null)return;
   if(ambientDisplayRecoveryTimer==null){ambientDisplayRecoveryTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(900)};ambientDisplayRecoveryTimer.Tick+=async(s,e)=>{if(displayBusy||displayReading||displayTransaction!=null&&displayTransaction.Pending)return;ambientDisplayRecoveryTimer.Stop();await RecoverAmbientDisplay();};}
   ambientDisplayRecoveryTimer.Stop();ambientDisplayRecoveryTimer.Start();
  }
  async Task RecoverAmbientDisplay(){
   if(quitting||exitDraining||ambientDisplayRecovering||ambient==null)return;
   if(!await operation.WaitAsync(0)){QueueAmbientDisplayRecovery();return;}
   ambientDisplayRecovering=true;busy=true;CancelAmbientLive();
   try{
    var previous=await Wire.Call(new Request{Command="status"},2000);
    string executable=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AmbientLite","AmbientLite.exe"));
    if(!previous.Companion)throw new IOException("The standalone AmbientLite engine needs to be reopened after this display change.");
    if(ambientOwned==null||ambientOwned.HasExited){var candidate=Process.GetProcessById(previous.ProcessId);if(!String.Equals(Path.GetFullPath(candidate.MainModule.FileName),executable,StringComparison.OrdinalIgnoreCase)){candidate.Dispose();throw new IOException("The connected AmbientLite engine is outside this installation. Reopen it to refresh its displays.");}if(ambientOwned!=null)ambientOwned.Dispose();ambientOwned=candidate;}
    if(ambientOwned.Id!=previous.ProcessId)throw new IOException("AmbientLite changed during display recovery. Refresh its connection.");
    await Wire.Call(new Request{Command="quit"},3000);if(!await Task.Run(()=>ambientOwned.WaitForExit(6000)))throw new IOException("AmbientLite is still closing. Reconnect it after it exits.");ambientOwned.Dispose();ambientOwned=null;
    if(quitting||exitDraining)return;
    // Companion without --startup starts paused. Restore the exact runtime state
    // only after the old worker has exited and the new display list is available.
    ambientOwned=Process.Start(new ProcessStartInfo(executable,"--companion"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    Reply next=null;for(int i=0;i<15&&next==null;i++){await Task.Delay(200);try{var reply=await Wire.Call(new Request{Command="status"},1000);if(reply.ProcessId==ambientOwned.Id&&reply.Ok)next=reply;}catch(IOException){}catch(TimeoutException){}}
    if(next==null)throw new IOException("AmbientLite did not become ready after the display change.");
    next=await RestoreAmbientMonitor(next);previous.Settings.Monitor=next.Settings.Monitor;
    if(next.Displays==null||!next.Displays.Any(d=>d.Id==previous.Settings.Monitor)){RenderAmbient(next);throw new IOException("The screen used by ambient lighting is disconnected. Select a screen before resuming.");}
    var restored=await Wire.Call(new Request{Command="apply",ExpectedKey=next.SettingsKey,Settings=previous.Settings});if(!restored.Ok)throw new IOException(restored.Error);
    if(previous.Running)restored=await AmbientReady(await Wire.Call(new Request{Command="start"}));RenderAmbient(restored);
    StartupLog.Write("Ambient display recovery completed; running="+previous.Running);
   }catch(Exception error){ambient=null;Find<TextBlock>("AmbientTitle").Text="Ambient lighting needs attention";Find<Button>("AmbientConnect").Content="Reconnect AmbientLite";Find<TextBlock>("AmbientDetail").Text=error.GetBaseException().Message;StartupLog.Write("Ambient display recovery: "+error.GetBaseException().Message);}
   finally{ambientDisplayRecovering=false;busy=false;operation.Release();SelectionChanged();AmbientDraft();}
  }
  void StopAmbientDisplayRecovery(){if(ambientDisplayRecoveryTimer!=null)ambientDisplayRecoveryTimer.Stop();}
 }
}
