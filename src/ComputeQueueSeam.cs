using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UltimateAI.Benchmark {
 // Candidate seam, not linked to the UI. Studio callers stay on the existing
 // native queue thread; only ComputeGate is itself thread-safe.
 internal sealed class ComputeQueueSeam {
  internal sealed class Run {
   internal readonly ComputeGate.Claim Claim;
   internal readonly ComputeGate.Worker Worker;
   internal Run(ComputeGate.Claim claim,ComputeGate.Worker worker){Claim=claim;Worker=worker;}
  }
  internal sealed class BenchmarkTransaction {
   readonly ComputeGate gate;
   readonly ComputeGate.BenchmarkPermit permit;
   internal readonly ComputeQueueSeam Workers;
   internal BenchmarkTransaction(ComputeGate gate,ComputeGate.BenchmarkPermit permit){
    this.gate=gate;this.permit=permit;Workers=new ComputeQueueSeam(gate,permit);
   }
   internal bool Current{get{return gate.BenchmarkCurrent(permit);}}
   internal bool Revoke(){return gate.RevokeBenchmark(permit);}
   internal bool SealedAndIdle{get{return gate.CanReleaseBenchmark(permit);}}
   internal bool Release(){return gate.ReleaseBenchmark(permit);}
  }
  readonly ComputeGate gate;
  readonly ComputeGate.BenchmarkPermit benchmarkPermit;
  readonly object benchmarkSync=new object();
  Run benchmarkLeg;
  readonly Dictionary<string,ComputeGate.Ticket> studio=new Dictionary<string,ComputeGate.Ticket>(StringComparer.Ordinal);
  internal ComputeQueueSeam(ComputeGate gate):this(gate,null){}
  ComputeQueueSeam(ComputeGate gate,ComputeGate.BenchmarkPermit permit){
   if(gate==null)throw new ArgumentNullException("gate");
   this.gate=gate;benchmarkPermit=permit;
  }
  internal BenchmarkTransaction TryReserveBenchmark(){
   if(benchmarkPermit!=null)return null; // A worker view cannot mint another transaction.
   var permit=gate.TryReserveBenchmark();
   return permit==null?null:new BenchmarkTransaction(gate,permit);
  }

  internal bool QueueStudio(string nativeId){
   if(String.IsNullOrEmpty(nativeId)||studio.ContainsKey(nativeId))return false;
   var ticket=gate.EnqueueStudio();if(ticket==null)return false;
   studio.Add(nativeId,ticket);return true;
  }
  internal bool RemoveStudio(string nativeId){
   ComputeGate.Ticket ticket;
   if(!studio.TryGetValue(nativeId,out ticket)||!gate.WithdrawStudio(ticket))return false;
   return studio.Remove(nativeId);
  }
  internal Run TryStartStudioHead(string nativeId){
   ComputeGate.Ticket ticket;if(!studio.TryGetValue(nativeId,out ticket))return null;
   var claim=gate.TryClaimStudio(ticket);if(claim==null)return null;
   studio.Remove(nativeId);
   return Begin(claim);
  }
  internal Run TryOpenText(bool studioPaused=false){return Begin(gate.TryClaim(ComputeKind.Text,studioPaused));}
  internal Run TryOpenCapture(ComputeKind kind){return (kind==ComputeKind.Vision||kind==ComputeKind.Voice)?Begin(gate.TryClaim(kind)):null;}
  internal bool CanPublishCapture(Run run){return IsCapture(run)&&gate.AcceptResult(run.Claim,run.Worker);}
  internal bool FinishCapture(Run run,ExitProof proof){return IsCapture(run)&&Complete(run,proof);}
  static bool IsCapture(Run run){return run!=null&&(run.Claim.Kind==ComputeKind.Vision||run.Claim.Kind==ComputeKind.Voice);}
  internal Run TryOpenBenchmark(){
   lock(benchmarkSync){
    if(benchmarkLeg!=null)return null;
    return benchmarkLeg=Begin(gate.TryClaimReservedBenchmark(benchmarkPermit));
   }
  }
  internal Run TryNextBenchmarkLeg(Run prior){
   lock(benchmarkSync){
    if(prior==null||!Object.ReferenceEquals(benchmarkLeg,prior))return null;
    var worker=gate.BeginWorker(prior.Claim);
    if(worker==null)return null;
    return benchmarkLeg=new Run(prior.Claim,worker);
   }
  }
  internal bool EndBenchmark(Run run){
   lock(benchmarkSync){
    if(run==null||!Object.ReferenceEquals(benchmarkLeg,run)||!gate.Release(run.Claim))return false;
    benchmarkLeg=null;return true;
   }
  }
  Run Begin(ComputeGate.Claim claim){
   if(claim==null)return null;
   var worker=gate.BeginWorker(claim);
   if(worker==null){gate.Release(claim);return null;}
   return new Run(claim,worker);
  }
  internal bool Stop(Run run){return run!=null&&gate.RequestStop(run.Claim);}

  internal bool CanSendText(Run run,int port,int pid,Func<bool> alive,Func<int,int,bool> ownsListener){
   if(run==null||(run.Claim.Kind!=ComputeKind.Text&&run.Claim.Kind!=ComputeKind.Benchmark))return false;
   return gate.AcceptResult(run.Claim,run.Worker)&&TextWorkerIdentity.IsVerified(port,pid,alive,ownsListener)&&gate.AcceptResult(run.Claim,run.Worker);
  }

  // The actual Studio seam is its verified FinishAsync; a render exception,
  // cancelled UI row, child exit event or disposed handle is not proof by itself.
  internal async Task<bool> FinishStudioAsync(Run run,Func<Task> verifyExited){
   if(run==null||run.Claim.Kind!=ComputeKind.Studio)throw new ArgumentException("Expected a Studio run.");
   try {
    if(verifyExited==null)throw new StudioQuiescenceException();
    await verifyExited().ConfigureAwait(false);
   } catch {
    return Complete(run,ExitProof.Unknown);
   }
   return Complete(run,ExitProof.VerifiedExited);
  }
  internal bool FinishStudio(Run run,ExitProof proof){
   return run!=null&&run.Claim.Kind==ComputeKind.Studio&&Complete(run,proof);
  }
  internal bool FinishLocalText(Run run,Func<bool> verifiedEntireTreeExited){
   if(run==null||(run.Claim.Kind!=ComputeKind.Text&&run.Claim.Kind!=ComputeKind.Benchmark))throw new ArgumentException("Expected a local text run.");
   bool proved=false;
   try{proved=verifiedEntireTreeExited!=null&&verifiedEntireTreeExited();}catch(Exception){ }
   var proof=proved?ExitProof.VerifiedExited:ExitProof.Unknown;
   return run.Claim.Kind==ComputeKind.Benchmark?gate.CompleteWorker(run.Claim,run.Worker,proof):Complete(run,proof);
  }
  internal bool FinishText(Run run,ExitProof proof){
   return run!=null&&run.Claim.Kind==ComputeKind.Text&&Complete(run,proof);
  }
  bool Complete(Run run,ExitProof proof){return gate.CompleteWorker(run.Claim,run.Worker,proof)&&gate.Release(run.Claim);}
 }
}
