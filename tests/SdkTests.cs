using System;
using System.IO;
using System.Text;
using EmberRGB;
class SdkTests {
 static void Check(bool b,string message){if(!b)throw new Exception(message);}
 static void Text(BinaryWriter w,string s){var b=Encoding.UTF8.GetBytes(s+"\0");w.Write((ushort)b.Length);w.Write(b);}
 static byte[] Fixture(int count){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write((uint)0);w.Write((uint)2);foreach(string s in new[]{"Test GPU","ASUS","Fixture","1.0","","I2C: test"})Text(w,s);w.Write((ushort)0);w.Write((uint)0);w.Write((ushort)1);Text(w,"Lighting");w.Write((uint)1);w.Write((uint)1);w.Write((uint)1);w.Write((uint)count);w.Write((ushort)0);w.Write((ushort)1);Text(w,"LED");w.Write((uint)0);w.Write((ushort)1);w.Write((uint)0x332211);m.Position=0;w.Write((uint)m.Length);return m.ToArray();}}
 static int Main(){try{var data=Fixture(1);var a=OpenRgb.Parse(4,data);var b=OpenRgb.Parse(99,data);Check(a.Key==b.Key,"Identity must not depend on a transient SDK index");Check(a.Colours[0]==0x332211&&a.Zones[0].Count==1,"Colour and zone parse");Check(!a.Allowed,"Unknown controllers must remain write-disabled");
  bool rejected=false;try{OpenRgb.Parse(0,Fixture(2));}catch(IOException){rejected=true;}Check(rejected,"Mismatched zone and LED counts rejected");
  for(int i=0;i<data.Length;i++){var truncated=new byte[i];Array.Copy(data,truncated,i);rejected=false;try{OpenRgb.Parse(0,truncated);}catch(IOException){rejected=true;}Check(rejected,"Truncated packet accepted at "+i);}
  var mode=new RgbMode{Name="Static",Fields=new uint[]{1,32,0,0,1,1,0,0,2},Colours=new uint[]{0}};var packet=OpenRgb.ModePacket(2,mode,0x332211);Check(BitConverter.ToUInt32(packet,0)==packet.Length&&BitConverter.ToInt32(packet,4)==2,"Mode packet length and index");Check(BitConverter.ToUInt32(packet,packet.Length-4)==0x332211,"Mode colour order");
  Console.WriteLine("PASS: transient ID independence, write allowlist, strict LED counts, every packet truncation, mode serialization.");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
