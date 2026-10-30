using System;
using System.IO;
using EmberRGB;
class MouseTests {
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 static void Reject(Action action,string message){try{action();}catch(ArgumentException){return;}catch(IOException){return;}throw new Exception(message);}
 static byte[] Reply(byte[] request){var b=(byte[])request.Clone();b[1]=2;return b;}
 static int Main(){try{
  var dpi=RazerProtocol.Dpi(800,1600);Check(dpi.Length==91&&dpi[0]==0&&dpi[2]==0x1F&&dpi[6]==7&&dpi[7]==4&&dpi[8]==5&&dpi[9]==1&&dpi[10]==3&&dpi[11]==32&&dpi[12]==6&&dpi[13]==64,"Windows report prefix, storage, transaction and big-endian DPI");
  Reject(()=>RazerProtocol.Dpi(99,800),"Low DPI rejected");Reject(()=>RazerProtocol.Dpi(800,35001),"High DPI rejected");
  Reject(()=>RazerProtocol.Polling(250,0),"Unexposed rate rejected");Reject(()=>RazerProtocol.Polling(2000,2),"Unknown storage rejected");
  Reject(()=>RazerProtocol.Idle(59),"Short idle rejected");Reject(()=>RazerProtocol.Idle(901),"Long idle rejected");
  foreach(int hz in RazerProtocol.PollingRates){var p=RazerProtocol.Polling(hz,1);Check(p[7]==0&&p[8]==0x40&&p[9]==1&&p[10]==8000/hz,"Extended wireless polling divisor");}
  foreach(MouseQuery q in Enum.GetValues(typeof(MouseQuery))){var p=RazerProtocol.Query(q);Check((p[8]&0x80)!=0,"Query is read-only");var reply=Reply(p);RazerProtocol.Response(p,reply);
   for(int i=0;i<91;i++){var shortReply=new byte[i];Array.Copy(reply,shortReply,i);Reject(()=>RazerProtocol.Response(p,shortReply),"Every truncation rejected");}
   foreach(int offset in new[]{0,2,3,4,5,6,7,8,89,90}){var wrong=(byte[])reply.Clone();wrong[offset]^=1;Reject(()=>RazerProtocol.Response(p,wrong),"Wrong identity/framing/checksum rejected");}
   foreach(byte status in new byte[]{0,1,3,4,5}){var wrong=(byte[])reply.Clone();wrong[1]=status;Reject(()=>RazerProtocol.Response(p,wrong),"Unconfirmed command rejected");}
  }
  var poll=RazerProtocol.Query(MouseQuery.Polling);var pollReply=Reply(poll);pollReply[10]=4;pollReply[89]=RazerProtocol.Checksum(pollReply);Check(RazerProtocol.Response(poll,pollReply)[1]==4,"Fixed polling argument area beyond declared byte retained");
  Console.WriteLine("PASS: Razer HID framing, query/write allowlist, DPI/idle bounds, wireless polling divisors, all response truncations, checksum/status/identity checks.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
