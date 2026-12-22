using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace UltimateAI.Benchmark.Dormant {
 // Unwired: only an already-approved native app host may supply the parent,
 // current revision predicate, bounded manifest materializer and port proof.
 internal sealed class WindowsPrivateScratchProvider : IPrivateScratchAuthority {
  readonly string parent;
  readonly long revision;
  readonly Func<long,bool> current;
  readonly Func<AuthorityPackage,string,Stream> source;
  readonly Func<int,int,bool> listener;
  readonly int port;
  readonly object sync=new object();
  Scope pending;
#if ULTIMATEAI_COMPARE_QA
  internal Action<bool> BeforeTrackingTinyFixture;
#endif
  internal WindowsPrivateScratchProvider(string parent,long revision,Func<long,bool> current,
   Func<AuthorityPackage,string,Stream> source,int port,Func<int,int,bool> listener){
   if(revision<=0||current==null||source==null||listener==null||port<1||port>65535||
    !ControlledProcessInput.NormalLocalPath(parent)||parent==Path.GetPathRoot(parent))throw new ArgumentException();
   this.parent=parent;this.revision=revision;this.current=current;this.source=source;this.port=port;this.listener=listener;
  }
  public ScratchAuthority Prepare(AuthorityPackage package){
   Func<bool> live=()=>package!=null&&package.Current&&current(revision);
   if(!live())throw new IOException("Private setup approval expired.");
   var names=VerifiedScratchInputs.Manifest(package);
   lock(sync){
   if(pending!=null)throw new IOException("Previous private setup requires no-launch cleanup.");
   pending=new Scope(parent);
   var plan=pending;
#if ULTIMATEAI_COMPARE_QA
   plan.BeforeTrackingTinyFixture=BeforeTrackingTinyFixture;
#endif
   try{
    plan.Create();
    using(var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15))){
     foreach(var entry in names){
      if(!live())throw new IOException("Private setup approval expired.");
      using(var input=source(package,entry.Key))plan.Write(Path.Combine(plan.Bin,entry.Key),input,entry.Value,deadline.Token);
     }
    }
    var random=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(random);
    var bearer=BitConverter.ToString(random).Replace("-","").ToLowerInvariant();
    Array.Clear(random,0,random.Length);
    using(var key=new MemoryStream(Encoding.ASCII.GetBytes(bearer),false))
     plan.Write(plan.Key,key,64,CancellationToken.None);
    if(!live()||!plan.IsCurrent)throw new IOException("Private setup changed.");
    var result=new ScratchAuthority(package,plan.Root,plan.Work,plan.Key,bearer,port,listener,plan,live,revision);
    pending=null;return result;
   }catch{plan.Dispose();pending=null;throw;}
   }
  }
  internal bool RetryNoLaunchCleanup(){
   lock(sync){
    if(pending==null)return true;
    try{pending.Dispose();pending=null;return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
   }
  }
  sealed class Scope:IScratchCustody {
   readonly string parent;
   readonly SecurityIdentifier owner;
   readonly List<SafeFileHandle> ancestors=new List<SafeFileHandle>();
   readonly Dictionary<string,string> ids=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   readonly List<string> files=new List<string>();
   readonly List<string> dirs=new List<string>();
   bool disposed;
   string pendingPath;
   bool pendingDirectory;
   SafeFileHandle pendingHandle;
   FileStream pendingOutput;
#if ULTIMATEAI_COMPARE_QA
   internal Action<bool> BeforeTrackingTinyFixture;
#endif
   internal readonly string Root,Bin,Work,Key;
   internal Scope(string parent){
    this.parent=parent;
    using(var identity=WindowsIdentity.GetCurrent())owner=identity.User;
    Root=Path.Combine(parent,"compare-"+Guid.NewGuid().ToString("N"));
    Bin=Path.Combine(Root,"bin");Work=Path.Combine(Root,"work");Key=Path.Combine(Root,"key");
   }
   internal void Create(){
    if(new DriveInfo(Path.GetPathRoot(parent)).DriveType!=DriveType.Fixed)throw new IOException("A fixed local setup is required.");
    var chain=new Stack<string>();for(var d=new DirectoryInfo(parent);d!=null;d=d.Parent)chain.Push(d.FullName);
    while(chain.Count!=0){
     string p=chain.Pop();var h=Open(p,0x80,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
     ancestors.Add(h);Identity(h,p,true);
    }
    foreach(string p in new[]{Root,Bin,Work}){
     var acl=new DirectorySecurity();acl.SetOwner(owner);acl.SetAccessRuleProtection(true,false);
     acl.AddAccessRule(new FileSystemAccessRule(owner,FileSystemRights.FullControl,
      InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
     byte[] bytes=acl.GetSecurityDescriptorBinaryForm();
     GCHandle pinned=GCHandle.Alloc(bytes,GCHandleType.Pinned);
     try{
      var attr=new SA{Length=(uint)Marshal.SizeOf(typeof(SA)),Descriptor=pinned.AddrOfPinnedObject()};
      if(!CreateDirectory(p,ref attr))throw new IOException("Could not exclusively create private calibration directory.");
     }finally{pinned.Free();}
     pendingPath=p;pendingDirectory=true;
     pendingHandle=Open(p,0x80,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
     RegisterPending();
     if(!Private(p,true)||Directory.EnumerateFileSystemEntries(p).Any())throw new IOException("Private directory could not be verified.");
    }
   }
   bool Private(string p,bool directory){
    FileSystemSecurity acl=directory?(FileSystemSecurity)Directory.GetAccessControl(p):File.GetAccessControl(p);
    if(!owner.Equals(acl.GetOwner(typeof(SecurityIdentifier)))||(directory&&!acl.AreAccessRulesProtected))return false;
    var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
    return rules.Count==1&&owner.Equals(rules[0].IdentityReference)&&((FileSystemAccessRule)rules[0]).AccessControlType==AccessControlType.Allow;
   }
   internal void Write(string p,Stream input,long length,CancellationToken token){
    if(input==null||length<1||length>12L*1024*1024)throw new IOException("Bad private manifest entry.");
    pendingOutput=new FileStream(p,FileMode.CreateNew,FileAccess.Write,FileShare.None);
    pendingPath=p;pendingDirectory=false;
    // Keep the original creation handle; cleanup must never re-identify a
    // path whose creation could not first be tied to that handle.
    RegisterPending();
    using(var output=pendingOutput){
     pendingOutput=null;
     var buffer=new byte[65536];
     for(long remain=length;remain>0;){
      token.ThrowIfCancellationRequested();int n=input.Read(buffer,0,(int)Math.Min(remain,buffer.Length));
      if(n<=0)throw new IOException("Incomplete private input.");output.Write(buffer,0,n);remain-=n;
     }
     if(input.ReadByte()!=-1)throw new IOException("Oversized private input.");
    }
   }
   void RegisterPending(){
    if(pendingPath==null)return;
#if ULTIMATEAI_COMPARE_QA
    if(BeforeTrackingTinyFixture!=null)BeforeTrackingTinyFixture(pendingDirectory);
#endif
    var h=pendingDirectory?pendingHandle:(pendingOutput==null?null:pendingOutput.SafeFileHandle);
    if(h==null||h.IsInvalid)throw new IOException("Original private creation handle cannot be proved; no-launch setup remains quarantined.");
    string id=Identity(h,pendingPath,pendingDirectory);
    if(pendingDirectory){dirs.Add(pendingPath);pendingHandle.Dispose();pendingHandle=null;}
    else files.Add(pendingPath);
    ids.Add(pendingPath,id);pendingPath=null;
   }
   public bool IsCurrent{get{
    if(disposed||pendingPath!=null||dirs.Count!=3)return false;
    try{
     foreach(string p in dirs)if(!Private(p,true)||!Same(p,true))return false;
     foreach(string p in files)if(!Private(p,false)||!Same(p,false))return false;
     return Allowed(Root,new[]{Bin,Work,Key})&&Allowed(Bin,files.Where(p=>p!=Key))&&Allowed(Work,new string[0]);
    }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
   }}
   static bool Allowed(string p,IEnumerable<string> names){
    var set=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);
    // Only inspect bounded directory names, never traverse arbitrary content.
    return !Directory.EnumerateFileSystemEntries(p).Take(set.Count+1).Any(x=>!set.Contains(x));
   }
   bool Same(string p,bool directory){
    using(var h=Open(p,0x80,3,IntPtr.Zero,3,0x00200000U|(directory?0x02000000U:0),IntPtr.Zero))
     return ids[p]==Identity(h,p,directory);
   }
   void DeleteOwned(string p,bool directory){
    using(var h=Open(p,0x10080,3,IntPtr.Zero,3,0x00200000U|(directory?0x02000000U:0),IntPtr.Zero)){
     var value=new Disposition{Delete=1};
     if(ids[p]!=Identity(h,p,directory)||!SetFileInformationByHandle(h,4,ref value,4))
      throw new IOException("Private setup cleanup could not be verified.");
    }
   }
   public void Dispose(){
    if(disposed)return;
    try{
     RegisterPending();
     if(pendingOutput!=null){pendingOutput.Dispose();pendingOutput=null;}
     foreach(var p in dirs){
      if(!Same(p,true)||!Private(p,true)||!Allowed(p,files.Concat(dirs).Where(x=>String.Equals(Path.GetDirectoryName(x),p,StringComparison.OrdinalIgnoreCase))))
       throw new IOException("Unknown private setup content was not removed.");
     }
     for(int i=files.Count-1;i>=0;i--){DeleteOwned(files[i],false);files.RemoveAt(i);}
     for(int i=dirs.Count-1;i>=0;i--){DeleteOwned(dirs[i],true);dirs.RemoveAt(i);}
     disposed=true;
    }finally{if(disposed){foreach(var h in ancestors)h.Dispose();ancestors.Clear();}}
   }
   static string Identity(SafeFileHandle h,string p,bool directory){
    Info i;var path=new StringBuilder(2048);
    if(h.IsInvalid||!GetFileInformationByHandle(h,out i)||(i.Attributes&0x1440)!=0||
       (((i.Attributes&16)!=0)!=directory)||(!directory&&i.Links!=1))throw new IOException("Private setup identity could not be verified.");
    uint n=GetFinalPathNameByHandle(h,path,(uint)path.Capacity,0);
    if(n<4||n>=path.Capacity||!path.ToString().StartsWith(@"\\?\",StringComparison.Ordinal)||
       !String.Equals(path.ToString().Substring(4).TrimEnd('\\'),p.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
     throw new IOException("Private setup path could not be verified.");
    return i.Volume.ToString("X8")+":"+i.High.ToString("X8")+":"+i.Low.ToString("X8");
   }
   [StructLayout(LayoutKind.Sequential)]struct SA{internal uint Length;internal IntPtr Descriptor;internal int Inherit;}
   [StructLayout(LayoutKind.Sequential)]struct Disposition{internal int Delete;}
   [StructLayout(LayoutKind.Sequential)]struct Info{internal uint Attributes;internal System.Runtime.InteropServices.ComTypes.FILETIME Creation,Access,Write;internal uint Volume,Big,Small,Links,High,Low;}
   [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateDirectoryW")] static extern bool CreateDirectory(string p,ref SA sa);
   [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]static extern SafeFileHandle Open(string p,uint access,uint share,IntPtr sa,uint creation,uint flag,IntPtr templateUnused);
   [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="GetFinalPathNameByHandleW")]static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder path,uint size,uint flags);
   [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
   [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetFileInformationByHandle(SafeFileHandle h,int fileClass,ref Disposition info,uint size);
  }
 }
}
