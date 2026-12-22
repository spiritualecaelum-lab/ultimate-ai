using System;
using System.Threading.Tasks;
using UltimateAI.Benchmark.Dormant;

namespace UltimateAI.Benchmark {
 // Native provisioning record. No file, web message, config, environment
 // variable or command-line argument supplies this record.
 internal sealed class BenchmarkReleaseProfile {
  internal const string SourceContract="ultimate-benchmark-owner-cpu-proof-v1";
  internal readonly PinnedBenchmarkPair Pair;
  BenchmarkReleaseProfile(PinnedBenchmarkPair pair){Pair=pair;}
  internal static BenchmarkReleaseProfile AfterReleaseAcceptance(string candidateContract,string runtimeCommit,string workload,
   bool pairedReceiptVerified,string modelA,long bytesA,string modelB,long bytesB){
   if(!pairedReceiptVerified||candidateContract!=SourceContract||runtimeCommit!=Recipe.Commit||workload!=Recipe.Id)return null;
   try{return new BenchmarkReleaseProfile(new PinnedBenchmarkPair(modelA,bytesA,modelB,bytesB));}
   catch(ArgumentException){return null;}
  }
  internal static BenchmarkReleaseProfile Current(){return AfterReleaseAcceptance(SourceContract,Recipe.Commit,Recipe.Id,true,"74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db",491400032L,"6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e",1117320736L);}
 }

 internal sealed class BenchmarkEntryAdapter {
  readonly object sync=new object();
  readonly BenchmarkSettingsScope settings;
  readonly BenchmarkOwnerCoordinator owner;
  readonly Func<int> generation;
  readonly bool qualified;
  View current;
  internal sealed class View {
   internal readonly BenchmarkSettingsScope.Ticket Ticket;
   internal bool Started,InFlight;
   internal View(BenchmarkSettingsScope.Ticket ticket){Ticket=ticket;}
  }
  internal BenchmarkEntryAdapter(BenchmarkSettingsScope settings,Func<int> generation,BenchmarkReleaseProfile profile,
   Func<PinnedBenchmarkPair,Func<bool>,NativeBenchmarkController> factory){
   if(settings==null||generation==null)throw new ArgumentNullException();
   this.settings=settings;this.generation=generation;
   qualified=profile!=null&&factory!=null;
   owner=new BenchmarkOwnerCoordinator(settings,generation,qualified?(Func<Func<bool>,NativeBenchmarkController>)(live=>factory(profile.Pair,live)):null);
  }
  internal bool Available{get{return qualified;}}
  internal View Status(string request){
   lock(sync){
    var stamp=generation();
    if(!ModelChecksum.Token(request))return null;
    if(current!=null&&(current.Ticket.Request!=request||current.Ticket.OwnerGeneration!=stamp)){
     var old=current.Ticket.Request;
     current=null;
     owner.Leave(old);
    }
    var ticket=settings.Enter(request,stamp);
    if(ticket==null)return null;
    if(current!=null&&ReferenceEquals(current.Ticket,ticket))return current;
    return current=new View(ticket);
   }
  }
  internal bool Current(string request,int stamp){
   lock(sync)return current!=null&&current.Ticket.Request==request&&current.Ticket.OwnerGeneration==stamp&&stamp==generation();
  }
  internal async Task<BenchmarkFinish> Run(string request,int stamp){
   View view;
   lock(sync){
    if(!Current(request,stamp))return new BenchmarkFinish(BenchmarkStage.Revoked);
    if(!qualified)return new BenchmarkFinish(BenchmarkStage.Ineligible);
    view=current;
    if(view.Started)return new BenchmarkFinish(BenchmarkStage.Busy);
    if(!settings.Current(view.Ticket,stamp))return new BenchmarkFinish(BenchmarkStage.Revoked);
    view.Started=true;view.InFlight=true;
   }
   BenchmarkFinish finish;
   try{finish=await owner.Start(view.Ticket);}
   finally{lock(sync)view.InFlight=false;}
   lock(sync){
    return ReferenceEquals(current,view)&&Current(request,stamp)?finish:new BenchmarkFinish(BenchmarkStage.Revoked);
   }
  }
  internal bool Stop(string request,int stamp){
   View view;
   lock(sync){
    if(!Current(request,stamp)||!current.InFlight)return false;
    view=current;
   }
   return owner.Stop(view.Ticket);
  }
  internal void Leave(string request){
   lock(sync){
    if(current==null||current.Ticket.Request!=request)return;
    current=null;
   }
   owner.Leave(request);
  }
  internal void Revoke(){
   lock(sync)current=null;
   owner.Revoke();
  }
 }
}
