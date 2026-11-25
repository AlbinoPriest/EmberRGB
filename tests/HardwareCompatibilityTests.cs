using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using EmberRGB;

class HardwareCompatibilityTests {
 static void Check(bool result, string message) { if (!result) throw new Exception(message); }

 static void Text(BinaryWriter writer, string text) {
  byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
  writer.Write((ushort)bytes.Length);
  writer.Write(bytes);
 }
 static byte[] Board(int count, string location) {
  using (var stream = new MemoryStream())
  using (var w = new BinaryWriter(stream)) {
   w.Write(0u); w.Write(0u);
   foreach (string s in new[] {"ASUS ROG MAXIMUS Z690 HERO","ASUS","Fixture","AULA3-6K75-0309","","HID: " + location}) Text(w,s);
   w.Write((ushort)0); w.Write(0u); w.Write((ushort)1);
   Text(w,"Addressable RGB Header 1");
   w.Write(1u); w.Write(0u); w.Write(500u); w.Write((uint)count); w.Write((ushort)0);
   w.Write((ushort)count);
   for (int i = 0; i < count; i++) { Text(w,"LED"); w.Write((uint)i); }
   w.Write((ushort)count);
   for (int i = 0; i < count; i++) w.Write(0u);
   stream.Position = 0; w.Write((uint)stream.Length);
   return stream.ToArray();
  }
 }

 static void HeaderIdentity(string folder) {
  var path = Path.Combine(folder,"headers.txt");
  var sizes = new ArgbHeaderSizes(path);
  var configured = OpenRgb.Parse(2,Board(17,"one"));
  var empty = OpenRgb.Parse(4,Board(0,"one"));
  var other = OpenRgb.Parse(2,Board(0,"two"));
  sizes.Remember(configured,0); sizes.Save();
  sizes = new ArgbHeaderSizes(path);
  sizes.Remember(empty,0); sizes.Save();
  Check(sizes.Saved(empty,0)==17 && sizes.Saved(other,0)==0,"Counts must survive a new server ID and zero-sized profile, and stay scoped to the controller");
  Check(OpenRgb.CanSizeHeader(configured,empty,0,17),"Known empty header");
  Check(!OpenRgb.CanSizeHeader(configured,configured,0,17),"Preserve a populated backend configuration");
  Check(!OpenRgb.CanSizeHeader(configured,other,0,17),"Reject a different physical identity");
  Check(!OpenRgb.CanSizeHeader(configured,empty,0,501) && !OpenRgb.CanSizeHeader(configured,empty,0,0),"Enforce reported header range");
  empty.Version="New firmware";
  Check(!OpenRgb.CanSizeHeader(configured,empty,0,17) && sizes.Saved(empty,0)==0,"Revalidate on changed firmware");
  empty.Version=configured.Version; empty.Zones.Add(empty.Zones[0]);
  Check(!OpenRgb.CanSizeHeader(configured,empty,0,17),"Ambiguous header name");
  configured.Vendor="G.Skill"; configured.Type=1;
  Check(!configured.Allowed,"A vendor name alone cannot authorize writes");
 }

