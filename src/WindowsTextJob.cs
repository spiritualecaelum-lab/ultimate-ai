using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

internal interface ITextJob : IDisposable {
 int Pid {get;}
 bool RootAlive {get;}
 // False means definite no child. A thrown result is ambiguous.
 bool TryCreateSuspended();
 bool TryAssign();
 bool TryResume();
 bool TryStopAndVerify(int timeoutMs);
}
internal sealed class WindowsTextJob:ITextJob {
 const uint CreateSuspended=0x4, CreateNoWindow=0x08000000, BelowNormal=0x4000;
 const uint KillOnClose=0x2000, Signaled=0, Timeout=258;
 IntPtr job;
 ProcInfo proc;
 bool assigned;
 readonly ProcessStartInfo settings;
 internal WindowsTextJob(ProcessStartInfo settings){
  if(settings==null||!Path.IsPathRooted(settings.FileName)||!Path.IsPathRooted(settings.WorkingDirectory))throw new ArgumentException("Expected native local runtime settings.");
  this.settings=settings;
 }
 public bool TryCreateSuspended(){
  var s=settings;
  job=CreateJobObject(IntPtr.Zero,null);
  if(job==IntPtr.Zero)return false;
  var x=new JobLimits();x.Basic.LimitFlags=KillOnClose;
  if(!SetInformationJobObject(job,9,ref x,(uint)Marshal.SizeOf(typeof(JobLimits)))){CloseJob();return false;}
  var startup=new StartupInfo();startup.Size=(uint)Marshal.SizeOf(typeof(StartupInfo));
  // Absolute image path passed explicitly; no shell, inherited handles, or
  // current-directory executable lookup. Primary thread cannot run before Bind.
  var command=new StringBuilder("\""+s.FileName+"\" "+s.Arguments);
  if(!CreateProcessW(s.FileName,command,IntPtr.Zero,IntPtr.Zero,false,CreateSuspended|CreateNoWindow|BelowNormal,IntPtr.Zero,s.WorkingDirectory,ref startup,out proc)){
   CloseJob();return false;
  }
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
