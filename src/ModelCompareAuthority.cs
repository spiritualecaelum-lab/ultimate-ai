using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UltimateAI.Benchmark.Dormant {
 internal enum ModelEvidenceOrigin { LocalUserApprovedDigest }
 internal enum ConsentRole { CalibrationModel, ModelA, ModelB }
 internal sealed class ModelApproval {
  internal readonly ConsentRole Role;
  internal readonly long Bytes;
  internal readonly string Name;
  // This goes only to a future native consent surface, not WebView/export.
  internal ModelApproval(ConsentRole role,long bytes,string name){Role=role;Bytes=bytes;Name=name;}
 }
 internal interface ICpuModelRegistry {
  // Source/app-owned qualification for the exact local digest paired with the
  // pinned b13559/512/16 CPU recipe. Filename, magic and file size are insufficient.
  bool Qualified(string exactDigest,long bytes);
 }
 internal sealed class RuntimeQualification {
  internal readonly string ActualArchiveDigest,ActualCommit;
  internal readonly RunOrigin Origin;
  internal readonly bool VerifiedCpuClosure,ExactSourcePolicy,PretokenizedConsumesExactly;
  internal RuntimeQualification(string actualArchiveDigest,string actualCommit,RunOrigin origin,bool verifiedCpuClosure,bool exactSourcePolicy,bool pretokenizedConsumesExactly){
   ActualArchiveDigest=actualArchiveDigest;ActualCommit=actualCommit;Origin=origin;VerifiedCpuClosure=verifiedCpuClosure;
   ExactSourcePolicy=exactSourcePolicy;PretokenizedConsumesExactly=pretokenizedConsumesExactly;
  }
 }
 internal sealed class RetainedApprovedFile : IDisposable {
  readonly object sync=new object();
  readonly bool owns;
  ApprovedLocalFile file;
  int borrows;
  bool closing;
  internal RetainedApprovedFile(ApprovedLocalFile file,bool owns=true){this.file=file;this.owns=owns;}
  internal bool Current{get{lock(sync){return !closing&&file!=null;}}}
  internal T Use<T>(Func<ApprovedLocalFile,T> use){
   lock(sync){
    if(closing||file==null)throw new ObjectDisposedException("Approved Compare file");
    return use(file);
   }
  }
  internal IDisposable Borrow(){
   lock(sync){
    if(closing||file==null)throw new ObjectDisposedException("Approved Compare file");
    borrows++;return new Borrowed(this);
   }
  }
  sealed class Borrowed:IDisposable {
   RetainedApprovedFile owner;
   internal Borrowed(RetainedApprovedFile owner){this.owner=owner;}
   public void Dispose(){var current=Interlocked.Exchange(ref owner,null);if(current!=null)current.Return();}
  }
  void Return(){lock(sync){if(borrows>0)borrows--;TryClose();}}
  public void Dispose(){lock(sync){closing=true;TryClose();}}
  void TryClose(){
   if(closing&&borrows==0&&file!=null){
    var old=file;file=null;if(owns)old.Dispose();
   }
  }
 }
 internal sealed class AuthorityPackage : IDisposable {
  readonly RetainedApprovedFile archive;
  internal readonly PackageArtifact Artifact;
  AuthorityPackage(ApprovedLocalFile archive,string digest,RuntimeQualification q){
   this.archive=new RetainedApprovedFile(archive);
   Artifact=new PackageArtifact(digest,q.ActualCommit,this,q.Origin,q.VerifiedCpuClosure,q.ExactSourcePolicy,q.PretokenizedConsumesExactly);
  }
  internal static AuthorityPackage OpenPinned(string nativeArchive,RuntimeQualification q,CancellationToken cancel){
   return Open(nativeArchive,q,Recipe.Archive,RunOrigin.PublisherMatchedLocal,cancel);
  }
#if ULTIMATEAI_COMPARE_QA
  internal static AuthorityPackage OpenSynthetic(string path,RuntimeQualification q,string testExpected,CancellationToken cancel){
   return Open(path,q,testExpected,RunOrigin.Synthetic,cancel);
  }
#endif
  static AuthorityPackage Open(string path,RuntimeQualification q,string expected,RunOrigin origin,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   if(q==null||q.Origin!=origin||q.ActualCommit!=Recipe.Commit||!q.VerifiedCpuClosure||!q.ExactSourcePolicy||
      !Digest.Valid(expected)||!Digest.Same(q.ActualArchiveDigest,expected))
    throw new IOException("The required local runtime package is not qualified.");
   if(!String.Equals(Path.GetExtension(path),".zip",StringComparison.OrdinalIgnoreCase))throw new IOException("Expected the pinned local runtime archive.");
   ApprovedLocalFile file=null;
   try{
    file=new ApprovedLocalFile(path,true,1,64L*1024*1024);
    using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
     deadline.CancelAfter(TimeSpan.FromSeconds(15));
     if(!Digest.Same(file.ComputeModelChecksum(deadline.Token),expected))throw new IOException("The local runtime archive does not match the pinned digest.");
    }
    cancel.ThrowIfCancellationRequested();
    // In QA the verified test archive is private proof; Recipe.Archive is
    // the software recipe identity only. Origin can never become VerifiedLocal.
    var result=new AuthorityPackage(file,Recipe.Archive,q);file=null;return result;
   }finally{if(file!=null)file.Dispose();}
  }
  internal bool Current{get{return archive.Current;}}
  internal IDisposable Borrow(){return archive.Borrow();}
  public void Dispose(){archive.Dispose();}
 }
 internal sealed class ApprovedModel : IDisposable {
  readonly RetainedApprovedFile source;
  readonly string physical;
  internal readonly ModelArtifact Artifact;
  internal readonly ModelEvidenceOrigin EvidenceOrigin=ModelEvidenceOrigin.LocalUserApprovedDigest;
  ApprovedModel(ApprovedLocalFile file,string identity,string digest,bool qualified,bool owns=true){
   source=new RetainedApprovedFile(file,owns);physical=identity;
   Artifact=new ModelArtifact(digest,file.Length,this,true,true,true,qualified);
  }
  internal static ApprovedModel FromController(BenchmarkInput input,ICpuModelRegistry allowed){
   if(input==null||allowed==null||!allowed.Qualified(input.Digest,input.Bytes))throw new IOException("Unqualified Benchmark input.");
   var held=input.HeldFile;
   if(!held.CompareHasGgufHeader())throw new IOException("Not a recognized GGUF.");
   return new ApprovedModel(held,held.ComparePhysicalIdentity(),input.Digest,true,false);
  }
  internal static ApprovedModel Open(string selected,ConsentRole role,Func<ModelApproval,bool> confirm,Func<bool> current,ICpuModelRegistry local,CancellationToken cancel){
   if(confirm==null||current==null||local==null)throw new ArgumentNullException();
   cancel.ThrowIfCancellationRequested();if(!current())return null;
   // Securely open and hold before consent, but do not read payload or hash
   // before explicit approval. .gguf selects file type only, not a publisher.
   if(!String.Equals(Path.GetExtension(selected),".gguf",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a supported local GGUF.");
   ApprovedLocalFile file=null;
   try{
    file=new ApprovedLocalFile(selected,true,4,Recipe.MaxFileBytes);
    string identity=file.ComparePhysicalIdentity();
    if(!current()||!confirm(new ModelApproval(role,file.Length,Path.GetFileName(file.PathName)))||!current())return null;
    cancel.ThrowIfCancellationRequested();
    if(!file.CompareHasGgufHeader())throw new IOException("The approved file is not a recognizable GGUF.");
    string digest;
    using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
     deadline.CancelAfter(TimeSpan.FromSeconds(90));digest=file.ComputeModelChecksum(deadline.Token);
    }
    cancel.ThrowIfCancellationRequested();
    if(!current()||!String.Equals(identity,file.ComparePhysicalIdentity(),StringComparison.Ordinal))return null;
    bool qualified=local.Qualified(digest,file.Length);
    var result=new ApprovedModel(file,identity,digest,qualified);file=null;return result;
   }finally{if(file!=null)file.Dispose();}
  }
  internal bool Current{get{
   try{return source.Current&&source.Use(file=>String.Equals(physical,file.ComparePhysicalIdentity(),StringComparison.Ordinal));}
   catch(IOException){return false;}catch(ObjectDisposedException){return false;}
  }}
  internal IDisposable Borrow(){return source.Borrow();}
  internal string NativePath{
   get{if(!Current)throw new IOException("Model file approval expired.");return source.Use(file=>file.PathName);}
  }
  internal bool SamePhysical(ApprovedModel other){
   return other!=null&&Current&&other.Current&&String.Equals(physical,other.physical,StringComparison.Ordinal);
  }
  public void Dispose(){source.Dispose();}
 }
 internal static class Digest {
  internal static bool Valid(string x){
   if(x==null||x.Length!=64)return false;
   foreach(char c in x)if(!(c>='0'&&c<='9')&&!(c>='A'&&c<='F')&&!(c>='a'&&c<='f'))return false;
   return true;
  }
  internal static bool Same(string a,string b){return Valid(a)&&Valid(b)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 }
 internal interface IScratchCustody : IDisposable { bool IsCurrent {get;} }
 internal sealed class ScratchAuthority {
  internal readonly object RuntimePin;
  internal readonly string Root,Working,PrivateKeyPath,OneUseBearer;
  internal readonly int Port;
  internal readonly Func<int,int,bool> ListenerOwned;
  readonly IScratchCustody owner;
  readonly Func<bool> scope;
  internal bool Current(){return scope()&&owner.IsCurrent;}
  internal void ReleaseScratch(){owner.Dispose();}
  internal readonly long Revision;
  // Typed result of a native private-scope provider. Caller must hold a
  // publisher-verified runtime copy and private ephemeral key/port. No UI text.
  internal ScratchAuthority(object runtimePin,string root,string work,string privateKeyPath,string bearer,int port,
   Func<int,int,bool> listenerOwned,IScratchCustody custody,Func<bool> current,long revision){
   if(runtimePin==null||!ControlledProcessInput.Beneath(root,work)||!ControlledProcessInput.Beneath(root,privateKeyPath)||
      !Digest.Valid(bearer)||port<1||port>65535||listenerOwned==null||custody==null||current==null||revision<=0)throw new ArgumentException();
   RuntimePin=runtimePin;Root=root;Working=work;PrivateKeyPath=privateKeyPath;OneUseBearer=bearer.ToLowerInvariant();Port=port;ListenerOwned=listenerOwned;owner=custody;scope=current;Revision=revision;
  }
 }
 internal interface IPrivateScratchAuthority { ScratchAuthority Prepare(AuthorityPackage package); }
 internal sealed class NativeAuthorityFactory : INativeFactory {
  readonly AuthorityPackage approvedPackage;
  readonly ApprovedModel modelA,modelB;
  readonly Func<bool> scope;
  readonly IPrivateScratchAuthority scratch;
  readonly object prepareSync=new object();
  PreparedAssets pending;
  internal NativeAuthorityFactory(AuthorityPackage package,ApprovedModel modelA,ApprovedModel modelB,Func<bool> scope,IPrivateScratchAuthority scratch){
   if(package==null||modelA==null||modelB==null||scope==null||scratch==null)throw new ArgumentNullException();
   approvedPackage=package;this.modelA=modelA;this.modelB=modelB;this.scope=scope;this.scratch=scratch;
  }
  public IWorker Prepare(PackageArtifact package,ModelArtifact model){return PrepareCore(package,model,false);}
  internal IWorker PrepareDiagnostic(AuthorityPackage package,ApprovedModel model,PinnedBenchmarkPair qualifiedPair){
   if(package==null||model==null||package.Artifact.Origin!=RunOrigin.PublisherMatchedLocal||
      !Object.ReferenceEquals(approvedPackage,package)||!Object.ReferenceEquals(modelA,model)||!Object.ReferenceEquals(modelB,model)||
      qualifiedPair==null||!qualifiedPair.IsFirstDiagnosticModel(model.Artifact)||package.Artifact.PretokenizedConsumesExactly)
    throw new IOException("The exact first model of the qualified pair is required for this diagnostic.");
   return PrepareCore(package.Artifact,model.Artifact,true);
  }
  IWorker PrepareCore(PackageArtifact package,ModelArtifact model,bool diagnostic){
   var selected=Object.ReferenceEquals(model,modelA.Artifact)?modelA:Object.ReferenceEquals(model,modelB.Artifact)?modelB:null;
   if(!scope()||!approvedPackage.Current||!Object.ReferenceEquals(approvedPackage.Artifact,package)||selected==null||!selected.Current||
      !model.CpuFitQualified||(!diagnostic&&!package.PretokenizedConsumesExactly))throw new IOException("The approved calibration state is no longer current.");
   lock(prepareSync){
   if(pending!=null)throw new IOException("Previous no-launch compute custody remains quarantined.");
   pending=new PreparedAssets();
   var assets=pending;
   try{
    assets.PinPackage(approvedPackage);assets.PinModel(selected);
    assets.Scratch=scratch.Prepare(approvedPackage);
    var prepared=assets.Scratch;
    if(prepared==null||!Object.ReferenceEquals(prepared.RuntimePin,approvedPackage)||!scope()||!selected.Current||!prepared.Current())
     throw new IOException("Cannot verify the exact isolated runtime preparation.");
    assets.PinInputs(approvedPackage,()=>scope()&&selected.Current&&prepared.Current());
    var native=new NativeOptions(prepared.Port,selected.NativePath,prepared.PrivateKeyPath);
    var launch=new LaunchProof(package.HeldIdentity,model.HeldIdentity,new object(),prepared.Port,selected.NativePath,prepared.PrivateKeyPath,native.Argv);
    var owned=new PreparedNativeJob(prepared.Root,prepared.Working,native,launch,prepared.OneUseBearer,prepared.ListenerOwned,assets,
     ()=>scope()&&approvedPackage.Current&&selected.Current);
    var worker=new OwnedCpuWorker(owned);
    pending=null;return worker;
   }catch{
    assets.Dispose();
    pending=null;throw;
   }
   }
  }
  internal bool RetryNoLaunchCleanup(){
   lock(prepareSync){
    if(pending==null)return true;
    try{pending.Dispose();pending=null;return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
   }
  }
  // One explicit owner rather than three independent closure aliases. A
  // failed cleanup after attempted launch retains leases and the retry owner.
  sealed class PreparedAssets:IScratchCustody {
   IDisposable package,model;
   VerifiedScratchInputs files;
   internal ScratchAuthority Scratch;
   public bool IsCurrent{get{return Scratch!=null&&files!=null&&files.Current&&Scratch.Current();}}
   internal void PinPackage(AuthorityPackage p){package=p.Borrow();}
   internal void PinModel(ApprovedModel m){model=m.Borrow();}
   internal void PinInputs(AuthorityPackage p,Func<bool> current){files=VerifiedScratchInputs.Open(Scratch,p,current);}
   public void Dispose(){
    if(files!=null){files.Dispose();files=null;}
    if(Scratch!=null){Scratch.ReleaseScratch();Scratch=null;}
    if(model!=null){model.Dispose();model=null;}
    if(package!=null){package.Dispose();package=null;}
   }
  }
 }
 internal static class CompareAuthority {
  // Selection/approval objects are caller-owned and retained through native
  // closure. This method never opens the picker or fabricates consent.
  internal static State Check(AuthorityPackage package,ApprovedModel a,ApprovedModel b,RunMode mode){
   if(package==null||!package.Current)return State.PackageUnverified;
   if(a==null||b==null||!a.Current||!b.Current)return State.ModelUnverified;
   if(mode==RunMode.CompareAB&&a.SamePhysical(b))return State.NeedsSecondModel;
   return Recipe.CheckPair(package.Artifact,a.Artifact,b.Artifact,mode);
  }
  internal static Task<Result> RunApproved(Runner runner,AuthorityPackage package,ApprovedModel a,ApprovedModel b,RunMode mode,Func<bool> scope,CancellationToken token){
   if(runner==null||scope==null)throw new ArgumentNullException();
   var state=Check(package,a,b,mode);
   if(state!=State.Ok)return Task.FromResult(new Result(state));
   return runner.Run(package.Artifact,a.Artifact,b.Artifact,mode,()=>scope()&&package.Current&&a.Current&&b.Current,token);
  }
 }
}
