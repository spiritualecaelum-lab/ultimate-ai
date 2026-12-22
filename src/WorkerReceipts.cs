using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UltimateAI.Benchmark {
 internal sealed class VisionOwnership {
  readonly Func<Task> requestStop;
  readonly Func<bool> rootSignaled, groupEmpty;
  readonly Action closeOwnedHandles;
  readonly SemaphoreSlim teardown=new SemaphoreSlim(1,1);
  bool released, closeUncertain;

  // Provider pins the exact native process and job handles. Its deadline is
  // bounded and independent of user/request cancellation.
  internal VisionOwnership(Func<Task> requestStop,Func<bool> rootSignaled,Func<bool> groupEmpty,Action closeOwnedHandles){
   if(requestStop==null||rootSignaled==null||groupEmpty==null||closeOwnedHandles==null)throw new ArgumentNullException();
   this.requestStop=requestStop;this.rootSignaled=rootSignaled;this.groupEmpty=groupEmpty;this.closeOwnedHandles=closeOwnedHandles;
  }
  internal async Task<bool> TryRetireAsync(){
   await teardown.WaitAsync().ConfigureAwait(false);
   try {
    if(released)return true;
    if(closeUncertain)return false;
    try {
     await requestStop().ConfigureAwait(false);
     if(!rootSignaled()||!groupEmpty())return false;
     closeUncertain=true; // Never re-run a partially completed handle close.
     closeOwnedHandles();released=true;closeUncertain=false;return true;
    } catch (IOException){return false;}
      catch (InvalidOperationException){return false;}
      catch (System.ComponentModel.Win32Exception){return false;}
      catch (TimeoutException){return false;}
   } finally {teardown.Release();}
  }
 }

 internal sealed class VoiceSignals {
  readonly object sync=new object();
  readonly TaskCompletionSource<bool> terminal=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
  string transcript;
  bool cancelled, closed, completed, faulted, disposing, disposeUncertain;
  internal Task Terminal {get{return terminal.Task;}}
  internal void Recognized(string text){
   lock(sync){
    if(!closed&&!cancelled&&!completed&&!faulted&&transcript==null&&!String.IsNullOrWhiteSpace(text))transcript=text;
   }
  }
  internal void Completed(bool cancelledByEngine,bool hasError){
   lock(sync){
    if(completed||closed)return;
    completed=true;faulted=hasError;cancelled|=cancelledByEngine;
    if(cancelled||faulted)transcript=null;
   }
   terminal.TrySetResult(true);
  }
  // Returns whether the adapter should request native cancellation once. Always
  // suppress any output not yet published, even if recognition just completed.
  internal bool Stop(){
   lock(sync){
    bool request=!cancelled&&!completed&&!closed;
    cancelled=true;transcript=null;return request;
   }
  }
  internal bool TryDispose(Action detachAndDispose){
   if(detachAndDispose==null)throw new ArgumentNullException("detachAndDispose");
   lock(sync){
    if(closed)return true;
    if(!completed||disposing||disposeUncertain)return false;
    disposing=true;
   }
   try{detachAndDispose();lock(sync){closed=true;return true;}}
   catch(InvalidOperationException){return false;}
   catch(IOException){return false;}
   catch(System.ComponentModel.Win32Exception){return false;}
   finally{lock(sync){disposing=false;disposeUncertain=!closed;}}
  }
  internal bool TryTake(string currentResultScope,string originalResultScope,out string result){
   lock(sync){
    result=null;
    if(String.IsNullOrEmpty(originalResultScope)||!String.Equals(currentResultScope,originalResultScope,StringComparison.Ordinal)){cancelled=true;transcript=null;return false;}
    if(!closed||cancelled||faulted||transcript==null)return false;
    result=transcript;transcript=null;return true;
   }
  }
 }
}
