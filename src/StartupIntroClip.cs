using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class StartupIntroClip : IDisposable {
 internal const string ResourceName="UltimateAI.StartupIntro.v1",PosterName="UltimateAI.StartupPoster.v1";
 internal const int MaximumMilliseconds=2625,Width=1344,Height=756,FramesPerSecond=24,FrameCount=63;
 internal const int MaximumFrameBytes=81920;
 readonly List<byte[]> frames=new List<byte[]>(FrameCount);
 Bitmap current;
 int currentIndex=-1;
 bool disposed,still;
 internal static StartupIntroClip LoadEmbedded(CancellationToken token){
  using(var stream=typeof(StartupIntroClip).Assembly.GetManifestResourceStream(ResourceName))return Load(stream,token);
 }
 internal static Bitmap Poster() {
  using(var stream=typeof(StartupIntroClip).Assembly.GetManifestResourceStream(PosterName)){
   if(stream==null||stream.Length<32||stream.Length>MaximumFrameBytes)return null;
   using(var reader=new BinaryReader(stream))return Decode(reader.ReadBytes((int)stream.Length));
  }
 }
 static bool ValidFrame(byte[] frame){return frame!=null&&frame.Length>=32&&frame[0]==255&&frame[1]==216&&frame[frame.Length-2]==255&&frame[frame.Length-1]==217;}
 static Bitmap Decode(byte[] frame) {
  if(!ValidFrame(frame))return null;
  try {
   using(var buffer=new MemoryStream(frame,false))
   using(var decoded=Image.FromStream(buffer,true,true)){
    if(decoded.Width!=Width||decoded.Height!=Height)return null;
    return new Bitmap(decoded);
   }
  } catch(Exception e) {
   if(e is ArgumentException||e is ExternalException||e is OutOfMemoryException)return null;
   throw;
  }
 }
 internal static StartupIntroClip Load(Stream stream,CancellationToken token){
  if(stream==null)return null;
  var clip=new StartupIntroClip();
  try{
   using(var reader=new BinaryReader(stream,System.Text.Encoding.UTF8,true)){
    if(reader.ReadInt32()!=0x31494155||reader.ReadInt32()!=FramesPerSecond||
       reader.ReadInt32()!=Width||reader.ReadInt32()!=Height||reader.ReadInt32()!=FrameCount)
     throw new InvalidDataException("Unexpected startup asset header.");
    for(int i=0;i<FrameCount;i++){
     token.ThrowIfCancellationRequested();
     int length=reader.ReadInt32();
     if(length<32||length>MaximumFrameBytes)throw new InvalidDataException("Unexpected frame length.");
     byte[] bytes=reader.ReadBytes(length);
     if(bytes.Length!=length||!ValidFrame(bytes))throw new InvalidDataException("Invalid startup frame.");
     clip.frames.Add(bytes);
    }
    if(stream.ReadByte()!=-1)throw new InvalidDataException("Unexpected trailing frame bytes.");
   }
   return clip;
  }catch(Exception e){
   clip.Dispose();
   if(e is IOException||e is InvalidDataException||e is ArgumentException||e is ExternalException||e is OperationCanceledException||e is OutOfMemoryException)return null;
   throw;
  }
 }
 internal Bitmap DecodedFrame(int index){return !disposed&&index>=0&&index<frames.Count?Decode(frames[index]):null;}
 internal Bitmap At(long millis){
  if(disposed)return null;
  if(still)return current;
  int index=(int)Math.Min(FrameCount-1,Math.Max(0,millis)*FramesPerSecond/1000);
  if(currentIndex==index)return current;
  var next=Decode(frames[index]);
  if(next==null)return current;
  var old=current;current=next;currentIndex=index;
  if(old!=null)old.Dispose();
  return current;
 }
 internal void KeepLast(){
  if(disposed||still)return;
  At(MaximumMilliseconds);
  frames.Clear();
  still=true;
 }
 public void Dispose(){
  if(disposed)return;
  disposed=true;frames.Clear();
  if(current!=null){current.Dispose();current=null;}
 }
}
