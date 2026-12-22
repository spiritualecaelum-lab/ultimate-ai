using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 readonly ModelChecksumSession checksumSession=new ModelChecksumSession();
 bool ChecksumVisible(){return !IsDisposed&&!Disposing&&!closingWorkflows&&!trayHidden&&Visible&&WindowState!=FormWindowState.Minimized&&!partnerSessionPolicy.Suspended;}
 bool ChecksumIdle(){return !busy&&!voiceActive&&!partnerLive&&partnerText==null&&!partnerFileWorking&&!chatBigPicking&&!codeFilePicking&&!docReviewRunning&&
  !studioDraining&&studioCurrent==null&&imageJob==null&&!modelReadinessBusy&&!backingUp;}
 bool CanChooseChecksum(){return ChecksumVisible()&&ChecksumIdle()&&checksumSession.Active==null;}
 bool ChecksumCurrent(ModelChecksumSession.Job job){return ChecksumVisible()&&partnerSessionPolicy.IsCurrent(job.Scope)&&checksumSession.Ready(job,partnerSessionPolicy.Generation);}
 void ChecksumStatus(string state,string message,ModelChecksumSession.Job job=null,string request=null,string digest=null){
  if(IsDisposed||Disposing||closingWorkflows)return;
  Post(new {type="modelChecksumStatus",revision=checksumSession.NextRevision(),request=job==null?request:job.Request,id=job==null?null:job.Id,
   state,available=CanChooseChecksum(),digest,message});
 }
 bool ModelChecksumDispatch(Dictionary<string,object> msg){
  string type=Field(msg,"type");
  if(type=="modelChecksumState"){
   var active=checksumSession.Active;
   // Do not replay a digest, filename, or another request's job ID.
   if(!ChecksumVisible())ChecksumStatus("inactive","Restore the app to check a model file.");
   else if(active!=null||!ChecksumIdle())ChecksumStatus("waiting",active!=null?"The previous checksum is still stopping or running.":"Waiting for the current app task to finish.");
   else ChecksumStatus("idle","Choose one local .gguf or .safetensors file.");
   return true;
  }
  if(type=="modelChecksumCancel"){checksumSession.Cancel(Field(msg,"id"));return true;}
  if(type!="modelChecksumChoose")return false;
  string request=Field(msg,"request");
  if(!ModelChecksum.Token(request))return true;
  if(checksumSession.Active!=null&&checksumSession.Active.Request==request)return true;
  if(!CanChooseChecksum()){ChecksumStatus(ChecksumVisible()?"waiting":"inactive","Finish the current task before checking a model file.",request:request);return true;}
  var job=checksumSession.Begin(request,partnerSessionPolicy.Generation);
  if(job==null){ChecksumStatus("blocked","Start a new checksum request.",request:request);return true;}
  ChecksumStatus("choosing","Choose one file in the Windows picker.",job);
  try{BeginInvoke(new Action(()=>RunChecksum(job)));}
  catch(InvalidOperationException){checksumSession.End(job,partnerSessionPolicy.Generation);ChecksumStatus("error","The Windows picker could not open.",job);}
  return true;
 }
 async void RunChecksum(ModelChecksumSession.Job job){
  string digest=null,state="cancelled",message="Checksum check cancelled.";
  EventHandler revokeIfHidden=(s,e)=>{if(!ChecksumCurrent(job))checksumSession.Cancel(job.Id);};
  VisibleChanged+=revokeIfHidden;SizeChanged+=revokeIfHidden;
  try{
   if(!ChecksumCurrent(job))return;
   using(var watch=new System.Windows.Forms.Timer{Interval=200})
   using(var picker=new OpenFileDialog{Title="Choose one local model file to verify",Filter="Model files (*.gguf;*.safetensors)|*.gguf;*.safetensors",RestoreDirectory=true,
      CheckFileExists=true,CheckPathExists=true,Multiselect=false,ValidateNames=true}){
    watch.Tick+=(s,e)=>{if(!ChecksumCurrent(job))checksumSession.Cancel(job.Id);};
    watch.Start();
    if(picker.ShowDialog(this)!=DialogResult.OK||!ChecksumCurrent(job)||!ChecksumIdle())return;
    if(!ModelChecksum.Supported(picker.FileName))throw new IOException();
    using(var file=new ApprovedLocalFile(picker.FileName,true,1,ModelChecksum.MaxBytes)){
     string ask="Compute a SHA-256 checksum for this local file?\n\n"+file.PathName+
      "\n\nSize: "+file.Length.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+
      " bytes. The entire file will be read once without changing it. It stays on this PC. A 90-second limit requests cancellation. A disk read already in progress may have to finish.";
     if(!ApprovedLocalFile.Confirm(this,"Approve one local checksum",ask,()=>ChecksumCurrent(job)&&ChecksumIdle()))return;
     if(!ChecksumCurrent(job)||!ChecksumIdle())return;
     job.ArmReadDeadline();
     var cancel=job.Token;
     ChecksumStatus("hashing","Checking the selected file on this PC.",job);
     digest=await Task.Run(()=>file.ComputeModelChecksum(cancel),cancel);
     if(!ChecksumCurrent(job))return;
    }
    state="done";message="Checksum computed locally. This alone does not verify its publisher.";
   }
  }catch(OperationCanceledException){state="cancelled";message="Checksum check stopped or timed out.";}
  catch(Exception){state="error";message="Could not read the supported local model file with the required safeguards.";}
  finally{
   VisibleChanged-=revokeIfHidden;SizeChanged-=revokeIfHidden;
   bool windowOk=ChecksumVisible()&&partnerSessionPolicy.IsCurrent(job.Scope);
   bool publish=checksumSession.End(job,partnerSessionPolicy.Generation);
   if(windowOk&&ChecksumVisible()&&partnerSessionPolicy.IsCurrent(job.Scope)){
    if(!publish){state="cancelled";message="Checksum check stopped or timed out.";}
    ChecksumStatus(state,message,job,digest:publish&&state=="done"?digest:null);
   }else{ChecksumStatus("cancelled","Checksum check stopped.",job);}
  }
 }
}
