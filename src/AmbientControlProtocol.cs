// MIT License. Copyright (c) 2026 AlbinoPriest. See LICENSE.
// Local control protocol v1. Canonical source: AmbientLite repository.
using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace AmbientLite.Control {
 [DataContract] public sealed class Options {
  [DataMember] public string Mode,Colour,Monitor;
  [DataMember] public int Brightness,Smoothing,Rate,Top,Side;
  [DataMember(EmitDefaultValue=false)] public int? Warmth;
  [DataMember(EmitDefaultValue=false)] public bool? IgnoreBlackBars, HdrToneMapping;
  [DataMember] public bool Reverse,Compatibility,OffOnExit,StartInTray,StartLighting,StartWithWindows;
 }
 [DataContract] public sealed class Display {
  [DataMember] public string Id,Name;
 }
 [DataContract] public sealed class Request {
  [DataMember] public int Version=1;
  [DataMember] public string Command,ExpectedKey;
  [DataMember(EmitDefaultValue=false)] public int ExpectedProcessId;
  [DataMember] public Options Settings;
 }
 [DataContract] public sealed class Reply {
  [DataMember] public int Version=1;
  [DataMember] public bool Ok,Running,Companion,Transitioning;
  [DataMember] public int ScreenFrames,ProcessId;
  [DataMember] public string Error,AppVersion,Title,Detail,SettingsKey;
  [DataMember] public Options Settings;
  [DataMember] public Display[] Displays;
  [DataMember(EmitDefaultValue=false)] public CapturePreview Preview;
  [DataMember(EmitDefaultValue=false)] public bool CaptureCalibration;
  [DataMember(EmitDefaultValue=false)] public bool CanRefreshDisplays;
  [DataMember(EmitDefaultValue=false)] public bool GuardsProcessId;
 }
 [DataContract] public sealed class CapturePreview {
  public const int Width=96, Height=48, SourceWidth=256, SourceHeight=128;
  [DataMember] public string Pixels, Strip, Monitor;
  [DataMember] public int Left,Top,Right,Bottom,SideLeds,TopLeds;
  [DataMember(EmitDefaultValue=false)] public int DisplayWidth,DisplayHeight;
  [DataMember] public bool Reverse, Hdr;
 }
 public static class Wire {
  public const int Limit=16384;
  public static string PipeName {get{return "AmbientLite.Control.v1."+WindowsIdentity.GetCurrent().User.Value;}}
  public static byte[] Encode<T>(T value) {using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(stream,value);if(stream.Length>Limit)throw new IOException("Control message is too large.");return stream.ToArray();}}
  public static T Decode<T>(byte[] bytes) {if(bytes==null||bytes.Length==0||bytes.Length>Limit)throw new IOException("Invalid control message length.");using(var stream=new MemoryStream(bytes))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);}
  public static async Task Send<T>(Stream stream,T value,CancellationToken token) {
   byte[] bytes=Encode(value);int n=bytes.Length;byte[] length={(byte)n,(byte)(n>>8),(byte)(n>>16),(byte)(n>>24)};
   await stream.WriteAsync(length,0,4,token).ConfigureAwait(false);await stream.WriteAsync(bytes,0,n,token).ConfigureAwait(false);await stream.FlushAsync(token).ConfigureAwait(false);
  }
  static async Task<byte[]> Read(Stream stream,int size,CancellationToken token) {byte[] b=new byte[size];int at=0;while(at<size){int n=await stream.ReadAsync(b,at,size-at,token).ConfigureAwait(false);if(n==0)throw new EndOfStreamException("AmbientLite disconnected.");at+=n;}return b;}
  public static async Task<T> Receive<T>(Stream stream,CancellationToken token) {
   byte[] b=await Read(stream,4,token).ConfigureAwait(false);uint size=(uint)(b[0]|b[1]<<8|b[2]<<16|b[3]<<24);
   if(size==0||size>Limit)throw new IOException("Invalid control message length.");return Decode<T>(await Read(stream,(int)size,token).ConfigureAwait(false));
  }
  internal static Request ForTransport(Request request) {
   if(request.ExpectedProcessId==0)return request;
   // An older server ignores unknown JSON fields. A distinct command also
   // makes a replacement legacy server reject the operation without acting.
   return new Request {Command="bound/"+request.Command,ExpectedProcessId=request.ExpectedProcessId,
    ExpectedKey=request.ExpectedKey,Settings=request.Settings,Version=request.Version};
  }
  internal static string ResolveCommand(Request request,int processId) {
   string command=request.Command??"";
   if(!command.StartsWith("bound/",StringComparison.Ordinal))return command;
   if(request.ExpectedProcessId<=0||request.ExpectedProcessId!=processId)
    throw new IOException("The AmbientLite process changed. Refresh the connection.");
   return command.Substring("bound/".Length);
  }
  public static async Task<Reply> Call(Request request,int timeout=5000) {
   using(var budget=new CancellationTokenSource(timeout))
   using(var pipe=new NamedPipeClientStream(".",PipeName,PipeDirection.InOut,PipeOptions.Asynchronous))
   using(budget.Token.Register(()=>pipe.Dispose())) {
    try{await pipe.ConnectAsync(Math.Min(timeout,1000),budget.Token).ConfigureAwait(false);await Send(pipe,ForTransport(request),budget.Token).ConfigureAwait(false);var reply=await Receive<Reply>(pipe,budget.Token).ConfigureAwait(false);if(reply==null||reply.Version!=1)throw new NotSupportedException("AmbientLite control version is incompatible. Update both apps.");return reply;}
    catch(Exception e){if(budget.IsCancellationRequested)throw new TimeoutException("AmbientLite did not respond in time. Refresh before repeating a change.",e);throw;}
   }
  }
 }
}
