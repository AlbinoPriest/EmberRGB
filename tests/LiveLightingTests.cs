using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Threading.Tasks;
using EmberRGB;
namespace EmberRGB {
 public sealed partial class App {
  sealed class LiveFake : ILighting {
   public string Firmware{get{return "Fixture";}}public bool HardwareEffects{get{return false;}}public List<AuraZone> Zones{get;private set;}
   public readonly List<string> Writes=new List<string>();public Action OnWrite;public bool Fail;
   public LiveFake(){Zones=new List<AuraZone>{new AuraZone{Key="ram",DeviceName="RAM",Name="RAM"},new AuraZone{Key="keyboard",DeviceName="Keyboard",Name="Keyboard"}};}
   public Task DiscoverAsync(){return Task.FromResult(true);}public void Dispose(){}
   public Task ApplyAsync(IEnumerable<AuraZone> zones,byte r,byte g,byte b,int mode){if(Fail)throw new System.IO.IOException("Fixture disconnected");Writes.Add(String.Join(",",zones.Select(z=>z.Key))+":"+r+":"+g+":"+b+":"+mode);if(OnWrite!=null){var action=OnWrite;OnWrite=null;action();}return Task.FromResult(true);}
  }
  public static void VerifyLiveLighting(){
   var app=new App{settings=new Settings()};using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(xaml);app.tray=new System.Windows.Forms.NotifyIcon();
   try{
    app.ConfigureUx();app.Find<TextBox>("Hex").TextChanged+=(s,e)=>app.Preview();app.Find<Slider>("Brightness").ValueChanged+=(s,e)=>app.DraftChanged();
    var backend=new LiveFake();app.aura=backend;app.uxSync=true;app.RenderDevices(new[]{"ram"});app.uxSync=false;app.uxReady=true;app.Find<ScrollViewer>("LightingScroll").Visibility=Visibility.Visible;
    app.LoadPreset(new LightingPreset{Name="Loaded",Colour="#123456",Brightness=100,Mode=1,Zones=new List<string>{"ram"}});LiveLightingTests.Check(!app.liveLightingEdits.HasChanges,"Programmatic preset loads must not write");
    app.LightingTargetsChanged();LiveLightingTests.Check(!app.liveLightingEdits.HasChanges,"Selection must not paint devices");
    app.Find<TextBox>("Hex").Text="#FF0000";app.Find<TextBox>("Hex").Text="#00FF00";app.Find<TextBox>("Hex").Text="#0000FF";
    app.FlushLiveLighting().GetAwaiter().GetResult();LiveLightingTests.Check(backend.Writes.SequenceEqual(new[]{"ram:0:0:255:1"}),"Dragging should coalesce intermediate values and restrict writes to selected RAM");
    app.zones.Values.ToList().ForEach(c=>c.IsChecked=false);app.zones.Single(z=>z.Key.Key=="keyboard").Value.IsChecked=true;app.LightingTargetsChanged();LiveLightingTests.Check(!app.liveLightingEdits.HasChanges,"Changing selection should preserve the other device's color");
    backend.OnWrite=()=>app.Find<TextBox>("Hex").Text="#FFFFFF";app.Find<TextBox>("Hex").Text="#FF0000";app.FlushLiveLighting().GetAwaiter().GetResult();LiveLightingTests.Check(app.liveLightingEdits.HasChanges,"An edit received during a write must remain pending");app.FlushLiveLighting().GetAwaiter().GetResult();LiveLightingTests.Check(backend.Writes.Last()=="keyboard:255:255:255:1"&&!app.liveLightingTimer.IsEnabled,"Final edit must apply and leave no idle polling timer");
    LiveLightingTests.Check(app.settings.DeviceStates.Count==2&&app.settings.DeviceStates.Single(p=>p.Zones[0]=="ram").Colour=="#0000FF"&&app.settings.DeviceStates.Single(p=>p.Zones[0]=="keyboard").Colour=="#FFFFFF","Independent colors must both survive in saved state");
    app.Find<TextBox>("Hex").Text="#FF00FF";app.Find<TextBox>("Hex").Text="#";LiveLightingTests.Check(!app.liveLightingEdits.HasChanges&&!app.liveLightingTimer.IsEnabled,"Incomplete hex input must cancel the selected targets' older pending edit");LiveLightingTests.Check(!app.Find<TextBlock>("DraftHint").Text.Contains("Updating")&&app.Find<TextBlock>("StateTitle").Text=="Finish your colour","Invalid colour must not claim an update is running");
    app.Find<TextBox>("Hex").Text="#00FF00";backend.Fail=true;app.FlushLiveLighting().GetAwaiter().GetResult();LiveLightingTests.Check(app.aura==null&&!app.liveLightingEdits.HasChanges&&!app.liveLightingTimer.IsEnabled,"A disconnect must stop pending writes without retry flooding");
    app.settings.Presets.Add(new LightingPreset{Name="Unavailable",Colour="#00FF00",Brightness=100,Mode=1,Zones=new List<string>{"absent"}});app.RefreshPresets();((Button)app.Find<WrapPanel>("Presets").Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));LiveLightingTests.Check(!app.Find<TextBlock>("StateDetail").Text.Contains("Updating"),"A disconnected preset must explain recovery rather than claim a write is running");
   }finally{app.liveLightingUnsaved=false;app.liveLightingTimer.Stop();app.liveLightingSaveTimer.Stop();app.window.Close();app.tray.Dispose();}
  }
 }
}
static class LiveLightingTests {
 public static void Check(bool good,string message){if(!good)throw new Exception(message);}
 static LightingPreset Preset(string color,params string[] zones){return new LightingPreset{Name="Fixture",Colour=color,Brightness=100,Mode=1,Zones=zones.ToList()};}
 [STAThread]static int Main(){try{
  using(var adapter=new OpenRgbLighting()){var board=new RgbDevice{Type=0};var zone=new AuraZone{Key="fixture:board"};var map=(Dictionary<AuraZone,Tuple<RgbDevice,int>>)typeof(OpenRgbLighting).GetField("map",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(adapter);map.Add(zone,Tuple.Create(board,0));foreach(int mode in new[]{2,4}){bool rejected=false;try{adapter.ApplyValuesAsync(new[]{new LightingValue{Zone=zone,Mode=mode}}).GetAwaiter().GetResult();}catch(InvalidOperationException e){rejected=e.Message.Contains("Static and Off");}Check(rejected,"Batch restoration bypassed the motherboard effect allowlist");}}
  var buffer=new LiveLightingBuffer();var red=Preset("#FF0000","ram","keyboard");buffer.Enqueue(red);red.Colour="#000000";red.Zones.Clear();buffer.Enqueue(Preset("#00FF00","ram"));var edits=buffer.Take();Check(edits.Count==2&&edits[0].Colour=="#FF0000"&&edits[0].Zones.SequenceEqual(new[]{"keyboard"})&&edits[1].Colour=="#00FF00"&&edits[1].Zones.SequenceEqual(new[]{"ram"}),"Per-target coalescing must preserve snapshots and another target's final value");Check(!buffer.HasChanges,"Drain must clear pending values");buffer.Enqueue(Preset("#FF0000","ram","keyboard"));buffer.Remove(new[]{"keyboard"});Check(buffer.Take().Single().Zones.SequenceEqual(new[]{"ram"}),"Invalid input on one selection must preserve another target's queued edit");
  var memory=new Settings{Last=Preset("#FF0000","ram","keyboard")};LightingStateMemory.Remember(memory,Preset("#00FF00","ram"));Check(memory.DeviceStates.Count==2&&memory.DeviceStates.Single(p=>p.Zones[0]=="keyboard").Colour=="#FF0000","Legacy Last must seed independent device state");
  var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};App.VerifyLiveLighting();application.Shutdown();Console.WriteLine("PASS: paced per-target latest-value writes, selection/programmatic-load isolation, in-flight final edit, independent saved colors, invalid input and disconnect shutdown; no hardware, windows or user settings accessed.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
