using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using UltimateAI.Benchmark;
namespace UltimateAI.Benchmark.Dormant {
 internal enum CapabilityVerdict { NotArmed, Busy, LaunchIdentity, Readiness, BuildSlotContext, TokenArray, Terminal, InputCounts, AppliedSettings, WireInputUnproven, SourceBackedVectorAndReportedLength, Stale, Cancelled, Quarantined }
 internal sealed class DiagnosticCapability {
  // Never a Compare Result, never contain metrics/prompt/tokens/identity.
  internal static CapabilityVerdict Classify(Dictionary<string,object> json,CompletionVector intended,CompletionVector carried){
   if(json==null||intended==null)return CapabilityVerdict.Terminal;
   if(!ReferenceEquals(intended,carried))return CapabilityVerdict.WireInputUnproven;
   var ordinary=Returns.Completed(json,intended.Count,Phase.ACold,0,new List<Row>());
   if(ordinary==State.InputDrift)return CapabilityVerdict.InputCounts;
   if(ordinary==State.RecipeDrift)return CapabilityVerdict.AppliedSettings;
   if(ordinary!=State.Ok)return CapabilityVerdict.Terminal;
   return CapabilityVerdict.SourceBackedVectorAndReportedLength;
  }
  readonly ComputeQueueSeam lane;
  readonly Func<IWorker> prepare;
  readonly Func<bool> scope;
  IWorker retained;
  internal SettingsFaults SettingsDiscrepancies{get;private set;}
  internal DiagnosticCapability(ComputeQueueSeam lane,Func<IWorker> prepare,Func<bool> scope){
   if(lane==null||prepare==null||scope==null)throw new ArgumentNullException("lane");
   this.lane=lane;this.prepare=prepare;this.scope=scope;
  }
  internal async Task<CapabilityVerdict> Probe(PackageArtifact package,ModelArtifact model,CancellationToken cancel){
   if(retained!=null)return CapabilityVerdict.Quarantined;
   if(!scope()||cancel.IsCancellationRequested)return CapabilityVerdict.NotArmed;
   var claim=lane.TryOpenBenchmark();if(claim==null)return CapabilityVerdict.Busy;
   var result=CapabilityVerdict.Readiness;
   using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
    deadline.CancelAfter(TimeSpan.FromSeconds(50));
    using(deadline.Token.Register(()=>lane.Stop(claim))){
     try{
      retained=prepare();
      result=await Inspect(retained,claim,package,model,deadline.Token).ConfigureAwait(false);
     }catch(OperationCanceledException){result=CapabilityVerdict.Cancelled;}
      catch(Exception){result=CapabilityVerdict.Readiness;}
    }
   }
   bool ceased=false;
   try{
    ceased=retained==null||await Task.Run(()=>retained.RetireVerified(TimeSpan.FromSeconds(4))).ConfigureAwait(false);
    if(ceased&&retained!=null)retained.Dispose();
   }catch(Exception){ceased=false;}
   if(!lane.FinishLocalText(claim,()=>ceased)||!lane.EndBenchmark(claim))return CapabilityVerdict.Quarantined;
   retained=null;
   return cancel.IsCancellationRequested?CapabilityVerdict.Cancelled:!scope()?CapabilityVerdict.Stale:result;
  }
  async Task<CapabilityVerdict> Inspect(IWorker worker,ComputeQueueSeam.Run lease,PackageArtifact p,ModelArtifact m,CancellationToken cancel){
   if(!scope()||cancel.IsCancellationRequested||worker==null)return CapabilityVerdict.NotArmed;
   var opened=worker.Start();
   if(opened==null||!ReferenceEquals(opened.Package,p.HeldIdentity)||!ReferenceEquals(opened.Model,m.HeldIdentity)||
      !opened.FullArgvVerified||!opened.ScratchOnly||!opened.EnvironmentVerified||!opened.CpuSourceInvariantQualified||
      !Runner.ExactArgv(opened))return CapabilityVerdict.LaunchIdentity;
   Func<bool> live=()=>scope()&&!cancel.IsCancellationRequested&&lane.CanSendText(lease,opened.Port,opened.Pid,worker.Alive,worker.OwnsLoopbackListener);
   Func<EngineRoute,object,Task<Reply>> call=async (route,arg)=>{
    var challenge=new object();var r=await worker.LocalRequest(route,arg,challenge,live,cancel).ConfigureAwait(false);
    return r!=null&&ReferenceEquals(r.Worker,opened.Worker)&&ReferenceEquals(r.Request,challenge)&&r.StatusCode==200&&live()?r:null;
   };
   var wait=Stopwatch.StartNew();
   do{
    cancel.ThrowIfCancellationRequested();if(!scope()||!worker.Alive())return CapabilityVerdict.Readiness;
    if(await call(EngineRoute.Health,null).ConfigureAwait(false)!=null)break;
    await Task.Delay(150,cancel).ConfigureAwait(false);
   }while(wait.Elapsed<TimeSpan.FromSeconds(25));
   if(wait.Elapsed>=TimeSpan.FromSeconds(25))return CapabilityVerdict.Readiness;
   var props=await call(EngineRoute.Properties,null).ConfigureAwait(false);
   if(props==null||!Returns.PropProfile(props.Json))return CapabilityVerdict.BuildSlotContext;
   var tokenReply=await call(EngineRoute.Tokenize,Recipe.TokenizeRequest()).ConfigureAwait(false);
   var ids=tokenReply==null?null:Returns.Tokens(tokenReply.Json);
   if(ids==null)return CapabilityVerdict.TokenArray;
   var vector=Recipe.CompletionRequest(ids);
   var complete=await call(EngineRoute.Completion,vector).ConfigureAwait(false);
   var outcome=Classify(complete==null?null:complete.Json,vector,complete==null?null:complete.WiredVector);
   if(outcome==CapabilityVerdict.AppliedSettings)SettingsDiscrepancies=Returns.CompletionFaults(complete.Json);
   return outcome;
  }
 }
}
