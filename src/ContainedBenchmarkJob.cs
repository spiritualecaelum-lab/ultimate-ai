using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace UltimateAI.Benchmark.Dormant {
// Uncalled, private staging variant of the RC Windows text-job lifetime.
// Added only a fixed argument/controlled Unicode environment launch boundary.
// App approval, scratch ACL, retained model/package and release gates are external.
internal sealed class ContainedBenchmarkJob:ITextJob {
 const uint CreateSuspended=0x4, CreateNoWindow=0x08000000, BelowNormal=0x4000;
 const uint KillOnClose=0x2000, Signaled=0, Timeout=258;
 IntPtr job;
 ProcInfo proc;
 bool assigned;
 readonly string image,working,env,command;
 internal ContainedBenchmarkJob(string scratch,string working,NativeOptions options){
  if(options==null||!ControlledProcessInput.Beneath(scratch,working))throw new ArgumentException("Require an existing private scratch reservation.");
  image=Path.Combine(scratch,"bin","llama-server.exe");
  if(!ControlledProcessInput.Beneath(scratch,image))throw new ArgumentException();
  this.working=working;
  env=ControlledProcessInput.EnvironmentBlock(working,Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.SystemDirectory);
  command=ControlledProcessInput.CommandLine(image,options.Argv);
 }
#if ULTIMATEAI_COMPARE_QA
 // QA-only deterministic owned executable; not available in a release build.
 internal ContainedBenchmarkJob(string scratch,string working){
  if(!ControlledProcessInput.Beneath(scratch,working))throw new ArgumentException();
  image=Path.Combine(scratch,"bin","CompareEnvFixture.exe");
  if(!ControlledProcessInput.Beneath(scratch,image))throw new ArgumentException();
  this.working=working;
  env=ControlledProcessInput.EnvironmentBlock(working,Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.SystemDirectory);
  command=ControlledProcessInput.CommandLine(image,new[]{"--fixture"});
 }
#endif
 public bool TryCreateSuspended(){
  job=CreateJobObject(IntPtr.Zero,null);
  if(job==IntPtr.Zero)return false;
  var x=new JobLimits();x.Basic.LimitFlags=KillOnClose;
  if(!SetInformationJobObject(job,9,ref x,(uint)Marshal.SizeOf(typeof(JobLimits)))){CloseJob();return false;}
  var startup=new StartupInfo();startup.Size=(uint)Marshal.SizeOf(typeof(StartupInfo));
  // Absolute image path passed explicitly; no shell, inherited handles, or
  // current-directory executable lookup. Primary thread cannot run before Bind.
  IntPtr environment=Marshal.StringToHGlobalUni(env);
  try{
   if(!CreateProcessW(image,new StringBuilder(command),IntPtr.Zero,IntPtr.Zero,false,CreateSuspended|CreateNoWindow|BelowNormal|0x400,environment,working,ref startup,out proc)){
    CloseJob();return false;
   }
  }finally{Marshal.FreeHGlobal(environment);}
  return true;
 }
 public int Pid{get{return unchecked((int)proc.ProcessId);}}
 public bool RootAlive{get{return proc.Process!=IntPtr.Zero&&WaitForSingleObject(proc.Process,0)==Timeout;}}
 public bool TryAssign(){assigned=AssignProcessToJobObject(job,proc.Process);return assigned;}
 public bool TryResume(){
  if(!assigned)return false;
  uint count=ResumeThread(proc.Thread);
  if(count!=1)return false;
  CloseOwned(ref proc.Thread);return true;
 }
 public bool TryStopAndVerify(int timeoutMs){
  var timer=Stopwatch.StartNew();
  if(assigned){TerminateJobObject(job,1);}
  else if(RootAlive){TerminateProcess(proc.Process,1);}
  do{
   if(WaitForSingleObject(proc.Process,0)==Signaled){
    if(!assigned)return true; // never resumed; no descendants
    Accounting info;
    if(!QueryInformationJobObject(job,1,out info,(uint)Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero))return false;
    if(info.ActiveProcesses==0)return true;
   }
   if(timer.ElapsedMilliseconds>=timeoutMs)return false;
   Thread.Sleep(20);
  }while(true);
 }
 public void Dispose(){
  CloseOwned(ref proc.Thread);
  CloseOwned(ref proc.Process);
  CloseJob();
 }
 void CloseJob(){CloseOwned(ref job);}
 static void CloseOwned(ref IntPtr handle){if(handle==IntPtr.Zero)return;if(!CloseHandle(handle))throw new IOException("Windows could not release a verified text-worker handle.");handle=IntPtr.Zero;}
 [StructLayout(LayoutKind.Sequential)]struct ProcInfo{public IntPtr Process,Thread;public uint ProcessId,ThreadId;}
 [StructLayout(LayoutKind.Sequential)]struct StartupInfo{
  public uint Size;public IntPtr Reserved,Desktop,Title;public uint X,Y,XSize,YSize,XCountChars,YCountChars,FillAttribute,Flags;
  public ushort ShowWindow,ReservedSize;public IntPtr Reserved2,StdInput,StdOutput,StdError;
 }
 [StructLayout(LayoutKind.Sequential)]struct Accounting{public long TotalUser,TotalKernel,PeriodUser,PeriodKernel;public uint PageFaults,TotalProcesses,ActiveProcesses,TerminatedProcesses;}
 [StructLayout(LayoutKind.Sequential)]struct BasicLimit{public long ProcessTime,JobTime;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Schedule;}
 [StructLayout(LayoutKind.Sequential)]struct JobLimits{public BasicLimit Basic;public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;public UIntPtr ProcessMem,JobMem,PeakProcessMem,PeakJobMem;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] static extern bool CreateProcessW(string image,StringBuilder command,IntPtr procAttr,IntPtr threadAttr,bool inherit,uint flags,IntPtr env,string cwd,ref StartupInfo startup,out ProcInfo process);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attrs,string name);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int kind,ref JobLimits info,uint size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool QueryInformationJobObject(IntPtr job,int kind,out Accounting info,uint size,IntPtr returned);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint ResumeThread(IntPtr thread);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr handle,uint ms);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateJobObject(IntPtr job,uint exitCode);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr process,uint exitCode);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr handle);
}



}
