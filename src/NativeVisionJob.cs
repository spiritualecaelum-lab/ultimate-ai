using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using UltimateAI.Benchmark;

// Holds the exact native root and Windows job until both have verified exit.
// The only way the private vision worker can execute is after this job owns it.
internal sealed class NativeVisionJob {
 const uint CreateSuspended=4,CreateNoWindow=0x08000000,BelowNormal=0x4000;
 const uint KillOnClose=0x2000,Signaled=0,WaitTimeout=258;
 IntPtr job;
 ProcInfo proc;
 bool assigned, launchUncertain, resumed;
 readonly VisionOwnership ownership;
 internal NativeVisionJob(){
  ownership=new VisionOwnership(StopWithinBudget,RootSignaled,GroupEmpty,CloseVerifiedHandles);
 }
 internal int Pid{get{return unchecked((int)proc.ProcessId);}}
 internal bool RootAlive{get{return resumed&&proc.Process!=IntPtr.Zero&&WaitForSingleObject(proc.Process,0)==WaitTimeout;}}
 internal void Start(string image,string arguments,CancellationToken cancel,Func<bool> current){
  if(launchUncertain||proc.Process!=IntPtr.Zero||job!=IntPtr.Zero)throw new InvalidOperationException("The private vision launch was already attempted.");
  if(!Path.IsPathRooted(image))throw new IOException("The local vision runtime path was not available.");
  cancel.ThrowIfCancellationRequested();
  if(!current())throw new OperationCanceledException(cancel);
  job=CreateJobObject(IntPtr.Zero,null);
  if(job==IntPtr.Zero)throw new Win32Exception();
  var limits=new JobLimits();limits.Basic.LimitFlags=KillOnClose;
  if(!SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(JobLimits))))throw new IOException("Windows could not configure isolation for local vision.");
  var startup=new StartupInfo();startup.Size=(uint)Marshal.SizeOf(typeof(StartupInfo));
  var command=new StringBuilder("\""+image+"\" "+arguments);
  launchUncertain=true;
  bool created=CreateProcessW(image,command,IntPtr.Zero,IntPtr.Zero,false,CreateSuspended|CreateNoWindow|BelowNormal,IntPtr.Zero,Path.GetDirectoryName(image),ref startup,out proc);
  if(!created&&proc.Process==IntPtr.Zero&&proc.Thread==IntPtr.Zero){launchUncertain=false;throw new IOException("The local vision worker did not launch.");}
  if(!created||proc.Process==IntPtr.Zero||proc.Thread==IntPtr.Zero)throw new IOException("Windows could not verify the local vision launch.");
  launchUncertain=false;
  assigned=AssignProcessToJobObject(job,proc.Process);
  if(!assigned)throw new IOException("The local vision worker was not allowed to start without isolation.");
  cancel.ThrowIfCancellationRequested();
  if(!current())throw new OperationCanceledException(cancel);
  if(ResumeThread(proc.Thread)!=1)throw new IOException("Windows did not resume the isolated local vision worker.");
  resumed=true;
 }
 internal async Task<ExitProof> Retire(){
  bool started=proc.Process!=IntPtr.Zero||launchUncertain;
  bool proof;
  try{proof=await ownership.TryRetireAsync().ConfigureAwait(false);}
  catch(Exception){proof=false;}
  return !proof?ExitProof.Unknown:(started?ExitProof.VerifiedExited:ExitProof.NeverStarted);
 }
 bool RootSignaled(){
  return proc.Process==IntPtr.Zero?!launchUncertain:WaitForSingleObject(proc.Process,0)==Signaled;
 }
 bool GroupEmpty(){
  if(!assigned)return !launchUncertain; // If we failed to bind, its primary thread was never resumed.
  Accounting a;
  if(job==IntPtr.Zero||!QueryInformationJobObject(job,1,out a,(uint)Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero))
   throw new IOException("Windows could not prove local vision job teardown.");
  return a.ActiveProcesses==0;
 }
 async Task StopWithinBudget(){
  if(proc.Process!=IntPtr.Zero){
   if(assigned)TerminateJobObject(job,1);
   else if(!RootSignaled())TerminateProcess(proc.Process,1);
  }
  var timer=Stopwatch.StartNew();
  while(!RootSignaled()||!GroupEmpty()){
   if(timer.ElapsedMilliseconds>=2000)return;
   await Task.Delay(25).ConfigureAwait(false);
  }
 }
 void CloseVerifiedHandles(){
  Close(ref proc.Thread);Close(ref proc.Process);Close(ref job);
 }
 static void Close(ref IntPtr handle){
  if(handle==IntPtr.Zero)return;
  if(!CloseHandle(handle))throw new Win32Exception();
  handle=IntPtr.Zero;
 }
 [StructLayout(LayoutKind.Sequential)]struct ProcInfo{public IntPtr Process,Thread;public uint ProcessId,ThreadId;}
 [StructLayout(LayoutKind.Sequential)]struct StartupInfo{
  public uint Size;public IntPtr Reserved,Desktop,Title;public uint X,Y,XSize,YSize,XCountChars,YCountChars,FillAttribute,Flags;
  public ushort ShowWindow,ReservedSize;public IntPtr Reserved2,StdInput,StdOutput,StdError;
 }
 [StructLayout(LayoutKind.Sequential)]struct Accounting{public long TotalUser,TotalKernel,PeriodUser,PeriodKernel;public uint PageFaults,TotalProcesses,ActiveProcesses,TerminatedProcesses;}
 [StructLayout(LayoutKind.Sequential)]struct BasicLimit{public long ProcessTime,JobTime;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Schedule;}
 [StructLayout(LayoutKind.Sequential)]struct JobLimits{public BasicLimit Basic;public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;public UIntPtr ProcessMem,JobMem,PeakMem,PeakJobMem;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] static extern bool CreateProcessW(string image,StringBuilder command,IntPtr procAttr,IntPtr threadAttr,bool inherit,uint flags,IntPtr env,string cwd,ref StartupInfo startup,out ProcInfo process);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attrs,string name);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int kind,ref JobLimits info,uint size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool QueryInformationJobObject(IntPtr job,int kind,out Accounting info,uint size,IntPtr returned);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint ResumeThread(IntPtr thread);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr handle,uint ms);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateJobObject(IntPtr job,uint status);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr process,uint exitCode);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr handle);
}
