using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;

namespace UltimateAI.Benchmark.Dormant {
 internal sealed class VerifiedScratchInputs : IDisposable {
  sealed class Entry {
   internal readonly string Name,Hash;
   internal readonly long Bytes;
   internal Entry(string name,long bytes,string sha){Name=name;Bytes=bytes;Hash=sha;}
  }
  // Derived once from the publisher-pinned archive proven in the version pass.
  // Optional external backends and RPC are not part of this CPU-only closure.
  static readonly Entry[] Cpu={
   new Entry("ggml-base.dll",889856,"DC4C05D2E2EB3525DFC12910642A4FB7B338BBAAB05F418BB71BFD0DC39D8FEF"),
   new Entry("ggml.dll",78848,"89C21EDA5224EC31819CB83D5F48A5286D46270C0C1C27627274E3C7D487A3EC"),
   new Entry("libomp.dll",856064,"1E4222F195D84E7355109D778E751DFE3C085E42C947F7FE3D7853181329DD40"),
   new Entry("llama-common.dll",8945152,"45843EC748331DB051F25ADBFE14E4D98CB1A08BCE244B9F9C630DBEDAC42FE7"),
   new Entry("llama-server-impl.dll",10654208,"55EC123488D1FCAA5F40EF57EF7808530AEE16D9BBBF8A53C14E1230B8D0DCAF"),
   new Entry("llama-server.exe",10240,"C411A9DCB733C1445107DF83E439315E6838181C46BE0349AA94BC208FB3C9EF"),
   new Entry("llama.dll",4700672,"785F892304E4ABE5D3AFB09E92ABE2A82DF5C10E8B70C2607ECEB20285A3ED7E"),
   new Entry("mtmd.dll",3515904,"ADC32AE765418E41E58E73E8E070AFD22B713018CDDB8E6A4E1270E390FD69B8"),
   new Entry("ggml-cpu-x64.dll",1002496,"6664E3FD55D496BB850B9B1E3DE526EB4CCECAEF492AC284EA57B4A8B583C629")
  };
#if ULTIMATEAI_COMPARE_QA
  static readonly Entry[] Synthetic={
   new Entry("llama-server.exe",3,"BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")
  };
#endif
  internal static KeyValuePair<string,long>[] Manifest(AuthorityPackage p){
   if(p==null||!p.Current)throw new IOException("Private package is not current.");
   if(p.Artifact.Origin==RunOrigin.PublisherMatchedLocal)
    return Cpu.Select(e=>new KeyValuePair<string,long>(e.Name,e.Bytes)).ToArray();
#if ULTIMATEAI_COMPARE_QA
   return Synthetic.Select(e=>new KeyValuePair<string,long>(e.Name,e.Bytes)).ToArray();
#else
   throw new IOException("Private package is not supported.");
#endif
  }
  readonly List<ApprovedLocalFile> held=new List<ApprovedLocalFile>();
  readonly string bin,working;
  readonly string[] names;
  bool disposed;
  VerifiedScratchInputs(string bin,string working,Entry[] expected){
   this.bin=bin;this.working=working;names=expected.Select(x=>x.Name).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
  }
  internal static VerifiedScratchInputs Open(ScratchAuthority s,AuthorityPackage p,Func<bool> current){
   if(s==null||p==null||current==null||!p.Current||!current())throw new IOException("Private runtime input approval expired.");
   Entry[] expected=Cpu;
   if(p.Artifact.Origin!=RunOrigin.PublisherMatchedLocal){
#if ULTIMATEAI_COMPARE_QA
    expected=Synthetic;
#else
    throw new IOException("Synthetic package has no native runtime.");
#endif
   }
   string bin=Path.Combine(s.Root,"bin");
   var inputs=new VerifiedScratchInputs(bin,s.Working,expected);
   try{
    if(!inputs.Current)throw new IOException("Private runtime files do not match the fixed CPU manifest.");
    using(var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(15))){
     foreach(var e in expected){
      if(!current())throw new OperationCanceledException();
      var dll=new ApprovedLocalFile(Path.Combine(bin,e.Name),true,e.Bytes,e.Bytes);
      inputs.held.Add(dll);
      if(!Digest.Same(dll.ComputeModelChecksum(cancel.Token),e.Hash))throw new IOException("Private runtime file digest does not match.");
     }
     if(!current())throw new OperationCanceledException();
     if(!String.Equals(s.PrivateKeyPath,Path.Combine(s.Root,"key"),StringComparison.OrdinalIgnoreCase))
      throw new IOException("Private key file is outside the approved setup.");
     var key=new ApprovedLocalFile(s.PrivateKeyPath,true,64,64);inputs.held.Add(key);
     if(!String.Equals(Encoding.ASCII.GetString(key.ReadBytes(64)),s.OneUseBearer,StringComparison.Ordinal)||!inputs.Current||!current())
      throw new IOException("Private worker key or scratch setup changed.");
    }
    return inputs;
   }catch{inputs.Dispose();throw;}
  }
  internal bool Current{get{
   if(disposed)return false;
   try{
    if(!ControlledProcessInput.NormalLocalPath(bin)||!ControlledProcessInput.NormalLocalPath(working)||!PlainDirectories(bin)||!PlainDirectories(working))return false;
    if(Directory.EnumerateFileSystemEntries(working).Take(1).Any())return false;
    var have=Directory.EnumerateFileSystemEntries(bin).Take(names.Length+1).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase);
    return names.SequenceEqual(have,StringComparer.OrdinalIgnoreCase);
   }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }}
  static bool PlainDirectories(string path){
   for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
    if((File.GetAttributes(d.FullName)&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Directory))!=FileAttributes.Directory)return false;
   return true;
  }
  public void Dispose(){
   if(disposed)return;
   for(int i=held.Count-1;i>=0;i--)held[i].Dispose();
   held.Clear();disposed=true;
  }
 }
}
