using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal sealed partial class ReferenceWindow {
 bool gamingMode;
 readonly Timer idleModelTimer=new Timer();
 bool gpuPolling, closingWorkflows, clearWaitingPrompt, textModeChanging;
 StudioJob gpuReleaseJob;
 string chatStopId;
 System.Threading.CancellationTokenSource chatStopToken;
 string WorkflowFlag {get{return Path.Combine(ChatProgram.Root,"workflow-gaming.flag");}}
 void InitWorkflowResources(){
  try{gamingMode=File.Exists(WorkflowFlag)&&File.ReadAllText(WorkflowFlag)=="1";}catch{}
  model=new Model(desktop,gamingMode,computeQueue,()=>studioPaused);
  idleModelTimer.Interval=90000;
  idleModelTimer.Tick+=async(s,e)=>{
   idleModelTimer.Stop();if(busy||closingWorkflows||!model.WorkerReserved)return;
   bool stopped=await UnloadTextWorker();
   if(!IsDisposed&&!closingWorkflows){
    WorkflowResourceStatus(stopped?"ready":"blocked",stopped?"Idle chat model unloaded. It reloads on your next message.":"Windows could not verify text-worker exit. Local compute remains reserved.");
    if(stopped)DrainStudio();
   }
  };
 }
 void WorkflowIdle(){
  idleModelTimer.Stop();
  if(!busy&&!closingWorkflows){
   if(studioJobs.Count>0&&!studioPaused&&!studioBlocked){DrainStudio();return;}
   if(model.WorkerReserved){idleModelTimer.Interval=gamingMode?20000:90000;idleModelTimer.Start();}
  }
 }
 internal async Task<bool> UnloadTextWorker(){
  idleModelTimer.Stop();
  if(busy||closingWorkflows||textModeChanging)return false;
  return await model.RetireAsync();
 }
 partial void RetireTextForCapture(ref Task<bool> verified){verified=UnloadTextWorker();}
 async Task<bool> SwitchTextMode(bool nextDesktop){
  if(busy||closingWorkflows||textModeChanging||studioDraining||studioJobs.Count>0){
   WorkflowResourceStatus("blocked","Finish the current task before changing the text model.");return false;
  }
  textModeChanging=true;idleModelTimer.Stop();
  try{
   if(!await model.RetireAsync(true)){
    if(!IsDisposed&&!closingWorkflows)WorkflowResourceStatus("blocked","Windows could not verify text-worker exit. The text model was not switched.");
    return false;
   }
   if(IsDisposed||closingWorkflows)return false;
   model.Dispose();desktop=nextDesktop;model=new Model(desktop,gamingMode,computeQueue,()=>studioPaused);return true;
  }finally{textModeChanging=false;if(!IsDisposed&&!closingWorkflows)WorkflowIdle();}
 }
 void ResourceState(){Post(new {type="workflowPrefs",gaming=gamingMode});}
 async Task SetGamingMode(bool value){
  if(gamingMode==value){ResourceState();return;}
  if(busy||closingWorkflows||textModeChanging||studioDraining||studioCurrent!=null||studioJobs.Count>0){ResourceState();WorkflowResourceStatus("blocked","Finish or remove the current and waiting jobs before changing Gaming mode.");return;}
  textModeChanging=true;idleModelTimer.Stop();
  try{
   if(!await model.RetireAsync(true)){
    if(!IsDisposed&&!closingWorkflows){ResourceState();WorkflowResourceStatus("blocked","Windows could not verify text-worker exit. Gaming mode was not changed.");}
    return;
   }
   if(IsDisposed||closingWorkflows)return;
   try{Directory.CreateDirectory(ChatProgram.Root);File.WriteAllText(WorkflowFlag,value?"1":"0");gamingMode=value;}
   catch(IOException){WorkflowResourceStatus("blocked","Could not save the Gaming mode setting.");}
   catch(UnauthorizedAccessException){WorkflowResourceStatus("blocked","Could not save the Gaming mode setting.");}
   model.Dispose();model=new Model(desktop,gamingMode,computeQueue,()=>studioPaused);ResourceState();
   if(gamingMode==value)WorkflowResourceStatus("ready",value?"Gaming mode enabled. New image jobs use a 6 GiB engine budget.":"Standard limits restored for new jobs.");
  }finally{textModeChanging=false;if(!IsDisposed&&!closingWorkflows)WorkflowIdle();}
 }
 void ChatStopState(){Post(new {type="chatStopState",id=chatStopId,canStop=chatStopToken!=null&&!chatStopToken.IsCancellationRequested});}
 void StartChatStop(System.Threading.CancellationTokenSource current){
  chatStopToken=current;chatStopId=Guid.NewGuid().ToString("N");ChatStopState();
 }
 void EndChatStop(System.Threading.CancellationTokenSource current){
  if(!Object.ReferenceEquals(chatStopToken,current))return;
  chatStopToken=null;chatStopId=null;ChatStopState();
 }
 void StopChatRequest(string id){
  if(closingWorkflows||chatStopToken==null||String.IsNullOrEmpty(id)||id!=chatStopId||chatStopToken.IsCancellationRequested)return;
  chatStopToken.Cancel();ChatStopState();
 }
 void WorkflowResourceStatus(string phase,string text){Post(new {type="workflowResourceStatus",phase=phase,text=text});}
 const string GpuScope="Chat, code review, Partner and other apps are unchanged. No system-wide GPU memory claim is made.";
 void FreeWorkflowGpu(){
  if(closingWorkflows)return;
  studioPaused=true; // Pause before a cancelled worker can give up its slot.
  var current=studioCurrent;
  if(studioBlocked){StudioState();WorkflowResourceStatus("blocked",studioBlockedReason+" "+GpuScope);return;}
  if(current==null){StudioState();WorkflowResourceStatus("paused","No Studio render was running. The queue is paused; waiting jobs are kept. "+GpuScope);return;}
  if(Object.ReferenceEquals(gpuReleaseJob,current))return;
  gpuReleaseJob=current;
  WorkflowResourceStatus("stopping","Stopping "+StudioKindLabel(current)+". Waiting for Windows to confirm the render worker exited. Waiting jobs are kept. "+GpuScope);
  CancelActiveStudio(current.Id);
  NoteSlowGpuRelease(current);
 }
 async void NoteSlowGpuRelease(StudioJob job){
  await Task.Delay(TimeSpan.FromSeconds(8));
  if(!closingWorkflows&&!IsDisposed&&Object.ReferenceEquals(gpuReleaseJob,job))
   WorkflowResourceStatus("stopping","Windows has not confirmed the "+StudioKindLabel(job)+" worker exited yet. The queue remains paused; waiting jobs are kept.");
 }
 void CompleteWorkflowGpuRelease(StudioJob job){
  if(!Object.ReferenceEquals(gpuReleaseJob,job))return;
  gpuReleaseJob=null;
  if(closingWorkflows)return;
  if(studioBlocked)WorkflowResourceStatus("blocked",studioBlockedReason+" "+GpuScope);
  else WorkflowResourceStatus("paused","The "+StudioKindLabel(job)+" render stopped. No Studio worker remains. The queue is paused; waiting jobs are kept. "+GpuScope);
 }
 void ResumeWorkflowStudio(){
  if(closingWorkflows)return;
  if(studioBlocked){WorkflowResourceStatus("blocked",studioBlockedReason);return;}
  if(!studioPaused)return;
  if(studioCurrent!=null){WorkflowResourceStatus("stopping","Wait for Windows to confirm the current worker exited before resuming.");return;}
  studioPaused=false;StudioState();WorkflowResourceStatus("ready","Studio queue resumed.");DrainStudio();
 }
 bool WaitingSnapshotCurrent(StudioJob[] snapshot){
  return !IsDisposed&&!Disposing&&!closingWorkflows&&!trayHidden&&studioPaused&&snapshot.SequenceEqual(studioJobs);
 }
 void ScheduleClearWaiting(){
  if(clearWaitingPrompt||closingWorkflows)return;
  if(!studioPaused||trayHidden){WorkflowResourceStatus("blocked","Open Settings and pause the Studio queue before clearing waiting jobs.");return;}
  var snapshot=studioJobs.ToArray();
  if(snapshot.Length==0){WorkflowResourceStatus("paused","No waiting jobs to clear.");return;}
  clearWaitingPrompt=true;
  try{BeginInvoke(new Action(()=>ConfirmClearWaiting(snapshot)));}
  catch(InvalidOperationException){clearWaitingPrompt=false;WorkflowResourceStatus("blocked","Could not open confirmation. No waiting jobs were cleared.");}
 }
 void ConfirmClearWaiting(StudioJob[] snapshot){
  try{
   string summary="Remove "+snapshot.Length+" waiting Studio job(s)?\n\n"+String.Join("\n",snapshot.Select((j,i)=>(i+1)+". "+StudioKindLabel(j)))+"\n\nThe active render and any saved files will not be changed by this action.";
   if(!ApprovedLocalFile.Confirm(this,"Clear waiting Studio jobs",summary,()=>WaitingSnapshotCurrent(snapshot))||!WaitingSnapshotCurrent(snapshot)){
    if(!closingWorkflows&&!IsDisposed)WorkflowResourceStatus("paused","Clear canceled or the queue changed. No waiting jobs were cleared by this action.");
    return;
   }
   foreach(var job in snapshot)RemoveWaitingStudio(job.Id);
   WorkflowResourceStatus("paused","Cleared "+snapshot.Length+" waiting Studio job(s). The queue is still paused.");
  }catch(InvalidOperationException){if(!closingWorkflows&&!IsDisposed)WorkflowResourceStatus("blocked","The confirmation could not be completed.");}
  finally{clearWaitingPrompt=false;}
 }
 async Task ReadResourceUsage(){
  if(gpuPolling)return;gpuPolling=true;
  try{
   var gpu=await Task.Run(()=>ReadGpu());
   var ram=new MemStatus();ram.len=(uint)Marshal.SizeOf(typeof(MemStatus));
   bool read=GlobalMemoryStatusEx(ref ram);
   if(!closingWorkflows)Post(new {type="workflowUsage",gpu=gpu,ram=read?String.Format(CultureInfo.InvariantCulture,"{0:0.0} / {1:0.0} GiB",(ram.total-ram.free)/1073741824.0,ram.total/1073741824.0):"Unavailable",rendering=(studioCurrent!=null),chat=chatStopToken!=null});
  }finally{gpuPolling=false;}
 }
 static string ReadGpu(){
  try{
   var exe=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
   if(!File.Exists(exe))return "Unavailable";
   using(var p=Process.Start(new ProcessStartInfo(exe,"--query-gpu=memory.used,memory.total --format=csv,noheader,nounits"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
    if(!p.WaitForExit(1800)){try{p.Kill();}catch{}return "Unavailable";}
    var line=p.StandardOutput.ReadLine();string[] vals=(line??"").Split(',');
    double used,total;
    if(p.ExitCode==0&&vals.Length==2&&Double.TryParse(vals[0],NumberStyles.Float,CultureInfo.InvariantCulture,out used)&&Double.TryParse(vals[1],NumberStyles.Float,CultureInfo.InvariantCulture,out total))
     return String.Format(CultureInfo.InvariantCulture,"{0:0.0} / {1:0.0} GiB",used/1024,total/1024);
    return "Unavailable";
   }
  }catch{return "Unavailable";}
 }
 [StructLayout(LayoutKind.Sequential)]struct MemStatus {public uint len,load;public ulong total,free,page,freePage,virt,freeVirt,ext;}
 [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemStatus value);
}
