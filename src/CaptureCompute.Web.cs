using System;
using System.Threading;
using System.Threading.Tasks;
using UltimateAI.Benchmark;

internal sealed partial class ReferenceWindow {
 NativeVisionJob visionOwner;
 NativeVoiceOperation voiceOwner;
 bool captureExitWaiting;
 // Transitional merge contract: the text-owned adapter supplies this
 // implementation. The Studio baseline's void disposal is not a receipt.
 partial void RetireTextForCapture(ref Task<bool> verified);
 async Task<bool> RetireTextForCaptureAsync(){
  Task<bool> verified=null;RetireTextForCapture(ref verified);
  return verified!=null&&await verified;
 }
 bool WaitForCaptureExit(){
  if(visionOwner==null&&voiceOwner==null)return false;
  captureExitWaiting=true;
  CancelTrayDictation();
  if(partnerText!=null)partnerText.Cancel();
  VoiceStatus("Waiting for Windows to verify the local capture worker stopped before exiting.",false);
  return true;
 }
 void WakeAfterCapture(){
  if(closingWorkflows||IsDisposed||Disposing)return;
  if(captureExitWaiting){
   if(visionOwner==null&&voiceOwner==null){try{BeginInvoke(new Action(()=>{if(!IsDisposed&&!closingWorkflows)Close();}));}catch(InvalidOperationException){}}
   return;
  }
  DrainStudio();
 }
 void VoiceStatus(string text,bool active){if(!IsDisposed&&!closingWorkflows)Post(new {type="voiceStatus",text=text,active=active});}
 bool VoiceScopeCurrent(int stamp){
  return !IsDisposed&&!Disposing&&!closingWorkflows&&!captureExitWaiting&&!trayHidden&&
    WindowState!=System.Windows.Forms.FormWindowState.Minimized&&partnerSessionPolicy.IsCurrent(stamp);
 }
 async Task Dictate(){
  if(voiceOwner!=null){VoiceStatus("The previous Windows dictation engine has not verified teardown.",false);return;}
  var stamp=partnerSessionPolicy.Generation;
  if(!VoiceScopeCurrent(stamp)||busy||voiceActive)return;
  var cancel=new CancellationTokenSource();
  voiceActive=true;trayDictation=cancel;
  var scope=Guid.NewGuid().ToString("N");
  ComputeQueueSeam.Run run=null;NativeVoiceOperation operation=null;
  try{
   if(!await RetireTextForCaptureAsync()){
    if(!cancel.IsCancellationRequested&&VoiceScopeCurrent(stamp))VoiceStatus("Dictation is blocked until local text worker teardown can be verified.",false);
    return;
   }
   if(cancel.IsCancellationRequested||!VoiceScopeCurrent(stamp))return;
   if(busy||visionOwner!=null||voiceOwner!=null){
    VoiceStatus("Another local worker is active. Try dictation after it finishes.",false);return;
   }
   run=computeQueue.TryOpenCapture(ComputeKind.Voice);
   if(run==null){VoiceStatus("Local compute is busy, queued, or has not confirmed teardown. No microphone session was started.",false);return;}
   operation=new NativeVoiceOperation(cancel.Token,captureDir!=null,()=>partnerSessionPolicy.IsCurrent(stamp)&&computeQueue.CanPublishCapture(run));voiceOwner=operation;
   using(cancel.Token.Register(()=>{computeQueue.Stop(run);operation.Stop();})){
    VoiceStatus("Listening locally for up to 10 seconds. Select Voice again to stop.",true);
    operation.Start();
    var proof=await operation.Initial;
    if(proof==ExitProof.Unknown){
     computeQueue.FinishCapture(run,proof);
     if(VoiceScopeCurrent(stamp))VoiceStatus("Windows has not verified that dictation stopped. New local compute is blocked.",false);
     DrainStudio();
     proof=await operation.Final;
    }
    bool canPublish=!cancel.IsCancellationRequested&&VoiceScopeCurrent(stamp)&&computeQueue.CanPublishCapture(run);
    string result;
    if(!computeQueue.FinishCapture(run,proof)){
     if(VoiceScopeCurrent(stamp))VoiceStatus("Windows could not verify dictation teardown. New local compute remains blocked.",false);
     return;
    }
    voiceOwner=null;
    if(canPublish&&VoiceScopeCurrent(stamp)&&!cancel.IsCancellationRequested&&operation.TryTake(scope,scope,out result)){
     VoiceStatus("Dictation ready to review.",false);
     Post(new {type="dictation",text=result});
    }else if(VoiceScopeCurrent(stamp)){
     VoiceStatus(cancel.IsCancellationRequested?"Dictation stopped.":operation.Failed?"Offline Windows dictation was unavailable.":operation.TimedOut?"Dictation timed out.":"No clear speech detected.",false);
    }
   }
  }catch(Exception){
   if(run!=null){
    if(operation==null)computeQueue.FinishCapture(run,ExitProof.NeverStarted);
    else computeQueue.FinishCapture(run,ExitProof.Unknown);
   }
   if(VoiceScopeCurrent(stamp))VoiceStatus("Offline Windows dictation did not complete.",false);
  }finally{
   voiceActive=false;
   if(Object.ReferenceEquals(trayDictation,cancel))trayDictation=null;
   cancel.Dispose();
   if(voiceOwner==null)WakeAfterCapture();
  }
 }
 async Task RunPartnerVision(string message,PartnerScreenTarget target,int epoch,int osStamp){
  if(closingWorkflows||captureExitWaiting||trayHidden||busy||partnerText!=null||voiceActive||visionOwner!=null||
    !PartnerFrameStillUsable(target,epoch,osStamp))return;
  if(!await RetireTextForCaptureAsync()){
   if(PartnerFrameStillUsable(target,epoch,osStamp))PartnerStatus("Vision is blocked until local text worker teardown can be verified.");
   return;
  }
  if(closingWorkflows||captureExitWaiting||trayHidden||busy||partnerText!=null||voiceActive||visionOwner!=null||
    !PartnerFrameStillUsable(target,epoch,osStamp))return;
  var run=computeQueue.TryOpenCapture(ComputeKind.Vision);
  if(run==null){PartnerStatus("Local compute is busy, queued, or has not confirmed teardown. No vision model was started.");return;}
  var owner=new NativeVisionJob();visionOwner=owner;
  var frame=partnerFrame;
  using(var stop=new CancellationTokenSource())
  using(stop.Token.Register(()=>computeQueue.Stop(run))){
   partnerText=stop;
   string result=null,answer=null;
   var proof=ExitProof.Unknown;
   bool canPublish=false,released=false;
   try{
    try{
     State(true);
     PartnerStatus("Reading the most recent screen snapshot with the local vision model.");
     PublishPartnerAnswer("",false);
     // Only atomics are read by the native/background predicate; HWND checks stay on the UI.
     answer=await PartnerVision.Answer(frame,message,stop.Token,owner,
      ()=>partnerSessionPolicy.IsCurrent(osStamp)&&computeQueue.CanPublishCapture(run));
     result="Screen answer ready.";
    }catch(OperationCanceledException){result="Stopped.";}
    catch(Exception){result="The local vision model couldn't answer.";}
    proof=await owner.Retire();
    if(proof==ExitProof.Unknown){
     computeQueue.FinishCapture(run,proof);
     answer=null;
     if(PartnerFrameStillUsable(target,epoch,osStamp))PartnerStatus("Windows has not verified that the vision worker stopped. New local compute is blocked.");
     // Keep the original retained owner; never retry a new launch.
     for(int i=0;i<2&&proof==ExitProof.Unknown;i++){
      await Task.Delay(350);
      proof=await owner.Retire();
     }
    }
    canPublish=!stop.IsCancellationRequested&&computeQueue.CanPublishCapture(run)&&PartnerFrameStillUsable(target,epoch,osStamp);
   }finally{
    released=computeQueue.FinishCapture(run,proof);
    if(released)visionOwner=null;
    if(Object.ReferenceEquals(partnerText,stop))partnerText=null;
    if(!closingWorkflows&&!IsDisposed)State(false);
   }
   if(released){
    try{
     if(canPublish&&!stop.IsCancellationRequested&&PartnerFrameStillUsable(target,epoch,osStamp)){
      if(answer!=null)PublishPartnerAnswer(answer,false);
      else if(result=="The local vision model couldn't answer.")PublishPartnerAnswer(result,false);
     }
     if(PartnerFrameStillUsable(target,epoch,osStamp))PartnerStatus(canPublish?result:"Stopped.");
    }finally{if(!closingWorkflows&&!IsDisposed)WakeAfterCapture();}
   }else if(PartnerFrameStillUsable(target,epoch,osStamp)){
    PartnerStatus("Windows could not verify that all vision processes stopped. New local compute remains blocked.");
   }
  }
 }
}
