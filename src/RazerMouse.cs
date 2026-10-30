// SPDX-License-Identifier: GPL-2.0-or-later
// Protocol adapted from OpenRazer razercommon/razerchromacommon/razermouse_driver.
// Copyright (c) 2015 Tim Theede, Terri Cain and OpenRazer contributors.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB {
 public enum MouseQuery { Firmware, Battery, Charging, Dpi, Stages, Polling, Idle, LowBattery }
 public static class RazerProtocol {
  public static byte[] Query(MouseQuery query) {
   switch(query) {
    case MouseQuery.Firmware:return Report(0,0x81,2);
    case MouseQuery.Battery:return Report(7,0x80,2);
    case MouseQuery.Charging:return Report(7,0x84,2);
    case MouseQuery.Dpi:return Report(4,0x85,7,1);
    case MouseQuery.Stages:return Report(4,0x86,38,1);
    case MouseQuery.Polling:return Report(0,0xC0,1);
    case MouseQuery.Idle:return Report(7,0x83,2);
    case MouseQuery.LowBattery:return Report(7,0x81,1);
    default:throw new ArgumentOutOfRangeException("query");
   }
  }
  static byte[] Report(byte cls,byte cmd,byte size,params byte[] args) {
   var b=new byte[91];b[2]=0x1F;b[6]=size;b[7]=cls;b[8]=cmd;
   Array.Copy(args,0,b,9,args.Length);b[89]=Checksum(b);return b;
  }
  public static byte[] Dpi(int x,int y) {
   if(x<100||x>35000||y<100||y>35000)throw new ArgumentOutOfRangeException("dpi","DPI must be between 100 and 35000.");
   return Report(4,5,7,1,(byte)(x>>8),(byte)x,(byte)(y>>8),(byte)y,0,0);
  }
  public static readonly int[] PollingRates={125,500,1000,2000,4000,8000};
  public static byte[] Polling(int rate,int storage) {
   if(!PollingRates.Contains(rate)||storage<0||storage>1)throw new ArgumentOutOfRangeException("rate");
   return Report(0,0x40,2,(byte)storage,(byte)(8000/rate));
  }
  public static byte[] Idle(int seconds) {
   if(seconds<60||seconds>900)throw new ArgumentOutOfRangeException("seconds");
   return Report(7,3,2,(byte)(seconds>>8),(byte)seconds);
  }
  public static byte Checksum(byte[] b) {byte crc=0;for(int i=3;i<89;i++)crc^=b[i];return crc;}
  public static byte[] Response(byte[] request,byte[] reply) {
   if(request==null||request.Length!=91||reply==null||reply.Length!=91||reply[0]!=0||reply[2]!=request[2]||reply[3]!=0||reply[4]!=0||reply[5]!=0||reply[6]>80||reply[7]!=request[7]||reply[8]!=request[8]||reply[90]!=0||reply[89]!=Checksum(reply))throw new IOException("Mouse returned an invalid or unrelated feature report.");
   if(reply[1]!=2)throw new IOException("Mouse command was not confirmed (status "+reply[1]+"). Move the mouse to wake it, close Synapse, then refresh.");
   if(reply[6]!=request[6])throw new IOException("Mouse response payload size did not match the request.");
   // The extended polling query declares one byte but its divisor is argument 1
   // in OpenRazer and in the device's fixed 80-byte argument area.
   return reply.Skip(9).Take(80).ToArray();
  }
  public static int U16(byte[] b,int offset) {return (b[offset]<<8)|b[offset+1];}
 }
 public sealed class MouseState {
  public int DpiX,DpiY,Polling,IdleSeconds,BatteryRaw,LowBatteryRaw,ActiveStage;
  public bool Charging;
  public string Firmware;
  public int[] StageX,StageY;
  public int BatteryPercent {get{return (int)Math.Round(BatteryRaw*100.0/255);}}
 }
 public sealed class RazerMouse : IDisposable {
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
  [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_SetFeature(SafeFileHandle file,byte[] data,int length);
  [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_GetFeature(SafeFileHandle file,byte[] data,int length);
  readonly SafeFileHandle handle;
  // Windows owns the input collection. Zero desired access permits feature reports
  // without opening an input stream, replacing a driver or intercepting input.
  public RazerMouse() {
   foreach(string name in new[]{"RazerSynapse","RazerAppEngine","Razer Synapse","RzEngineMon"})if(Process.GetProcessesByName(name).Length>0)throw new IOException("Close Razer Synapse before using mouse settings, then refresh. EmberRGB does not stop or uninstall Razer services.");
   var devices=Hid.Enumerate().Where(d=>d.Vid==0x1532&&d.Pid==0x00C1&&d.FeatureLength==91&&d.Path.IndexOf("&mi_00#",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
   if(devices.Length!=1)throw new IOException(devices.Length==0?"Connect the Viper V3 Pro wireless receiver and move the mouse to wake it.":"Multiple receivers found; connect one Viper V3 Pro receiver.");
   handle=CreateFile(devices[0].Path,0,3,IntPtr.Zero,3,0,IntPtr.Zero);
   if(handle.IsInvalid){int error=Marshal.GetLastWin32Error();handle.Dispose();throw new Win32Exception(error,"Windows could not open the mouse settings interface.");}
  }
  public byte[] Read(MouseQuery query) {return Exchange(RazerProtocol.Query(query));}
  public MouseState ReadState() {
   var state=new MouseState();var fw=Read(MouseQuery.Firmware);state.Firmware=fw[0]+"."+fw[1];
   state.BatteryRaw=Read(MouseQuery.Battery)[1];state.Charging=Read(MouseQuery.Charging)[1]==1;
   var dpi=Read(MouseQuery.Dpi);state.DpiX=RazerProtocol.U16(dpi,1);state.DpiY=RazerProtocol.U16(dpi,3);
   var poll=Read(MouseQuery.Polling);if(poll[1]==0||!RazerProtocol.PollingRates.Contains(8000/poll[1])||8000%poll[1]!=0)throw new IOException("Unknown wireless polling-rate response.");
   state.Polling=8000/poll[1];state.IdleSeconds=RazerProtocol.U16(Read(MouseQuery.Idle),0);state.LowBatteryRaw=Read(MouseQuery.LowBattery)[0];
   var stages=Read(MouseQuery.Stages);int count=stages[2];if(count<1||count>5||stages[1]<1||stages[1]>count)throw new IOException("Unknown DPI stage layout.");
   state.ActiveStage=stages[1];state.StageX=new int[count];state.StageY=new int[count];
   for(int i=0;i<count;i++){if(stages[3+i*7]!=i+1)throw new IOException("Unexpected DPI stage numbering.");state.StageX[i]=RazerProtocol.U16(stages,4+i*7);state.StageY[i]=RazerProtocol.U16(stages,6+i*7);}
   return state;
  }
  public void SetDpi(int x,int y) {Exchange(RazerProtocol.Dpi(x,y));var b=Read(MouseQuery.Dpi);if(RazerProtocol.U16(b,1)!=x||RazerProtocol.U16(b,3)!=y)throw new IOException("DPI readback did not match. Refresh to check the current mouse settings.");}
  public void SetPolling(int hz) {
   Exchange(RazerProtocol.Polling(hz,0));Exchange(RazerProtocol.Polling(hz,1));
   if(Read(MouseQuery.Polling)[1]!=8000/hz)throw new IOException("Polling-rate readback did not match. Refresh to check the current mouse settings.");
  }
  public void SetIdle(int seconds) {Exchange(RazerProtocol.Idle(seconds));if(RazerProtocol.U16(Read(MouseQuery.Idle),0)!=seconds)throw new IOException("Sleep-time readback did not match. Refresh to check the current mouse settings.");}
  byte[] Exchange(byte[] report) {
   using(var ownership=new Mutex(false,"Local\\EmberRGB.ViperV3Pro.Settings")) {
    bool acquired=false;
    try {try{acquired=ownership.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
     if(!acquired)throw new IOException("Another EmberRGB mouse command is in progress.");
     if(!HidD_SetFeature(handle,report,report.Length))throw new Win32Exception(Marshal.GetLastWin32Error(),"Mouse feature request failed.");
     Thread.Sleep(60);
     var reply=new byte[91];
     if(!HidD_GetFeature(handle,reply,reply.Length))throw new Win32Exception(Marshal.GetLastWin32Error(),"Mouse feature response failed.");
     return RazerProtocol.Response(report,reply);
    }finally{if(acquired)ownership.ReleaseMutex();}
   }
  }
  public void Dispose(){handle.Dispose();}
 }
}
