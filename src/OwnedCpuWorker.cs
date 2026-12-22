using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UltimateAI.Benchmark.Dormant {
 // This is the last wire from a future explicitly approved native host. It
 // owns retained package/model/scratch leases and a controlled-env ITextJob.
 // The existing ordinary WindowsTextJob inherits env and cannot supply proof
 // by itself. There is deliberately no filesystem picker/provider here.
 internal sealed class PreparedNativeJob {
  internal readonly ITextJob Job;
  internal readonly LaunchProof Proof;
  internal readonly string OneUseBearer;
  internal readonly Func<int,int,bool> ListenerOwned;
  internal readonly IScratchCustody Custody;
  internal readonly Func<bool> AccessStillCurrent;
  internal PreparedNativeJob(string root,string working,NativeOptions options,LaunchProof proof,string bearer,Func<int,int,bool> listener,IScratchCustody custody,Func<bool> current){
   if(options==null||proof==null||!Digest.Valid(bearer)||listener==null||custody==null||current==null)
    throw new ArgumentException("Expected full native job custody.");
   Proof=proof;OneUseBearer=bearer.ToLowerInvariant();ListenerOwned=listener;Custody=custody;AccessStillCurrent=current;
   Job=new ContainedBenchmarkJob(root,working,options); // unopened, no process
  }
 }
 internal sealed class OwnedCpuWorker : IWorker {
  readonly PreparedNativeJob prepared;
  ExactLoopback wire;
  bool attempted, definitelyNeverStarted, stopped, disposed;
  internal OwnedCpuWorker(PreparedNativeJob prepared){
   if(prepared==null||prepared.Job==null||prepared.Proof==null||prepared.ListenerOwned==null||prepared.Custody==null)
    throw new ArgumentNullException("prepared");
   this.prepared=prepared;
  }
  public LaunchProof Start(){
   if((!prepared.AccessStillCurrent()||!prepared.Custody.IsCurrent)||attempted||stopped||disposed)throw new IOException("Stale local calibration process.");
   if(!prepared.Proof.FullArgvVerified||!prepared.Proof.ScratchOnly||!prepared.Proof.EnvironmentVerified||
      !prepared.Proof.CpuSourceInvariantQualified||!Runner.ExactArgv(prepared.Proof))throw new IOException("Unqualified local calibration launch.");
   attempted=true;
   if(!prepared.Job.TryCreateSuspended()){definitelyNeverStarted=true;throw new IOException("Worker did not start.");}
   if(!prepared.Job.TryAssign()||(!prepared.AccessStillCurrent()||!prepared.Custody.IsCurrent)||!prepared.Job.TryResume())throw new IOException("Could not isolate worker before execution.");
   prepared.Proof.BindPid(prepared.Job.Pid);
   wire=new ExactLoopback(prepared.Proof.Port,prepared.Job.Pid,prepared.OneUseBearer,prepared.Proof.Worker);
   return prepared.Proof;
  }
  public bool Alive(){return wire!=null&&!disposed&&!stopped&&prepared.Job.RootAlive;}
  public bool OwnsLoopbackListener(int port,int pid){return Alive()&&prepared.Proof.Pid==pid&&prepared.Proof.Port==port&&prepared.ListenerOwned(port,pid);}
  public Task<Reply> LocalRequest(EngineRoute route,object body,object request,Func<bool> current,CancellationToken cancel){
   return wire==null||stopped||disposed?Task.FromResult<Reply>(null):wire.LocalRequest(route,body,request,current,cancel);
  }
  public bool RetireVerified(TimeSpan max){
   if(stopped)return true;
   if(disposed)return false;
   int ms=(int)Math.Min(5000,Math.Max(0,max.TotalMilliseconds));
   if(!attempted||definitelyNeverStarted||prepared.Job.TryStopAndVerify(ms)){stopped=true;return true;}
   return false;
  }
  public void Dispose(){
   if(disposed)return;
   if(!stopped)throw new IOException("Local calibration cleanup has not been verified.");
   prepared.Job.Dispose();prepared.Custody.Dispose();disposed=true;
  }
 }
}
