using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

internal sealed class StartupFrameQueue : IDisposable {
 sealed class Frame : IDisposable {
  internal int Index;
  internal Bitmap Image;
  public void Dispose(){if(Image!=null){Image.Dispose();Image=null;}}
 }
 const int BufferCapacity=4;
 readonly BlockingCollection<Frame> queue=new BlockingCollection<Frame>(BufferCapacity);
 readonly CancellationTokenSource stop=new CancellationTokenSource();
 readonly Task producer;
 Frame shown,pending;
 bool disposed,frozen;
 internal int CurrentIndex {get{return shown==null?-1:shown.Index;}}
 internal int BufferedCount {get{return queue.Count+(pending==null?0:1);}}
 internal Bitmap Current {get{return shown==null?null:shown.Image;}}
 internal bool Finished {get{return producer.IsCompleted&&queue.Count==0&&pending==null;}}
 internal StartupFrameQueue() {producer=Task.Run(()=>DecodeLoop(stop.Token));}
 void DecodeLoop(CancellationToken token){
  try{
   using(var clip=StartupIntroClip.LoadEmbedded(token)){
    if(clip==null)return;
    for(int i=0;i<StartupIntroClip.FrameCount;i++){
     token.ThrowIfCancellationRequested();
     var decoded=new Frame{Index=i,Image=clip.DecodedFrame(i)};
     if(decoded.Image==null)continue;
     try{queue.Add(decoded,token);decoded=null;}finally{if(decoded!=null)decoded.Dispose();}
    }
   }
  }catch(OperationCanceledException){}
  finally{queue.CompleteAdding();}
 }
 internal bool Advance(long elapsed) {
  if(disposed||frozen)return false;
  int wanted=(int)Math.Min(StartupIntroClip.FrameCount-1,Math.Max(0,elapsed)*StartupIntroClip.FramesPerSecond/1000);
  bool changed=false;
  while(pending!=null||queue.TryTake(out pending)){
   if(pending.Index>wanted)break;
   var old=shown;shown=pending;pending=null;
   if(old!=null)old.Dispose();
   changed=true;
  }
  return changed;
 }
 internal void Freeze(){
  if(disposed||frozen)return;
  frozen=true;stop.Cancel();
  if(pending!=null){pending.Dispose();pending=null;}
  Frame extra;
  while(queue.TryTake(out extra))extra.Dispose();
 }
 public void Dispose(){
  if(disposed)return;
  Freeze();disposed=true;
  if(shown!=null){shown.Dispose();shown=null;}
  producer.ContinueWith(t=>{
   // Observe faults and release frames that raced with cancellation.
   if(t.IsFaulted){var ignored=t.Exception;}
   Frame extra;
   while(queue.TryTake(out extra))extra.Dispose();
   queue.Dispose();stop.Dispose();
  },TaskScheduler.Default);
 }
}
