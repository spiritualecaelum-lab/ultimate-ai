using System;
using System.IO;
using UltimateAI.Benchmark;

// Serial ownership is provided by Model's request/retirement semaphore.
// Each instance retains its exact native process and admission until proof.
internal sealed class TextWorkerAdmission {
 readonly ComputeQueueSeam queue;
 readonly Func<bool> studioPaused;
 ComputeQueueSeam.Run run;
 ITextJob worker;
 internal TextWorkerAdmission(ComputeQueueSeam queue,Func<bool> studioPaused=null){if(queue==null)throw new ArgumentNullException("queue");this.queue=queue;this.studioPaused=studioPaused??(()=>false);}
 internal bool Reserved{get{return run!=null;}}
 internal bool IsAlive{get{return run!=null&&worker!=null&&worker.RootAlive&&!stopping;}}
 bool stopping;
 internal bool VerifyEndpoint(int port,Func<int,int,bool> ownsListener){
  var owned=worker;
  if(owned==null||stopping)return false;
  return queue.CanSendText(run,port,owned.Pid,()=>!stopping&&Object.ReferenceEquals(owned,worker)&&owned.RootAlive,ownsListener);
 }
 internal void Start(Func<ITextJob> prepare){
  if(Reserved)throw Blocked();
  run=queue.TryOpenText(studioPaused());
  if(run==null)throw new IOException("Local compute is busy. Wait for the current task or Studio queue to finish.");
  stopping=false;
  try {
   // Preparation is allowed to configure access but must never launch.
   worker=prepare();
   if(worker==null)throw new IOException("The local text worker is unavailable.");
  }catch{
   Release(ExitProof.NeverStarted);throw;
  }
  bool started;
  try{started=worker.TryCreateSuspended();}
  catch{Quarantine();throw Blocked();}
  if(!started){Release(ExitProof.NeverStarted);throw new IOException("Windows could not create the isolated local text worker.");}
  try{
   if(!worker.TryAssign()||!worker.TryResume())
    throw new IOException("Windows could not isolate the local text runtime. It was not allowed to start.");
  }catch{
   if(!TryRetire(3000))throw Blocked();
   throw;
  }
 }
 internal bool TryRetire(int timeoutMs){
  if(run==null)return true;
  Quarantine();
  bool proved=false;
  try{proved=worker!=null&&worker.TryStopAndVerify(timeoutMs);}catch(Exception){}
  if(!proved){queue.FinishText(run,ExitProof.Unknown);return false;}
  return Release(ExitProof.VerifiedExited);
 }
 void Quarantine(){stopping=true;queue.Stop(run);}
 bool Release(ExitProof proof){
  try{if(worker!=null)worker.Dispose();}
  catch(Exception){Quarantine();queue.FinishText(run,ExitProof.Unknown);return false;}
  if(!queue.FinishText(run,proof)){Quarantine();return false;}
  worker=null;run=null;stopping=false;return true;
 }
 internal static IOException Blocked(){return new IOException("Windows could not verify that the previous local text worker stopped. No new local text worker was started.");}
}
