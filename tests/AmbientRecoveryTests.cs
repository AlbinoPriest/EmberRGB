using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using AmbientLite.Control;
using EmberRGB;

namespace EmberRGB {
 public sealed partial class App {
  static void RecoveryCheck(bool value,string message){if(!value)throw new Exception(message);}
  static Reply RecoveryReply(bool running,bool startup=true,string title="Your lights need a moment."){
   return new Reply{Ok=true,Companion=true,Running=running,Title=title,Detail="Isolated fixture",SettingsKey="fixture",Settings=new Options{Mode="screen",Colour="#FF5923",Monitor="fixture",Brightness=70,Rate=40,Top=41,Side=15,StartLighting=startup},Displays=new[]{new Display{Id="fixture",Name="Fixture"}}};
  }
  public static async Task VerifyAmbientRecovery(){
   var plan=new AmbientRecoveryPlan();RecoveryCheck(plan.Failed()==0,"Recovery must be opt-in");plan.SetWanted(true);foreach(int delay in new[]{2,5,10,20,40,60})RecoveryCheck(plan.Failed()==delay,"Backoff changed");RecoveryCheck(plan.Failed()==0,"Failures must stop after a finite budget");plan.Healthy();RecoveryCheck(plan.Failed()==2,"A healthy episode must reset the budget");plan.SetWanted(false);RecoveryCheck(plan.Failed()==0,"Pause must prevent retries");
   var app=new App{settings=new Settings(),ambientRecoveryLog=message=>{}};using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))app.window=(Window)XamlReader.Load(xaml);app.ConfigureUx();app.ConfigureMouse();app.ConfigureAmbient();
   var calls=new List<string>();Reply current=RecoveryReply(false);app.RenderAmbient(current);app.ambientTransport=request=>{calls.Add(request.Command);if(request.Command=="start")current=RecoveryReply(true);return Task.FromResult(current);};
   app.ambientRecovery.SetWanted(true);app.ambientAllowPausedStart=true;await app.CheckAmbientRecovery();RecoveryCheck(String.Join(",",calls)=="status,start"&&app.ambient.Running,"A stopped attached engine must be started rather than treated as connected success");RecoveryCheck(app.ambientRecovery.Failures==1,"A Start acknowledgement alone must not clear the retry budget");calls.Clear();await app.CheckAmbientRecovery();RecoveryCheck(calls.Count==1&&calls[0]=="status"&&app.ambientRecovery.Failures==0,"Healthy engine must only receive a status query");
   app.AmbientUserIntent("pause");calls.Clear();await app.CheckAmbientRecovery();RecoveryCheck(calls.Count==0&&!app.ambientRecoveryTimer.IsEnabled,"Explicit pause must cancel all automatic work");app.AmbientRecoveryEvent();RecoveryCheck(!app.ambientRecoveryTimer.IsEnabled,"Device notifications must not undo pause");
   app.ambientRecovery.SetWanted(true);current=RecoveryReply(false,true,"Taking a little pause.");await app.CheckAmbientRecovery();RecoveryCheck(!app.ambientRecovery.Wanted&&calls.Count==1,"Standalone pause must be respected");
   calls.Clear();app.ambientRecovery.SetWanted(true);app.ambientNeedsStartupChoice=true;current=RecoveryReply(false,false);await app.CheckAmbientRecovery();RecoveryCheck(!app.ambientRecovery.Wanted&&calls.Count==1,"Delayed startup attachment must honor StartLighting=false");
   app.ambientRecovery.SetWanted(true);app.ambientAllowPausedStart=true;app.ambientTransport=request=>{calls.Add(request.Command);return Task.FromResult(RecoveryReply(false));};calls.Clear();for(int i=0;i<7;i++)await app.CheckAmbientRecovery();RecoveryCheck(calls.FindAll(c=>c=="start").Count==6&&!app.ambientRecoveryTimer.IsEnabled,"Repeated immediate worker failures must stop, without an endless retry loop");
   app.ambientRecovery.SetWanted(true);app.ambientAllowPausedStart=true;calls.Clear();var status=new TaskCompletionSource<Reply>();app.ambientTransport=request=>{calls.Add(request.Command);return status.Task;};var pending=app.CheckAmbientRecovery();app.AmbientUserIntent("off");status.SetResult(RecoveryReply(false));await pending;RecoveryCheck(calls.Count==1&&!app.ambientRecoveryTimer.IsEnabled,"Off during an in-flight status must prevent a delayed Start");
   app.ambientRecovery.SetWanted(true);app.ambientTransport=request=>{calls.Add(request.Command);return Task.FromException<Reply>(new IOException("Fixture timeout"));};calls.Clear();await app.CheckAmbientRecovery();RecoveryCheck(calls.Count==1&&app.ambientRecoveryTimer.IsEnabled,"Transient pipe failure must schedule bounded recovery");app.AmbientRecoveryEvent(true);RecoveryCheck(!app.ambientRecoveryTimer.IsEnabled,"Suspend must stop recovery");app.AmbientRecoveryEvent();RecoveryCheck(app.ambientRecoveryTimer.IsEnabled,"Resume must rearm wanted lighting");
   app.StopAmbientRecovery();app.quitting=true;calls.Clear();await app.CheckAmbientRecovery();RecoveryCheck(calls.Count==0&&!app.window.IsVisible,"Exit must cancel work without showing windows");app.window.Close();
  }
 }
}
static class AmbientRecoveryTests {
 [STAThread] static int Main(){var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(application.Dispatcher));Exception failure=null;application.Dispatcher.BeginInvoke(new Action(async()=>{try{await App.VerifyAmbientRecovery();}catch(Exception e){failure=e;}finally{application.Shutdown();}}));application.Run();if(failure!=null){Console.Error.WriteLine(failure);return 1;}Console.WriteLine("PASS: failed-start recovery, delayed saved choices, finite backoff, healthy status-only checks, pause/off races, standalone pause, resume and shutdown; no hardware, visible windows or display changes.");return 0;}
}
