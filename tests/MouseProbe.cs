using System;
using EmberRGB;
class MouseProbe {
 static int Main() {
  bool failed=false;
  try {using(var mouse=new RazerMouse())foreach(MouseQuery query in Enum.GetValues(typeof(MouseQuery))) {
   try{byte[] b=mouse.Read(query);Console.WriteLine(query+": "+BitConverter.ToString(b,0,query==MouseQuery.Stages?38:8));}catch(Exception e){failed=true;Console.WriteLine(query+": ERROR "+e.Message);}
  }return failed?1:0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
}
