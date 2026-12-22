using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UltimateAI.Benchmark;

namespace UltimateAI.Benchmark.Dormant {
 internal enum RunMode { CalibrationAA, CompareAB }
 internal enum RunOrigin { Synthetic, PublisherMatchedLocal }
 internal enum State { Ok, Busy, Cancelled, Stale, PackageUnverified, ModelUnverified, ModelTooLarge, NeedsSecondModel, PromptSemanticsUnverified, LaunchDrift, InputDrift, RecipeDrift, RequestFailed, Quarantined }
 internal enum Phase { ACold, AWarm, BCold, BWarm }
 internal enum EngineRoute { Health, Properties, Tokenize, Completion }

 // These are native custody receipts, not IPC. A product caller must construct
 // them only from owner-approved pinned local handles and an audited launch path.
 internal sealed class ModelArtifact {
  internal readonly string VersionKey;
  internal readonly long Bytes;
  internal readonly object HeldIdentity;
  internal readonly bool PinVerified, LocalReadOnly, Supported, CpuFitQualified;
  internal ModelArtifact(string version,long bytes,object heldIdentity,bool pinVerified,bool localReadOnly,bool supported,bool cpuFitQualified){
   if(!Digest.Valid(version)||bytes<1||heldIdentity==null)throw new ArgumentException();
   VersionKey=version;Bytes=bytes;HeldIdentity=heldIdentity;PinVerified=pinVerified;LocalReadOnly=localReadOnly;Supported=supported;CpuFitQualified=cpuFitQualified;
  }
 }
 internal sealed class PackageArtifact {
  internal readonly string Digest,BuildCommit;
  internal readonly object HeldIdentity;
  internal readonly RunOrigin Origin;
  internal readonly bool VerifiedClosure, ExactSourcePolicy, PretokenizedConsumesExactly;
  internal PackageArtifact(string digest,string commit,object heldIdentity,RunOrigin origin,bool verifiedClosure,bool exactSourcePolicy,bool pretokenizedConsumesExactly){
   if(!UltimateAI.Benchmark.Dormant.Digest.Valid(digest)||commit!=Recipe.Commit||heldIdentity==null||
       (origin!=RunOrigin.Synthetic&&origin!=RunOrigin.PublisherMatchedLocal))throw new ArgumentException();
   Digest=digest;BuildCommit=commit;HeldIdentity=heldIdentity;Origin=origin;VerifiedClosure=verifiedClosure;ExactSourcePolicy=exactSourcePolicy;PretokenizedConsumesExactly=pretokenizedConsumesExactly;
  }
 }
 internal sealed class NativeOptions {
  internal readonly string[] Argv;
  internal readonly int Port;
  internal NativeOptions(int port,string model,string key){
   if(port<1||port>65535||String.IsNullOrEmpty(model)||String.IsNullOrEmpty(key))throw new ArgumentException();
   Port=port;
   Argv=new[]{"--offline","--host","127.0.0.1","--port",port.ToString(System.Globalization.CultureInfo.InvariantCulture),"--api-key-file",key,"-m",model,
     "--device","none","-ngl","0","--no-kv-offload","--fit","off","--load-mode","mmap","--lazy-mode","off","--no-warmup",
     "-t","2","-tb","2","-b","32","-ub","32","-c","512","-np","1","--reasoning","off","--spec-type","none","--no-webui","--no-slots"};
  }
 }
 internal static class Recipe {
  internal const string Id="b13559-cpu-512-16-pinned-v1";
  internal const string Archive="12006875947be52fd210d0b764162e86838ad7624d6e837f9978f5da8a8c8344";
  internal const string Commit="6a72ead8115d17ffe8d37bd32d49cd1135548f96";
  internal const string FixedText="Continue in plain text: 17 plus 25 is";
  internal const long MaxFileBytes=6L*1024*1024*1024;
  internal static State CheckPair(PackageArtifact p,ModelArtifact a,ModelArtifact b,RunMode mode){
   if(p==null||p.HeldIdentity==null||!p.VerifiedClosure||!p.ExactSourcePolicy||
     !String.Equals(p.Digest,Archive,StringComparison.OrdinalIgnoreCase)||p.BuildCommit!=Commit||(p.Origin!=RunOrigin.Synthetic&&p.Origin!=RunOrigin.PublisherMatchedLocal))return State.PackageUnverified;
   if(!p.PretokenizedConsumesExactly)return State.PromptSemanticsUnverified;
   if(!Known(a)||!Known(b))return State.ModelUnverified;
   if(a.Bytes>MaxFileBytes||b.Bytes>MaxFileBytes)return State.ModelTooLarge;
   bool same=String.Equals(a.VersionKey,b.VersionKey,StringComparison.Ordinal);
   if(mode==RunMode.CompareAB&&(same||Object.ReferenceEquals(a.HeldIdentity,b.HeldIdentity)))return State.NeedsSecondModel;
   if(mode==RunMode.CalibrationAA&&(!same||!Object.ReferenceEquals(a.HeldIdentity,b.HeldIdentity)))return State.ModelUnverified;
   if(!a.CpuFitQualified||!b.CpuFitQualified)return State.ModelUnverified;
   return State.Ok;
  }
  static bool Known(ModelArtifact a){return a!=null&&a.HeldIdentity!=null&&a.PinVerified&&a.LocalReadOnly&&a.Supported&&a.Bytes>0&&!String.IsNullOrEmpty(a.VersionKey);}
  internal static object TokenizeRequest(){return new {content=FixedText,add_special=true,parse_special=false,with_pieces=false};}
  internal static CompletionVector CompletionRequest(int[] tokens){return new CompletionVector(tokens);}
 }
 internal sealed class LaunchProof {
  internal readonly object Package,Model,Worker;
  internal bool FullArgvVerified{get{return VerifiedActualArgv!=null;}}
  internal readonly bool ScratchOnly, EnvironmentVerified, CpuSourceInvariantQualified;
  internal readonly int Port;
  internal int Pid{get;private set;}
  internal readonly string NativeModelPath,NativeKeyPath;
  internal readonly string[] VerifiedActualArgv;
  internal LaunchProof(object package,object model,object worker,int port,string modelPath,string keyPath,string[] argv){
   if(package==null||model==null||worker==null||port<1||port>65535||!ControlledProcessInput.NormalLocalPath(modelPath)||
      !ControlledProcessInput.NormalLocalPath(keyPath)||argv==null)throw new ArgumentException();
   Package=package;Model=model;Worker=worker;Port=port;NativeModelPath=modelPath;NativeKeyPath=keyPath;
   VerifiedActualArgv=(string[])argv.Clone();
   // Only the private NativeAuthorityFactory constructs this from verified custody.
   ScratchOnly=true;EnvironmentVerified=true;CpuSourceInvariantQualified=true;
  }
  internal void BindPid(int pid){if(Pid!=0||pid<1)throw new InvalidOperationException("Invalid worker identity.");Pid=pid;}
 }
 internal sealed class Reply {
  // Witness is transport-owned, never parsed from HTTP JSON.
  internal readonly object Worker;
  internal readonly object Request;
  internal readonly int StatusCode;
  internal readonly Dictionary<string,object> Json;
  internal readonly CompletionVector WiredVector;
  internal Reply(object worker,object request,int status,Dictionary<string,object> json=null,CompletionVector wiredVector=null){
   if(worker==null||request==null||status<100||status>599||(status==200&&json==null))throw new ArgumentException();
   Worker=worker;Request=request;StatusCode=status;Json=json;WiredVector=wiredVector;
  }
 }
 internal interface IWorker : IDisposable {
  // These members refer to the same retained process and private scope.
  LaunchProof Start(); // factory prepares without executing before Start
  bool Alive();
  bool OwnsLoopbackListener(int port,int pid);
  // One fixed route over an established socket with exact accepted-peer PID;
  // native identity/lease check is invoked again immediately before sending.
  Task<Reply> LocalRequest(EngineRoute route,object body,object request,Func<bool> current,CancellationToken cancel);
  // Independent of request cancellation; retains job, scratch and model on false.
  bool RetireVerified(TimeSpan max);
 }
 internal interface INativeFactory { IWorker Prepare(PackageArtifact package,ModelArtifact model); }
 internal sealed class Row {
  public string phase {get;internal set;}
  public double? backendTokensPerSecond {get;internal set;}
  public double? individualBackendTokensPerSecond {get;internal set;}
  public int? reportedInputTokens {get;internal set;}
  public string inputEvidence {get;internal set;}
  public string throughputComparability {get;internal set;}
  public int? generatedTokens {get;internal set;}
  public double? firstVisibleTextMs {get;internal set;}
  public double? ttftMs {get;internal set;}
 }
 internal sealed class Result {
  internal readonly State Status;
  internal readonly Row[] Rows;
  internal readonly RunOrigin? Origin;
  internal Result(State state,Row[] rows=null,RunOrigin? origin=null){Status=state;Rows=rows;Origin=origin;}
 }
 internal sealed class Runner {
  readonly ComputeQueueSeam queue;
  readonly INativeFactory factory;
  int running;
  bool poisoned;
  IWorker retained;
#if ULTIMATEAI_COMPARE_LIVE_QA || ULTIMATEAI_COMPARE_PAIR_FIXTURE
  internal Phase? LastRequestedPhase{get;private set;}
#endif
  internal Runner(ComputeQueueSeam queue,INativeFactory factory){if(queue==null||factory==null)throw new ArgumentNullException();this.queue=queue;this.factory=factory;}
  internal async Task<Result> Run(PackageArtifact package,ModelArtifact a,ModelArtifact b,RunMode mode,Func<bool> scope,CancellationToken cancel){
   if(scope==null)throw new ArgumentNullException("scope");
   if(Interlocked.CompareExchange(ref running,1,0)!=0)return new Result(State.Busy);
   try{
    if(poisoned||retained!=null)return new Result(State.Quarantined);
    var eligibility=Recipe.CheckPair(package,a,b,mode);if(eligibility!=State.Ok)return new Result(eligibility);
    if(cancel.IsCancellationRequested)return new Result(State.Cancelled);
    if(!scope())return new Result(State.Stale);
    var run=queue.TryOpenBenchmark(); if(run==null)return new Result(State.Busy);
    var original=run; var outcome=State.Ok;var rows=new List<Row>(4);int[] firstTokens=null;
    using(var total=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
     total.CancelAfter(TimeSpan.FromSeconds(110));
     var ct=total.Token;
     using(ct.Register(()=>queue.Stop(original))){
      for(int leg=0;leg<2;leg++){
       if(leg==1){
        if(ct.IsCancellationRequested){outcome=State.Cancelled;break;}
        if(!scope()){outcome=State.Stale;break;}
        var next=queue.TryNextBenchmarkLeg(run);if(next==null){outcome=ct.IsCancellationRequested?State.Cancelled:State.Quarantined;break;}run=next;
       }
       IWorker worker=null;
#if ULTIMATEAI_COMPARE_LIVE_QA || ULTIMATEAI_COMPARE_PAIR_FIXTURE
       LastRequestedPhase=(Phase)(leg*2);
#endif
       ModelArtifact model=leg==0?a:b;
       try{
        if(ct.IsCancellationRequested)outcome=State.Cancelled;
        else if(!scope())outcome=State.Stale;
        else{
         worker=factory.Prepare(package,model);
         if(worker==null)outcome=State.RequestFailed;
         else{
          var part=await ExecuteLeg(worker,run,package,model,leg,mode,firstTokens,scope,rows,ct).ConfigureAwait(false);
          outcome=part.State;if(leg==0)firstTokens=part.Tokens;
         }
        }
       }catch(OperationCanceledException){outcome=State.Cancelled;}
        catch(Exception){outcome=State.RequestFailed;}
       bool certain=false;
       try{certain=worker==null||await Task.Run(()=>worker.RetireVerified(TimeSpan.FromSeconds(4))).ConfigureAwait(false);}
       catch(Exception){certain=false;}
       if(certain&&worker!=null){
        try{worker.Dispose();}catch(Exception){certain=false;}
       }
       if(!queue.FinishLocalText(run,()=>certain)){retained=worker;poisoned=true;outcome=State.Quarantined;}
       if(outcome!=State.Ok)break;
      }
     }
     if(!queue.EndBenchmark(run)){poisoned=true;return new Result(State.Quarantined);}
     if(outcome!=State.Ok)return new Result(outcome);
     if(ct.IsCancellationRequested)return new Result(State.Cancelled);
     if(!scope())return new Result(State.Stale);
     if(rows.Count!=4)return new Result(State.RequestFailed);
    Returns.MarkComparability(rows,mode,package.Origin);
    return new Result(State.Ok,rows.ToArray(),package.Origin);
    }
   }finally{Interlocked.Exchange(ref running,0);}
  }
  sealed class Leg {
   internal readonly State State;internal readonly int[] Tokens;
   internal Leg(State state,int[] tokens=null){State=state;Tokens=tokens;}
  }
  async Task<Leg> ExecuteLeg(IWorker worker,ComputeQueueSeam.Run lease,PackageArtifact p,ModelArtifact m,int leg,RunMode mode,int[] firstTokens,
   Func<bool> scope,List<Row> rows,CancellationToken ct){
   ct.ThrowIfCancellationRequested();if(!scope())return new Leg(State.Stale);
   var opened=worker.Start();
   if(opened==null||!Object.ReferenceEquals(opened.Package,p.HeldIdentity)||!Object.ReferenceEquals(opened.Model,m.HeldIdentity)||opened.Worker==null||
      !opened.FullArgvVerified||!opened.ScratchOnly||!opened.EnvironmentVerified||!opened.CpuSourceInvariantQualified||!ExactArgv(opened))return new Leg(State.LaunchDrift);
   Func<bool> current=()=>!ct.IsCancellationRequested&&scope()&&queue.CanSendText(lease,opened.Port,opened.Pid,worker.Alive,worker.OwnsLoopbackListener);
   object challenge=null;bool ready=false;
   var startup=System.Diagnostics.Stopwatch.StartNew();
   do{
    ct.ThrowIfCancellationRequested();if(!scope())return new Leg(State.Stale);
    challenge=new object();
    var health=await worker.LocalRequest(EngineRoute.Health,null,challenge,current,ct).ConfigureAwait(false);
    if(Good(health,opened,challenge,current)){ready=true;break;}
    if(health!=null&&(!Object.ReferenceEquals(health.Worker,opened.Worker)||!Object.ReferenceEquals(health.Request,challenge)||health.StatusCode!=503))
     return new Leg(Denial(ct,scope));
    await Task.Delay(150,ct).ConfigureAwait(false);
   }while(startup.Elapsed<TimeSpan.FromSeconds(25)&&worker.Alive());
   if(!ready)return new Leg(Denial(ct,scope));
   challenge=new object();
   var props=await worker.LocalRequest(EngineRoute.Properties,null,challenge,current,ct).ConfigureAwait(false);
   if(!Good(props,opened,challenge,current))return new Leg(Denial(ct,scope));
   if(!Returns.PropProfile(props.Json))return new Leg(State.LaunchDrift);
   challenge=new object();
   var input=await worker.LocalRequest(EngineRoute.Tokenize,Recipe.TokenizeRequest(),challenge,current,ct).ConfigureAwait(false);
   if(!Good(input,opened,challenge,current))return new Leg(Denial(ct,scope));
   var tokens=Returns.Tokens(input.Json);
   if(tokens==null||(leg==1&&(firstTokens==null||(mode==RunMode.CalibrationAA&&!Returns.EqualTokens(tokens,firstTokens)))))
    return new Leg(State.InputDrift);
   for(int part=0;part<2;part++){
#if ULTIMATEAI_COMPARE_LIVE_QA || ULTIMATEAI_COMPARE_PAIR_FIXTURE
    LastRequestedPhase=(Phase)(leg*2+part);
#endif
    if(ct.IsCancellationRequested)return new Leg(State.Cancelled);
    if(!scope())return new Leg(State.Stale);
    challenge=new object();
    var clock=System.Diagnostics.Stopwatch.StartNew();
    var vector=Recipe.CompletionRequest(tokens);
    var done=await worker.LocalRequest(EngineRoute.Completion,vector,challenge,current,ct).ConfigureAwait(false);
    if(!Good(done,opened,challenge,current))return new Leg(Denial(ct,scope));
    if(p.Origin==RunOrigin.PublisherMatchedLocal&&!ReferenceEquals(done.WiredVector,vector))return new Leg(State.InputDrift);
    var verdict=Returns.Completed(done.Json,tokens.Length,(Phase)(leg*2+part),clock.Elapsed.TotalMilliseconds,rows);
    if(verdict!=State.Ok)return new Leg(verdict);
   }
   return new Leg(State.Ok,tokens);
  }
  internal static bool ExactArgv(LaunchProof opened){
   if(opened.VerifiedActualArgv==null||!Path.IsPathRooted(opened.NativeModelPath??"")||!Path.IsPathRooted(opened.NativeKeyPath??""))return false;
   var expected=new NativeOptions(opened.Port,opened.NativeModelPath,opened.NativeKeyPath).Argv;
   if(expected.Length!=opened.VerifiedActualArgv.Length)return false;
   for(int i=0;i<expected.Length;i++)if(!String.Equals(expected[i],opened.VerifiedActualArgv[i],StringComparison.Ordinal))return false;
   return true;
  }
  static bool Good(Reply r,LaunchProof opened,object challenge,Func<bool> current){
   return r!=null&&r.StatusCode==200&&Object.ReferenceEquals(r.Worker,opened.Worker)&&Object.ReferenceEquals(r.Request,challenge)&&current();
  }
  static State Denial(CancellationToken ct,Func<bool> scope){return ct.IsCancellationRequested?State.Cancelled:!scope()?State.Stale:State.RequestFailed;}
 }
}
