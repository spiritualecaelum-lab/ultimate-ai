using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UltimateAI.Benchmark.Dormant;

namespace UltimateAI.Benchmark {
 // Provisioned only by trusted app code after approval and real pair evidence.
 // No public factory, default digests, config/CLI enable flag or remote assets.
 internal sealed class PinnedBenchmarkPair : ICpuModelRegistry {
  readonly string first,second;
  readonly long firstBytes,secondBytes;
  internal ulong NeededBytes{get{return (ulong)Math.Max(firstBytes,secondBytes)+PinnedBenchmarkExecution.MemoryFloor;}}
  internal PinnedBenchmarkPair(string first,long firstBytes,string second,long secondBytes){
   if(!Digest.Valid(first)||!Digest.Valid(second)||Digest.Same(first,second)||firstBytes<4||secondBytes<4||
      firstBytes>Recipe.MaxFileBytes||secondBytes>Recipe.MaxFileBytes)throw new ArgumentException("Expected two separately validated CPU model identities.");
   this.first=first;this.firstBytes=firstBytes;this.second=second;this.secondBytes=secondBytes;
  }
  internal bool Matches(BenchmarkInput a,BenchmarkInput b){
   return a!=null&&b!=null&&Digest.Same(first,a.Digest)&&a.Bytes==firstBytes&&Digest.Same(second,b.Digest)&&b.Bytes==secondBytes;
  }
  internal bool IsFirstDiagnosticModel(ModelArtifact model){
   return model!=null&&Digest.Same(first,model.VersionKey)&&model.Bytes==firstBytes;
  }
  public bool Qualified(string digest,long bytes){
   return (Digest.Same(first,digest)&&bytes==firstBytes)||(Digest.Same(second,digest)&&bytes==secondBytes);
  }
 }

 internal sealed class PinnedBenchmarkExecution : IBenchmarkExecution {
  internal const ulong MemoryFloor=3UL*1024*1024*1024;
  readonly string archive,parent;
  readonly PinnedBenchmarkPair allowed;
  RunOwnership retained;
  internal PinnedBenchmarkExecution(PinnedBenchmarkPair allowed,string localJarvisAiRoot,string userApprovedPrivateScratchParent){
   if(allowed==null||!ControlledProcessInput.NormalLocalPath(localJarvisAiRoot)||
      !ControlledProcessInput.NormalLocalPath(userApprovedPrivateScratchParent)||
      userApprovedPrivateScratchParent==Path.GetPathRoot(userApprovedPrivateScratchParent))throw new ArgumentException("Expected native benchmark roots.");
   this.allowed=allowed;parent=userApprovedPrivateScratchParent;
   archive=Path.Combine(localJarvisAiRoot,"llama-b13559-bin-win-cpu-x64.zip");
  }
  public async Task<BenchmarkExecutionResult> Execute(ComputeQueueSeam workers,BenchmarkInput a,BenchmarkInput b,Func<bool> current,CancellationToken cancel){
   if(workers==null||current==null)throw new ArgumentNullException();
   if(retained!=null)return BenchmarkExecutionResult.Unknown();
   if(!current()||cancel.IsCancellationRequested||!allowed.Matches(a,b)||Available()<allowed.NeededBytes)
    return BenchmarkExecutionResult.Retired();
   var owner=new RunOwnership(workers,archive,parent,allowed);
   retained=owner;
   var result=await Task.Run(()=>owner.Run(a,b,current,cancel)).ConfigureAwait(false);
   if(result.Proof!=BenchmarkRunProof.Unknown)retained=null;
   return result;
  }

