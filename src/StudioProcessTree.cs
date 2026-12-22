using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// A worker cannot begin rendering until it has been assigned to this process tree.
// The caller closes the gate (stdin) and waits for every member to exit before releasing a queue slot.
internal sealed class StudioProcessTree : IDisposable {
 readonly object sync=new object();
 IntPtr job;
 bool assigned;
 internal StudioProcessTree(){
  job=CreateJobObject(IntPtr.Zero,null);
  if(job==IntPtr.Zero)throw new IOException("Could not isolate the render worker.");
  var x=new ExtendedLimit();x.BasicLimit.LimitFlags=0x2000; // KILL_ON_JOB_CLOSE; no breakaway allowance
  if(!SetInformationJobObject(job,9,ref x,(uint)Marshal.SizeOf(typeof(ExtendedLimit)))){
   Dispose();throw new IOException("Could not configure render cancellation.");
  }
 }
 internal void Bind(Process p){
  lock(sync){
   if(job==IntPtr.Zero||assigned||p==null||!AssignProcessToJobObject(job,p.Handle))
    throw new IOException("Could not keep the render job isolated. Generation did not start.");
   assigned=true;
  }
 }
 internal void Terminate(){
  lock(sync){if(assigned&&job!=IntPtr.Zero)TerminateJobObject(job,1);}
 }
 internal async Task FinishAsync(Process process){
  try{await VerifyExitedAsync(process);}catch(StudioQuiescenceException){throw;}catch(Exception e){throw new StudioQuiescenceException(e);}
 }
 async Task VerifyExitedAsync(Process process){
  IntPtr expected;
  bool bound;
  lock(sync){expected=job;bound=assigned;}
  // A null native job argument queries the caller's job, not our worker.
  if(expected==IntPtr.Zero||process==null)throw new StudioQuiescenceException();
  try {process.StandardInput.Close();}catch(InvalidOperationException){}catch(IOException){}
  if(!process.HasExited){
   if(bound)Terminate();
   else try{process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   await Task.Run(()=>process.WaitForExit());
  }
  if(!process.HasExited)throw new StudioQuiescenceException();
  // Root termination alone is insufficient if the private job was assigned.
  while(true){
   lock(sync){
    if(job!=expected||job==IntPtr.Zero||assigned!=bound)throw new StudioQuiescenceException();
    if(!bound)return; // Only the unopened stdin-gated wrapper could have run.
    Accounting info;
    if(!QueryInformationJobObject(expected,1,out info,(uint)Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero))
     throw new StudioQuiescenceException();
    if(info.ActiveProcesses==0)return;
    TerminateJobObject(expected,1);
   }
   await Task.Delay(25);
  }
 }
 public void Dispose(){
  lock(sync){if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}}
 }
 [StructLayout(LayoutKind.Sequential)] struct Accounting{public long TotalUser,TotalKernel,PeriodUser,PeriodKernel;public uint PageFaults,TotalProcesses,ActiveProcesses,TerminatedProcesses;}
 [StructLayout(LayoutKind.Sequential)] struct BasicLimit{public long ProcessTime,JobTime;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Schedule;}
 [StructLayout(LayoutKind.Sequential)] struct ExtendedLimit{public BasicLimit BasicLimit;public ulong ReadCount,WriteCount,OtherCount,ReadBytes,WriteBytes,OtherBytes;public UIntPtr ProcessMem,JobMem,PeakProcessMem,PeakJobMem;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr attrs,string name);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int kind,ref ExtendedLimit info,uint size);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool QueryInformationJobObject(IntPtr job,int kind,out Accounting info,uint size,IntPtr returned);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateJobObject(IntPtr job,uint status);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool CloseHandle(IntPtr handle);
}
internal sealed class StudioQuiescenceException : IOException {
 internal StudioQuiescenceException(Exception inner=null):base("Windows could not verify that all render processes exited. The queue is paused; restart Ultimate AI before starting another render.",inner){}
}
