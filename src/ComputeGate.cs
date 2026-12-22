using System;
using System.Collections.Generic;

namespace UltimateAI.Benchmark {
 internal enum ComputeKind { Studio, Text, Voice, Vision, Benchmark }
 internal enum ExitProof { Unknown, NeverStarted, VerifiedExited }

 // One host-owned instance. Adapters keep ownership until launch/exit is known,
 // including workers that are resident but idle. Runtime calls happen outside
 // this lock; identifier objects are never accepted from the WebView.
 internal sealed class ComputeGate {
  internal sealed class Ticket { }
  internal sealed class BenchmarkPermit { }
  internal sealed class Claim {
   internal readonly ComputeKind Kind;
   internal Claim(ComputeKind kind){Kind=kind;}
  }
  internal sealed class Worker { }
  const int Capacity=64;
  readonly object sync=new object();
  readonly LinkedList<Ticket> pending=new LinkedList<Ticket>();
  Claim active;
  BenchmarkPermit benchmark;
  bool benchmarkRevoked;
  Worker worker;
  bool stopping, unverified, started;

  // The trusted native owner requests this before it opens any consent UI.
  // Quiescence includes queued Studio work, not only an absent live process.
  internal BenchmarkPermit TryReserveBenchmark() {
   lock(sync){
    if(benchmark!=null||active!=null||pending.Count!=0||unverified)return null;
    benchmarkRevoked=false;
    return benchmark=new BenchmarkPermit();
   }
  }
  internal bool BenchmarkCurrent(BenchmarkPermit permit) {
   lock(sync)return OwnsBenchmark(permit)&&!benchmarkRevoked;
  }
  internal bool RevokeBenchmark(BenchmarkPermit permit){
   lock(sync){
    if(!OwnsBenchmark(permit)||benchmarkRevoked)return false;
    benchmarkRevoked=true;
    if(active!=null)stopping=true;
    return true;
   }
  }
  internal Claim TryClaimReservedBenchmark(BenchmarkPermit permit){
   lock(sync){
    if(!OwnsBenchmark(permit)||benchmarkRevoked||active!=null||pending.Count!=0||unverified)return null;
    return active=new Claim(ComputeKind.Benchmark);
   }
  }
  internal bool CanReleaseBenchmark(BenchmarkPermit permit){
   lock(sync)return OwnsBenchmark(permit)&&benchmarkRevoked&&active==null&&worker==null&&!unverified;
  }
  internal bool ReleaseBenchmark(BenchmarkPermit permit){
   lock(sync){
    if(!OwnsBenchmark(permit)||active!=null||worker!=null||unverified)return false;
    benchmark=null;benchmarkRevoked=false;
    return true;
   }
  }
  bool OwnsBenchmark(BenchmarkPermit permit){return permit!=null&&ReferenceEquals(benchmark,permit);}

  internal Ticket EnqueueStudio() {
   lock(sync){
    if(benchmark!=null||pending.Count>=Capacity)return null;
    var t=new Ticket();pending.AddLast(t);return t;
   }
  }
  internal bool WithdrawStudio(Ticket ticket) {
   lock(sync)return ticket!=null&&pending.Remove(ticket);
  }
  internal Claim TryClaimStudio(Ticket ticket) {
   lock(sync){
    if(benchmark!=null||active!=null||ticket==null||pending.First==null||pending.First.Value!=ticket)return null;
    pending.RemoveFirst();
    return active=new Claim(ComputeKind.Studio);
   }
  }
  internal Claim TryClaim(ComputeKind kind,bool pausedStudioText=false) {
   switch(kind){
    case ComputeKind.Text:case ComputeKind.Voice:case ComputeKind.Vision:break;
    case ComputeKind.Benchmark:return null; // No worker without a native reservation.
    default:throw new ArgumentOutOfRangeException("kind");
   }
   lock(sync){
    // Interactive jobs and benchmark do not jump ahead of queued studio work.
    if(benchmark!=null||active!=null||(pending.Count!=0&&!(kind==ComputeKind.Text&&pausedStudioText)))return null;
    return active=new Claim(kind);
   }
  }

  // Reserve BEFORE attempting OS launch. Unknown launch result is treated like
  // a possibly running process. Worker tokens distinguish successive benchmark legs.
  internal Worker BeginWorker(Claim claim) {
   lock(sync){
    if(!Owns(claim)||stopping||unverified||worker!=null||(started&&claim.Kind!=ComputeKind.Benchmark))return null;
    started=true;return worker=new Worker();
   }
  }
  internal bool RequestStop(Claim claim) {
   lock(sync){
    if(!Owns(claim))return false;
    stopping=true;return true;
   }
  }
  internal bool AcceptResult(Claim claim,Worker source) {
   lock(sync)return Owns(claim)&&!stopping&&!unverified&&source!=null&&source==worker;
  }
  internal bool CompleteWorker(Claim claim,Worker source,ExitProof proof) {
   lock(sync){
    if(!Owns(claim)||source==null||source!=worker)return false;
    if(proof!=ExitProof.NeverStarted&&proof!=ExitProof.VerifiedExited){unverified=true;stopping=true;return false;}
    worker=null;unverified=false;return true;
   }
  }

  // Stop/timeout never releases a live or uncertain worker. Explicit call after
  // verified cleanup, or to abandon a reservation before attempting any launch.
  internal bool Release(Claim claim) {
   lock(sync){
    if(!Owns(claim)||worker!=null||unverified)return false;
    active=null;stopping=false;started=false;return true;
   }
  }
  bool Owns(Claim claim){return claim!=null&&ReferenceEquals(active,claim);}
 }
}
