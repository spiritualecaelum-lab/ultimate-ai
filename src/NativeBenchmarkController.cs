using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UltimateAI.Benchmark {
 internal enum BenchmarkStage { Busy, Ineligible, Denied, Revoked, Verified, Failed, Quarantined }
 internal enum BenchmarkFileRole { FirstModel, SecondModel }
 internal interface IBenchmarkConsent {
  string Pick(BenchmarkFileRole role);
  bool Confirm(BenchmarkFileRole role,string exactPath,long bytes,Func<bool> current);
 }
 internal sealed class WindowsBenchmarkConsent : IBenchmarkConsent {
  readonly IWin32Window owner;
  internal WindowsBenchmarkConsent(IWin32Window owner){if(owner==null)throw new ArgumentNullException("owner");this.owner=owner;}
  public string Pick(BenchmarkFileRole role){
   using(var picker=new OpenFileDialog{
    Title=role==BenchmarkFileRole.FirstModel?"Choose the first local GGUF":"Choose the second local GGUF",
    Filter="GGUF models (*.gguf)|*.gguf",CheckFileExists=true,CheckPathExists=true,
    RestoreDirectory=true,Multiselect=false,ValidateNames=true,DereferenceLinks=false,AddExtension=false})
    return picker.ShowDialog(owner)==DialogResult.OK?picker.FileName:null;
  }
  public bool Confirm(BenchmarkFileRole role,string path,long bytes,Func<bool> current){
   string slot=role==BenchmarkFileRole.FirstModel?"A":"B";
   return ApprovedLocalFile.Confirm(owner,"Approve this local Benchmark file",
    "Slot "+slot+": "+path+"\r\n\r\n"+
    bytes.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+
    " bytes. Read and verify this exact file, then use it only in the current local CPU Benchmark if eligible. Nothing is uploaded.",current);
  }
 }

 // Native-only input. The verified no-write file handle remains held through
 // the whole run; the runner must use the contained launcher to prove exit.
 internal sealed class BenchmarkInput : IDisposable {
  readonly ApprovedLocalFile file;
  internal readonly string Digest;
  internal ApprovedLocalFile HeldFile{get{return file;}}
  internal long Bytes {get{return file.Length;}}
  internal string NativePath {get{return file.PathName;}}
  internal BenchmarkInput(ApprovedLocalFile file,string digest){this.file=file;Digest=digest;}
  public void Dispose(){file.Dispose();}
 }
 internal enum BenchmarkRunProof { Unknown, RetiredWithoutResult, RetiredWithVerifiedResult }
 internal interface IBenchmarkExecution {
  Task<BenchmarkExecutionResult> Execute(ComputeQueueSeam workers,BenchmarkInput a,BenchmarkInput b,Func<bool> current,CancellationToken cancel);
 }

 // Not wired to a user-facing route until the pinned runtime and exact digest
 // allowlist have passed real private validation. No fixture or flag grants it.
 internal sealed class NativeBenchmarkController {
  readonly object sync=new object();
  readonly ComputeQueueSeam queue;
  readonly IBenchmarkConsent consent;
  readonly IBenchmarkExecution execution;
  readonly Func<string,long,bool> qualifies;
  readonly Func<bool> ownerCurrent;
  Run active;
  sealed class Run {
   internal readonly ComputeQueueSeam.BenchmarkTransaction Transaction;
   internal readonly CancellationTokenSource Cancel=new CancellationTokenSource(TimeSpan.FromMinutes(9));
   internal BenchmarkInput A,B;
   internal bool Revoked,Quarantined;
   internal Run(ComputeQueueSeam.BenchmarkTransaction tx){Transaction=tx;}
  }
  internal NativeBenchmarkController(ComputeQueueSeam queue,IBenchmarkConsent consent,IBenchmarkExecution execution,Func<string,long,bool> qualifies,Func<bool> ownerCurrent){
   if(queue==null||consent==null||execution==null||qualifies==null||ownerCurrent==null)throw new ArgumentNullException();
   this.queue=queue;this.consent=consent;this.execution=execution;this.qualifies=qualifies;this.ownerCurrent=ownerCurrent;
  }
  bool OwnerCurrent(){try{return ownerCurrent();}catch{return false;}}
  bool Current(Run run){
   if(!OwnerCurrent())return false;
   lock(sync)return ReferenceEquals(active,run)&&!run.Revoked&&!run.Cancel.IsCancellationRequested&&run.Transaction.Current;
  }
  internal void Revoke(){
   Run old;
   lock(sync){
    old=active;if(old==null||old.Revoked)return;
    old.Revoked=true;old.Transaction.Revoke();
   }
   try{old.Cancel.Cancel();}catch(ObjectDisposedException){}
  }

  // Entry is the owner STA when using WindowsBenchmarkConsent.
  internal async Task<BenchmarkFinish> Start(){
   if(!OwnerCurrent())return new BenchmarkFinish(BenchmarkStage.Revoked);
   Run run;
   lock(sync){
    if(active!=null)return new BenchmarkFinish(active.Quarantined?BenchmarkStage.Quarantined:BenchmarkStage.Busy);
    var tx=queue.TryReserveBenchmark();if(tx==null)return new BenchmarkFinish(BenchmarkStage.Busy);
    active=run=new Run(tx);
   }
   var outcome=BenchmarkStage.Failed;
   var proof=BenchmarkRunProof.RetiredWithoutResult;
   BenchmarkReceipt receipt=null;
   try{
    run.A=await Select(run,BenchmarkFileRole.FirstModel);
    if(run.A==null)outcome=Current(run)?BenchmarkStage.Denied:BenchmarkStage.Revoked;
    else if(!qualifies(run.A.Digest,run.A.Bytes))outcome=BenchmarkStage.Ineligible;
    else{
     run.B=await Select(run,BenchmarkFileRole.SecondModel);
     if(run.B==null)outcome=Current(run)?BenchmarkStage.Denied:BenchmarkStage.Revoked;
     else if(String.Equals(run.A.Digest,run.B.Digest,StringComparison.OrdinalIgnoreCase)||!qualifies(run.B.Digest,run.B.Bytes))
      outcome=BenchmarkStage.Ineligible;
     else if(!Current(run))outcome=BenchmarkStage.Revoked;
     else{
      // Treat exceptions, including cancellation from the runner, as unknown
      // unless it explicitly returns its own verified worker/scratch cleanup.
      proof=BenchmarkRunProof.Unknown;
      var result=await execution.Execute(run.Transaction.Workers,run.A,run.B,()=>Current(run),run.Cancel.Token);
      if(result!=null){proof=result.Proof;receipt=result.Receipt;}
      outcome=proof==BenchmarkRunProof.RetiredWithVerifiedResult&&receipt!=null?BenchmarkStage.Verified:BenchmarkStage.Failed;
     }
    }
   }catch(OperationCanceledException){outcome=BenchmarkStage.Revoked;}
   catch(Exception){outcome=BenchmarkStage.Failed;}
   var stage=Finish(run,outcome,proof);
   if(stage==BenchmarkStage.Verified&&!OwnerCurrent())return new BenchmarkFinish(BenchmarkStage.Revoked);
   return new BenchmarkFinish(stage,receipt);
  }
  async Task<BenchmarkInput> Select(Run run,BenchmarkFileRole role){
   if(!Current(run))return null;
   string selected=consent.Pick(role);
   if(!Current(run)||String.IsNullOrEmpty(selected))return null;
   if(!String.Equals(Path.GetExtension(selected),".gguf",StringComparison.OrdinalIgnoreCase))throw new IOException();
   ApprovedLocalFile local=new ApprovedLocalFile(selected,true,4,ModelChecksum.MaxBytes);
   try{
    // Open + pin metadata first; never read payload before the user approves
    // this specific opened file. The no-write handle is kept through handoff.
    if(!Current(run)||!consent.Confirm(role,local.PathName,local.Length,()=>Current(run))||!Current(run))return null;
    string digest;
    using(var c=CancellationTokenSource.CreateLinkedTokenSource(run.Cancel.Token)){
     c.CancelAfter(ModelChecksum.ReadDeadline);
     digest=await Task.Run(()=>local.ComputeModelChecksum(c.Token),c.Token);
    }
    if(!Current(run))return null;
    var pinned=new BenchmarkInput(local,digest);
    local=null;
    return pinned;
   }finally{if(local!=null)local.Dispose();}
  }
  BenchmarkStage Finish(Run run,BenchmarkStage outcome,BenchmarkRunProof proof){
   bool owner=OwnerCurrent();
   lock(sync){
    // Seal against new legs before checking the shared gate's retirement proof.
    run.Transaction.Revoke();
    if((proof!=BenchmarkRunProof.RetiredWithoutResult&&proof!=BenchmarkRunProof.RetiredWithVerifiedResult)||!run.Transaction.SealedAndIdle){
     run.Quarantined=true;return BenchmarkStage.Quarantined;
    }
    try{
     if(run.B!=null)run.B.Dispose();
     if(run.A!=null)run.A.Dispose();
     if(!run.Transaction.Release())throw new IOException("Benchmark retirement not verified.");
    }catch{run.Quarantined=true;return BenchmarkStage.Quarantined;}
    bool revoked=!owner||run.Revoked||run.Cancel.IsCancellationRequested;
    active=null;run.Cancel.Dispose();
    return revoked?BenchmarkStage.Revoked:outcome;
   }
  }
 }
}