 static void Serve(TcpListener listener, bool accept, List<uint> commands) {
  using (var client=listener.AcceptTcpClient()) {
   client.ReceiveTimeout=5000;
   using (var reader=new BinaryReader(client.GetStream()))
   using (var writer=new BinaryWriter(client.GetStream())) {
    int count=0;
    while (true) {
     byte[] magic=reader.ReadBytes(4);
     if (magic.Length==0) return;
     Check(Encoding.ASCII.GetString(magic)=="ORGB","Expected SDK frame");
     uint id=reader.ReadUInt32(),cmd=reader.ReadUInt32();
     var body=reader.ReadBytes(checked((int)reader.ReadUInt32()));
     commands.Add(cmd);
     byte[] reply;
     if (cmd==40) reply=BitConverter.GetBytes(6u);
     else if (cmd==50) continue;
     else if (cmd==0) reply=BitConverter.GetBytes(1u);
     else if (cmd==1) reply=Board(count,"one");
     else if (cmd==1000) {
      Check(id==0 && body.Length==8 && BitConverter.ToInt32(body,0)==0 &&
       BitConverter.ToInt32(body,4)==17,"Resize must target the identified zone with the exact count");
      count=accept?17:0;
      continue;
     } else throw new Exception("Unexpected SDK operation "+cmd);
     writer.Write(magic); writer.Write(id); writer.Write(cmd); writer.Write((uint)reply.Length); writer.Write(reply); writer.Flush();
    }
   }
  }
 }
 static void SizingReadback(bool accept) {
  var listener=new TcpListener(IPAddress.Loopback,0); listener.Start();
  try {
   var commands=new List<uint>();
   var server=Task.Run(()=>Serve(listener,accept,commands));
   using (var sdk=new OpenRgb(((IPEndPoint)listener.LocalEndpoint).Port)) {
    sdk.Connect();
    var expected=sdk.Discover().Single();
    try {
     var result=sdk.SizeEmptyHeader(expected,0,17);
     Check(accept && result.Zones[0].Count==17,"A nonmatching readback cannot confirm an LED count");
    } catch(IOException) { if(accept)throw; }
   }
   server.GetAwaiter().GetResult();
   Check(commands.Count(id=>id==1000)==1,"Send exactly one resize; never retry an unconfirmed write");
  } finally { listener.Stop(); }
 }

 static int Main() {
  string folder=Path.Combine(Path.GetTempPath(),"EmberRGB-Headers-"+Guid.NewGuid().ToString("N"));
  try {
   HeaderIdentity(folder); SizingReadback(true); SizingReadback(false);
   Check(LightingOwnership.Conflict(0,1)==null && LightingOwnership.Conflict(1,1)!=null &&
    LightingOwnership.Conflict(0,2)!=null,"Active vendor controller or duplicate OpenRGB instances must block writes");
   Check(LightingOwnership.MayStartService(true,0) && !LightingOwnership.MayStartService(false,0) &&
    !LightingOwnership.MayStartService(true,1),"Start only a stopped service without a desktop backend");
   using (var corrupt=new MemoryStream(new byte[]{1,2,3})) {
    bool rejected=false;
    try { HardwarePackages.Verify(HardwarePackages.PawnIo,"unused",corrupt); }
    catch(InvalidDataException) { rejected=true; }
    Check(rejected,"A damaged prerequisite must be rejected before signature checks or launch");
   }
   var noDevices=new RgbDevice[0];
   var incomplete=new[]{new RgbDevice{Name=""}};
   var keyboard=new[]{new RgbDevice{Name="GMMK Pro",Location=""}};
   Check(LightingOwnership.ViaAvailable(noDevices,false,0) && LightingOwnership.ViaAvailable(noDevices,true,1),"Standalone or explicitly unclaimed VIA");
   Check(!LightingOwnership.ViaAvailable(noDevices,false,1) && !LightingOwnership.ViaAvailable(incomplete,true,1) &&
    !LightingOwnership.ViaAvailable(keyboard,true,1),"An active SDK of unknown ownership or a listed keyboard must release VIA");
   string image=@"C:\Program Files\OpenRGB\OpenRGB.exe";
   Check(OpenRgbService.ExactCommand("\""+image+"\"",image) && !OpenRgbService.ExactCommand(image,image) &&
    !OpenRgbService.ExactCommand("\""+image+"\" --other",image) && !OpenRgbService.ExactCommand(@"D:\OpenRGB.exe",image),
    "Only the official MSI service command is accepted");
   Console.WriteLine("PASS: physical header identity, persistence, bounds, SDK resize/readback, refusal paths and ownership decisions.");
   return 0;
  } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
  finally { if(Directory.Exists(folder))Directory.Delete(folder,true); }
 }
}
