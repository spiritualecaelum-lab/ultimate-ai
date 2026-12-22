using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
namespace UltimateAI.Benchmark.Dormant {
 // Native selected package only. The package's existing read lease pins the
 // path while the same publisher digest is authenticated again on this
 // separate read handle, then the bounded immutable archive bytes are parsed.
 internal sealed class LocalCpuArchive : IDisposable {
  readonly AuthorityPackage owner;
  readonly byte[] bytes;
  readonly CancellationToken cancel;
  readonly Func<bool> current;
  readonly string prefix;
  bool disposed;
  LocalCpuArchive(AuthorityPackage owner,byte[] bytes,string prefix,Func<bool> current,CancellationToken cancel){
   if(prefix.Length>96||prefix.IndexOfAny(new[]{'\\',':','\0','*','?'})>=0||prefix.Contains("..")||prefix.StartsWith("/",StringComparison.Ordinal)||
      (prefix.Length>0&&!prefix.EndsWith("/",StringComparison.Ordinal)))throw new IOException("Unexpected pinned CPU archive layout.");
   this.owner=owner;this.bytes=bytes;this.prefix=prefix;this.current=current;this.cancel=cancel;
  }
  internal static LocalCpuArchive VerifyCanonicalPublisherLayout(AuthorityPackage owner,string path,Func<bool> current,CancellationToken cancel){
   return VerifyExact(owner,path,null,Recipe.Archive,current,cancel);
  }
  static string DiagnosticPublisherLayout(AuthorityPackage owner,byte[] published){
   using(var data=new MemoryStream(published,false))
   using(var zip=new ZipArchive(data,ZipArchiveMode.Read,false)){
    string folder=null;
    foreach(var item in zip.Entries){
     if(!String.Equals(item.Name,"llama-server.exe",StringComparison.OrdinalIgnoreCase))continue;
     if(folder!=null||!item.FullName.EndsWith(item.Name,StringComparison.Ordinal))throw new IOException("Unexpected pinned CPU archive layout.");
     folder=item.FullName.Substring(0,item.FullName.Length-item.Name.Length);
    }
    if(folder==null)throw new IOException("Pinned CPU archive has no single launcher.");
    return folder;
   }
  }
  internal static LocalCpuArchive Verify(AuthorityPackage owner,string path,string folder,Func<bool> current,CancellationToken cancel){
   return VerifyExact(owner,path,folder,Recipe.Archive,current,cancel);
  }
  static LocalCpuArchive VerifyExact(AuthorityPackage owner,string path,string prefix,string digest,Func<bool> current,CancellationToken cancel){
   if(owner==null||!owner.Current||!current())throw new OperationCanceledException();
   byte[] snapshot;
   using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel))
   using(var local=new ApprovedLocalFile(path,true,1,64L*1024*1024)){
    deadline.CancelAfter(TimeSpan.FromSeconds(15));
    if(!Digest.Same(local.ComputeModelChecksum(deadline.Token),digest))throw new IOException("Pinned CPU archive did not match.");
    deadline.Token.ThrowIfCancellationRequested();
    snapshot=local.ReadBytes(64*1024*1024);
    deadline.Token.ThrowIfCancellationRequested();
   }
   if(!current()||!owner.Current)throw new OperationCanceledException();
   if(prefix==null)prefix=DiagnosticPublisherLayout(owner,snapshot);
   return new LocalCpuArchive(owner,snapshot,prefix,current,cancel);
  }
  internal Stream Open(AuthorityPackage requested,string name){
   cancel.ThrowIfCancellationRequested();
   if(disposed||!ReferenceEquals(requested,owner)||!owner.Current||!current())throw new IOException("CPU archive approval is no longer current.");
   long length=0;
   foreach(var spec in VerifiedScratchInputs.Manifest(owner))if(spec.Key==name)length=spec.Value;
   if(length<=0||length>16L*1024*1024)throw new IOException("CPU dependency is not in the exact closure.");
   // No extraction by archive-controlled path. Only return the exact bounded
   // member to the separately trusted scratch writer (which verifies its hash).
   using(var data=new MemoryStream(bytes,false))
   using(var zip=new ZipArchive(data,ZipArchiveMode.Read,false)){
    ZipArchiveEntry match=null;
    foreach(var item in zip.Entries){
     if(!String.Equals(item.FullName,prefix+name,StringComparison.OrdinalIgnoreCase))continue;
     if(match!=null||item.FullName!=prefix+name||item.Length!=length)throw new IOException("Ambiguous CPU archive member.");
     match=item;
    }
    if(match==null)throw new IOException("Pinned CPU dependency is absent.");
    byte[] result=new byte[(int)length];int offset=0;
    using(var input=match.Open()){
     while(offset<result.Length){cancel.ThrowIfCancellationRequested();int n=input.Read(result,offset,Math.Min(1048576,result.Length-offset));if(n==0)throw new IOException("Truncated CPU dependency.");offset+=n;}
     if(input.ReadByte()!=-1)throw new IOException("CPU dependency exceeded its bound.");
    }
    cancel.ThrowIfCancellationRequested();if(!current())throw new OperationCanceledException();
    return new MemoryStream(result,false);
   }
  }
  public void Dispose(){disposed=true;}
 }


}