  sealed class RunOwnership {
   readonly ComputeQueueSeam workers;
   readonly string archive,parent;
   readonly PinnedBenchmarkPair allowed;
   ApprovedModel a,b;
   AuthorityPackage prePackage,pairPackage;
   LocalCpuArchive preArchive,pairArchive;
   WindowsPrivateScratchProvider preScratch,pairScratch;
   NativeAuthorityFactory preFactory,pairFactory;
   DiagnosticCapability probe;
   Runner runner;
   bool uncertain;
   internal RunOwnership(ComputeQueueSeam workers,string archive,string parent,PinnedBenchmarkPair allowed){
    this.workers=workers;this.archive=archive;this.parent=parent;this.allowed=allowed;
   }
   internal async Task<BenchmarkExecutionResult> Run(BenchmarkInput left,BenchmarkInput right,Func<bool> owner,CancellationToken cancel){
    Func<bool> scope=()=>owner()&&!cancel.IsCancellationRequested&&Available()>=MemoryFloor;
    BenchmarkReceipt receipt=null;
    try{
     if(!scope())return BenchmarkExecutionResult.Retired();
     a=ApprovedModel.FromController(left,allowed);
     b=ApprovedModel.FromController(right,allowed);
     if(!a.SamePhysical(b)&&scope()){
      var q=new RuntimeQualification(Recipe.Archive,Recipe.Commit,RunOrigin.PublisherMatchedLocal,true,true,false);
      prePackage=AuthorityPackage.OpenPinned(archive,q,cancel);
      preArchive=LocalCpuArchive.VerifyCanonicalPublisherLayout(prePackage,archive,scope,cancel);
      preScratch=new WindowsPrivateScratchProvider(parent,1,v=>v==1&&scope(),preArchive.Open,PrivateWindowsPeer.PickOnce(),PrivateWindowsPeer.ListenerOwned);
      preFactory=new NativeAuthorityFactory(prePackage,a,a,scope,preScratch);
      probe=new DiagnosticCapability(workers,()=>preFactory.PrepareDiagnostic(prePackage,a,allowed),scope);
      uncertain=true;
      var capability=await probe.Probe(prePackage.Artifact,a.Artifact,cancel).ConfigureAwait(false);
      uncertain=capability==CapabilityVerdict.Quarantined;
      if(!uncertain&&scope()&&Available()>=allowed.NeededBytes&&capability==CapabilityVerdict.SourceBackedVectorAndReportedLength&&
         preFactory.RetryNoLaunchCleanup()&&preScratch.RetryNoLaunchCleanup()){
       var qualified=new RuntimeQualification(Recipe.Archive,Recipe.Commit,RunOrigin.PublisherMatchedLocal,true,true,true);
       pairPackage=AuthorityPackage.OpenPinned(archive,qualified,cancel);
       pairArchive=LocalCpuArchive.VerifyCanonicalPublisherLayout(pairPackage,archive,scope,cancel);
       pairScratch=new WindowsPrivateScratchProvider(parent,2,v=>v==2&&scope(),pairArchive.Open,PrivateWindowsPeer.PickOnce(),PrivateWindowsPeer.ListenerOwned);
       pairFactory=new NativeAuthorityFactory(pairPackage,a,b,scope,pairScratch);
       runner=new Runner(workers,pairFactory);
       uncertain=true;
       var result=await CompareAuthority.RunApproved(runner,pairPackage,a,b,RunMode.CompareAB,scope,cancel).ConfigureAwait(false);
       uncertain=result.Status==State.Quarantined;
       if(!uncertain&&scope())receipt=BenchmarkReceipt.FromNative(result);
      }
     }
    }catch(Exception){receipt=null;}
    if(!CloseVerified())return BenchmarkExecutionResult.Unknown();
    return receipt!=null&&scope()?BenchmarkExecutionResult.Verified(receipt):BenchmarkExecutionResult.Retired();
   }
   bool CloseVerified(){
    if(uncertain)return false;
    try{
     if((preFactory!=null&&!preFactory.RetryNoLaunchCleanup())||(preScratch!=null&&!preScratch.RetryNoLaunchCleanup())||
        (pairFactory!=null&&!pairFactory.RetryNoLaunchCleanup())||(pairScratch!=null&&!pairScratch.RetryNoLaunchCleanup()))return false;
     if(pairArchive!=null)pairArchive.Dispose();
     if(preArchive!=null)preArchive.Dispose();
     if(b!=null)b.Dispose();
     if(a!=null)a.Dispose();
     if(pairPackage!=null)pairPackage.Dispose();
     if(prePackage!=null)prePackage.Dispose();
     return true;
    }catch(Exception){return false;}
   }
  }
  static ulong Available(){
   var memory=new MemoryInfo();memory.Size=(uint)Marshal.SizeOf(typeof(MemoryInfo));
   return GlobalMemoryStatusEx(ref memory)?memory.Available:0;
  }
  [StructLayout(LayoutKind.Sequential)]struct MemoryInfo{
   internal uint Size,Load;internal ulong Phys,Available,TotalPage,AvailablePage,Virtual,AvailableVirtual,Extended;
  }
  [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryInfo memory);
 }
}
