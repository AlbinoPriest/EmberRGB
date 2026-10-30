using System;
using System.Threading;

namespace EmberRGB {
 public sealed class AppActivation : IDisposable {
  const string DefaultName=@"Local\EmberRGB.Show";
  readonly EventWaitHandle signal;readonly RegisteredWaitHandle listener;
  public AppActivation(Action show,string name=DefaultName){
   signal=new EventWaitHandle(false,EventResetMode.AutoReset,name);
   listener=ThreadPool.RegisterWaitForSingleObject(signal,(s,t)=>show(),null,Timeout.Infinite,false);
  }
  public static bool RequestShow(string name=DefaultName,int timeout=1000){
   var watch=System.Diagnostics.Stopwatch.StartNew();
   do{try{using(var handle=EventWaitHandle.OpenExisting(name)){handle.Set();return true;}}catch(WaitHandleCannotBeOpenedException){}if(watch.ElapsedMilliseconds>=timeout)return false;Thread.Sleep(25);}while(true);
  }
  public void Dispose(){listener.Unregister(null);signal.Dispose();}
 }
}
