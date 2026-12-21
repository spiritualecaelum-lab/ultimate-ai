using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal sealed partial class ReferenceWindow {
 bool gamingMode;
 readonly Timer idleModelTimer=new Timer();
 bool gpuPolling, closingWorkflows;
 string WorkflowFlag {get{return Path.Combine(ChatProgram.Root,"workflow-gaming.flag");}}
 void InitWorkflowResources(){
  try{gamingMode=File.Exists(WorkflowFlag)&&File.ReadAllText(WorkflowFlag)=="1";}catch{}
  model.Dispose();model=new Model(desktop,gamingMode);
  idleModelTimer.Interval=90000;
  idleModelTimer.Tick+=(s,e)=>{idleModelTimer.Stop();if(!busy){UnloadTextWorker();Post(new {type="workflowResourceStatus",text="Idle chat model unloaded. It reloads on your next message."});}};
 }
 void WorkflowIdle(){idleModelTimer.Stop();if(!busy&&!closingWorkflows){idleModelTimer.Interval=gamingMode?20000:90000;idleModelTimer.Start();}}
 void UnloadTextWorker(){idleModelTimer.Stop();model.Dispose();model=new Model(desktop,gamingMode);}
 void ResourceState(){Post(new {type="workflowPrefs",gaming=gamingMode});}
 void SetGamingMode(bool value){
  if(gamingMode==value){ResourceState();return;}
  if(busy||(imageJob!=null||VideoActive)){ResourceState();Post(new {type="workflowResourceStatus",text="Wait for the current job to finish or cancel it first."});return;}
  try{Directory.CreateDirectory(ChatProgram.Root);File.WriteAllText(WorkflowFlag,value?"1":"0");}
  catch(IOException e){ResourceState();Post(new {type="workflowResourceStatus",text="Could not save setting: "+e.Message});return;}
  gamingMode=value;UnloadTextWorker();ResourceState();
  Post(new {type="workflowResourceStatus",text=value?"Gaming mode enabled. New image jobs use a 6 GiB engine budget.":"Standard limits restored for new jobs."});
 }
 void FreeWorkflowGpu(){
  bool active=(imageJob!=null||VideoActive);
  StopStudioJobs();
  if(!busy)UnloadTextWorker();
  Post(new {type="workflowResourceStatus",text=active?"Studio worker stopped and queue cleared. Other apps were not changed.":"Studio worker was idle. Queue cleared; other apps were not changed."});
 }
 async Task ReadResourceUsage(){
  if(gpuPolling)return;gpuPolling=true;
  try{
   var gpu=await Task.Run(()=>ReadGpu());
   var ram=new MemStatus();ram.len=(uint)Marshal.SizeOf(typeof(MemStatus));
   bool read=GlobalMemoryStatusEx(ref ram);
   if(!closingWorkflows)Post(new {type="workflowUsage",gpu=gpu,ram=read?String.Format(CultureInfo.InvariantCulture,"{0:0.0} / {1:0.0} GiB",(ram.total-ram.free)/1073741824.0,ram.total/1073741824.0):"Unavailable",rendering=(imageJob!=null||VideoActive),chat=busy});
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