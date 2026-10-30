using System;
using System.Threading;
using EmberRGB;
class ActivationTests {
 static int Main(){try{
  string name=@"Local\EmberRGB.ActivationTest."+Guid.NewGuid().ToString("N");
  using(var notified=new ManualResetEvent(false))using(var activation=new AppActivation(()=>notified.Set(),name)){
   if(!AppActivation.RequestShow(name,0)||!notified.WaitOne(2000))throw new Exception("A second launch did not signal the existing instance.");
   notified.Reset();if(!AppActivation.RequestShow(name,0)||!notified.WaitOne(2000))throw new Exception("Repeated activation was lost.");
  }
  if(AppActivation.RequestShow(name,0))throw new Exception("Disposed activation endpoint remained available.");
  Console.WriteLine("PASS: repeated launch activation and endpoint cleanup, using isolated test events; no app windows shown.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
