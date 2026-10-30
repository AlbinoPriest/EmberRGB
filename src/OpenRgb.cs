// SPDX-License-Identifier: GPL-2.0-or-later
// Implements the public OpenRGB SDK v2 wire format (compatible with server v6).
// Format reference: OpenRGB NetworkProtocol and RGBController serializers.
// Copyright OpenRGB contributors; see THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
namespace EmberRGB {
 public sealed class RgbMode { public string Name; public uint[] Fields; public uint[] Colours; }
 public sealed class RgbZone { public string Name; public int Start,Count; }
 public sealed class RgbDevice {
  public uint Id,Type,Active; public string Name,Vendor,Description,Version,Serial,Location,Key;
  public readonly List<RgbMode> Modes=new List<RgbMode>(); public readonly List<RgbZone> Zones=new List<RgbZone>(); public uint[] Colours;
  public string DisplayName {get{int address=Location.LastIndexOf("0x",StringComparison.Ordinal);return Name=="ENE DRAM"?"G.Skill DDR5 · "+(address>=0?Location.Substring(address):Key):Name.Replace("ASUS ROG STRIX GeForce RTX 4080 Gaming","ROG Strix RTX 4080").Replace("ASUS ROG MAXIMUS Z690 HERO","ROG Maximus Z690 Hero");}}
  public bool Allowed {get{return (Vendor=="ASUS" && Name.IndexOf("Z690 HERO",StringComparison.OrdinalIgnoreCase)>=0) || (Type==1 && (Vendor.IndexOf("G.Skill",StringComparison.OrdinalIgnoreCase)>=0 || Name.IndexOf("G.Skill",StringComparison.OrdinalIgnoreCase)>=0 || (Vendor=="ENE" && Name=="ENE DRAM" && Version=="AUDA0-E6K5-0101")));}}
 }
 public sealed class OpenRgb : IDisposable {
  TcpClient client;NetworkStream stream;public uint ServerVersion {get;private set;}
  public void Connect(){client=new TcpClient();var connect=client.ConnectAsync("127.0.0.1",6742);if(!connect.Wait(3000)){Dispose();throw new IOException("OpenRGB's local SDK is unavailable. Start its service or enable the SDK server on 127.0.0.1:6742.");}connect.GetAwaiter().GetResult();client.NoDelay=true;client.ReceiveTimeout=3000;client.SendTimeout=3000;stream=client.GetStream();Send(0,40,BitConverter.GetBytes((uint)2));ServerVersion=BitConverter.ToUInt32(Receive(0,40),0);if(ServerVersion<2)throw new IOException("OpenRGB SDK version 2 or later is required.");Send(0,50,Encoding.UTF8.GetBytes("EmberRGB\0"));}
  void Send(uint device,uint command,byte[] body){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write(Encoding.ASCII.GetBytes("ORGB"));w.Write(device);w.Write(command);w.Write((uint)body.Length);w.Write(body);var p=m.ToArray();stream.Write(p,0,p.Length);}}
  byte[] Exact(int length){byte[] b=new byte[length];int p=0;while(p<length){int n=stream.Read(b,p,length-p);if(n==0)throw new IOException("OpenRGB disconnected.");p+=n;}return b;}
  byte[] Receive(uint device,uint command){for(int i=0;i<128;i++){var h=Exact(16);if(Encoding.ASCII.GetString(h,0,4)!="ORGB")throw new IOException("Invalid OpenRGB header.");uint length=BitConverter.ToUInt32(h,12);if(length>4*1024*1024)throw new IOException("OpenRGB packet exceeds the size limit.");var b=Exact((int)length);if(BitConverter.ToUInt32(h,8)==command && BitConverter.ToUInt32(h,4)==device)return b;}throw new IOException("OpenRGB did not return the requested data.");}
  public List<RgbDevice> Discover(){Send(0,0,new byte[0]);var data=Receive(0,0);if(data.Length!=4)throw new IOException("Invalid controller count.");uint count=BitConverter.ToUInt32(data,0);if(count>128)throw new IOException("Too many OpenRGB controllers.");var devices=new List<RgbDevice>();for(uint i=0;i<count;i++)devices.Add(ReadDevice(i));return devices;}
  public RgbDevice ReadDevice(uint id){Send(id,1,BitConverter.GetBytes((uint)2));return Parse(id,Receive(id,1));}
  static string Text(BinaryReader r){int length=r.ReadUInt16();if(length<1 || length>16384 || length>r.BaseStream.Length-r.BaseStream.Position)throw new IOException("Invalid OpenRGB string.");byte[] b=r.ReadBytes(length);if(b[length-1]!=0)throw new IOException("Unterminated OpenRGB string.");return Encoding.UTF8.GetString(b,0,length-1);}
  public static RgbDevice Parse(uint id,byte[] data){using(var m=new MemoryStream(data))using(var r=new BinaryReader(m)){
   if(r.ReadUInt32()!=data.Length)throw new IOException("Invalid controller payload size.");var d=new RgbDevice {Id=id,Type=r.ReadUInt32(),Name=Text(r),Vendor=Text(r),Description=Text(r),Version=Text(r),Serial=Text(r),Location=Text(r)};
   int modes=r.ReadUInt16();if(modes>256)throw new IOException("Too many modes.");d.Active=r.ReadUInt32();for(int i=0;i<modes;i++){var mode=new RgbMode{Name=Text(r),Fields=new uint[9]};for(int j=0;j<9;j++)mode.Fields[j]=r.ReadUInt32();int colours=r.ReadUInt16();if(colours>4096)throw new IOException("Too many mode colours.");mode.Colours=new uint[colours];for(int j=0;j<colours;j++)mode.Colours[j]=r.ReadUInt32();d.Modes.Add(mode);}
   int zones=r.ReadUInt16(),offset=0;if(zones>256)throw new IOException("Too many zones.");for(int i=0;i<zones;i++){string name=Text(r);r.ReadUInt32();r.ReadUInt32();r.ReadUInt32();uint count=r.ReadUInt32();if(count>4096 || offset+count>16384)throw new IOException("Too many LEDs.");int matrix=r.ReadUInt16();if(matrix>m.Length-m.Position)throw new IOException("Invalid matrix.");r.ReadBytes(matrix);d.Zones.Add(new RgbZone{Name=name,Start=offset,Count=(int)count});offset+=(int)count;}
   int leds=r.ReadUInt16();if(leds>16384)throw new IOException("Too many LEDs.");for(int i=0;i<leds;i++){Text(r);r.ReadUInt32();}int n=r.ReadUInt16();if(n!=leds || n!=offset)throw new IOException("Inconsistent LED/zone counts.");d.Colours=new uint[n];for(int i=0;i<n;i++)d.Colours[i]=r.ReadUInt32();if(m.Position!=m.Length)throw new IOException("Unexpected controller data.");
   using(var sha=SHA256.Create())d.Key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(d.Name+"|"+d.Vendor+"|"+d.Serial+"|"+d.Location))).Replace("-","").Substring(0,24);return d;
  }}
  public static byte[] ModePacket(int index,RgbMode mode,uint colour){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write((uint)0);w.Write(index);byte[] name=Encoding.UTF8.GetBytes(mode.Name+"\0");w.Write((ushort)name.Length);w.Write(name);foreach(uint field in mode.Fields)w.Write(field);w.Write((ushort)mode.Colours.Length);foreach(uint ignored in mode.Colours)w.Write(colour);m.Position=0;w.Write((uint)m.Length);return m.ToArray();}}
  public void Apply(RgbDevice device,IEnumerable<int> zoneIds,uint colour,string effect){
   // Refresh by stable identity before every write: SDK v2 IDs can change on hotplug.
   var matches=Discover().Where(d=>d.Key==device.Key).ToArray();if(matches.Length!=1)throw new IOException("The selected device changed or disconnected. Reconnect the backend.");var current=matches[0];if(!current.Allowed)throw new IOException("This controller is not enabled for lighting writes.");
   int[] selected=zoneIds.Distinct().ToArray();if(selected.Length==0)throw new InvalidOperationException("Choose at least one zone.");foreach(int z in selected)if(z<0||z>=current.Zones.Count||z>=device.Zones.Count||current.Zones[z].Name!=device.Zones[z].Name||current.Zones[z].Count!=device.Zones[z].Count)throw new IOException("Zone layout changed. Reconnect the backend.");
   int modeIndex=current.Modes.FindIndex(x=>String.Equals(x.Name,effect,StringComparison.OrdinalIgnoreCase));if(modeIndex<0)throw new InvalidOperationException("This device does not support "+effect+".");var mode=current.Modes[modeIndex];bool all=selected.Length==current.Zones.Count(z=>z.Count>0);
   // Device-wide modes can affect every header. Require full selection when changing mode.
   if(!all && (current.Active!=(uint)modeIndex || mode.Fields[8]!=1))throw new InvalidOperationException("Select all zones on "+current.Name+" to change its hardware effect. The backend applies this mode to the whole controller.");
   var colours=(uint[])current.Colours.Clone();foreach(int z in selected)for(int i=current.Zones[z].Start;i<current.Zones[z].Start+current.Zones[z].Count;i++)colours[i]=colour;
   // Stage per-LED colours first; then select the hardware effect. No SaveMode/flash write.
   if(mode.Fields[8]==1){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write((uint)(6+colours.Length*4));w.Write((ushort)colours.Length);foreach(uint c in colours)w.Write(c);Send(current.Id,1050,m.ToArray());}}
   Send(current.Id,1101,ModePacket(modeIndex,mode,colour));
   var check=ReadDevice(current.Id);if(check.Key!=current.Key||check.Active!=(uint)modeIndex)throw new IOException("OpenRGB did not retain the requested mode.");if(mode.Fields[8]==1){foreach(int z in selected)for(int i=check.Zones[z].Start;i<check.Zones[z].Start+check.Zones[z].Count;i++)if(check.Colours[i]!=colour)throw new IOException("OpenRGB colour readback did not match.");}else if(mode.Fields[8]==2 && check.Modes[modeIndex].Colours.Any(c=>c!=colour))throw new IOException("OpenRGB mode colour readback did not match.");
  }
  public void Dispose(){if(client!=null)client.Close();stream=null;}
 }
}
