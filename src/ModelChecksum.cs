using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

internal static class ModelChecksum {
 internal const long MaxBytes=16L*1024*1024*1024;
 internal static readonly TimeSpan ReadDeadline=TimeSpan.FromSeconds(90);
 internal static bool Token(string id){
  if(id==null||id.Length!=32)return false;
  foreach(char c in id)if(!(c>='0'&&c<='9')&&!(c>='a'&&c<='f'))return false;
  return true;
 }
 internal static bool Supported(string path){
  string ext=Path.GetExtension(path);
  return String.Equals(ext,".gguf",StringComparison.OrdinalIgnoreCase)||String.Equals(ext,".safetensors",StringComparison.OrdinalIgnoreCase);
 }
 internal static string HashStream(Stream source,long expected,CancellationToken cancel){
  if(source==null||!source.CanRead||expected<1||expected>MaxBytes)throw new IOException("Unable to hash an unsupported local file.");
  var buffer=new byte[1024*1024];
  using(var sha=SHA256.Create()){
   long count=0;
   while(count<expected){
    cancel.ThrowIfCancellationRequested();
    int n=source.Read(buffer,0,(int)Math.Min(buffer.Length,expected-count));
    if(n<=0)throw new IOException("Local file ended early.");
    sha.TransformBlock(buffer,0,n,buffer,0);count+=n;
   }
   cancel.ThrowIfCancellationRequested();
   if(source.ReadByte()!=-1)throw new IOException("Local file length changed.");
   sha.TransformFinalBlock(buffer,0,0);
   cancel.ThrowIfCancellationRequested();
   return BitConverter.ToString(sha.Hash).Replace("-","");
  }
 }
}

// UI-thread-owned, per-window ledger. No digest is stored here.
internal sealed class ModelChecksumSession {
 internal sealed class Job : IDisposable {
  internal readonly string Request,Id;
  internal readonly int Scope;
  readonly CancellationTokenSource stop=new CancellationTokenSource();
  internal Job(string request,int scope){Request=request;Scope=scope;Id=Guid.NewGuid().ToString("N");}
  internal CancellationToken Token{get{return stop.Token;}}
  internal void Cancel(){stop.Cancel();}
  internal void ArmReadDeadline(){stop.CancelAfter(ModelChecksum.ReadDeadline);}
  public void Dispose(){stop.Dispose();}
 }
 readonly HashSet<string> used=new HashSet<string>(StringComparer.Ordinal);
 Job active;
 internal long Revision{get;private set;}
 internal Job Active{get{return active;}}
 internal Job Begin(string request,int scope){
  if(active!=null||!ModelChecksum.Token(request)||used.Count>=1024||!used.Add(request))return null;
  return active=new Job(request,scope);
 }
 internal bool Ready(Job job,int scope){return job!=null&&Object.ReferenceEquals(active,job)&&job.Scope==scope&&!job.Token.IsCancellationRequested;}
 internal bool Cancel(string id){
  if(active==null||!String.Equals(active.Id,id,StringComparison.Ordinal))return false;
  active.Cancel();return true;
 }
 internal bool End(Job job,int scope){
  if(job==null||!Object.ReferenceEquals(active,job))return false;
  bool publish=Ready(job,scope);active=null;job.Dispose();return publish;
 }
 internal long NextRevision(){return ++Revision;}
}
