
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class LocalReviewController : IDisposable {
 const int SourceLimit=65536, MaxResponseBytes=24000;
 readonly LocalReviewSession session=new LocalReviewSession();
 readonly System.Text.UTF8Encoding utf8=new System.Text.UTF8Encoding(false,true);
 readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=MaxResponseBytes,RecursionLimit=6};
 readonly Func<string,IExcerptLease> open;
 readonly Func<LocalReviewSession.Request,CancellationToken,Task<string>> localReview;
 readonly object gate=new object();
 readonly Guid ownerId=Guid.NewGuid();
 CancellationTokenSource active;
 int epoch, fileCount, revision;
 bool choosing,disposed;

 internal interface IExcerptLease : IDisposable { byte[] Read(); }
 internal sealed class Result {
  internal int Revision {get;private set;}
  internal LocalReviewSession.Review Evidence {get;private set;}
  internal Guid Owner {get;private set;}
  internal Result(Guid owner,int revision,LocalReviewSession.Review evidence){Owner=owner;Revision=revision;Evidence=evidence;}
 }
 internal bool ResultStillCurrent(Result value){lock(gate)return value!=null&&!disposed&&value.Owner==ownerId&&value.Revision==revision;}

 sealed class VerifiedLease : IExcerptLease {
  readonly ApprovedLocalFile source;
  internal VerifiedLease(string path){source=new ApprovedLocalFile(path,false,1,SourceLimit);}
  public byte[] Read(){return source.ReadBytes(SourceLimit);}
  public void Dispose(){source.Dispose();}
 }

 internal LocalReviewController(Func<LocalReviewSession.Request,CancellationToken,Task<string>> review)
  :this(p=>new VerifiedLease(p),review) {}
 internal LocalReviewController(Func<string,IExcerptLease> leaseFactory,Func<LocalReviewSession.Request,CancellationToken,Task<string>> review){
  if(leaseFactory==null)throw new ArgumentNullException("leaseFactory"); open=leaseFactory;
  if(review==null)throw new ArgumentNullException("review"); localReview=review;
 }
 internal string ChooseNative(System.Windows.Forms.IWin32Window owner,Func<bool> stillHere){
  if(stillHere==null||!stillHere())return null;
  int ticket;lock(gate){Open();if(active!=null||fileCount>=LocalReviewSession.MaxFiles||choosing)return null;ticket=epoch;}
  using(var picker=new System.Windows.Forms.OpenFileDialog{
   Title="Document Hub: choose one file for this review",Filter="Local text|*.txt;*.md;*.csv;*.tsv;*.json;*.yml;*.yaml;*.log;*.ini",
   CheckFileExists=true,CheckPathExists=true,Multiselect=false,RestoreDirectory=true}){
   if(picker.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK||!stillHere()||!Current(ticket))return null;
   return Choose(picker.FileName,(label,current)=>ApprovedLocalFile.Confirm(owner,"Approve this local document",
    "Read \""+label+"\" for this review only?\n\nThe local model receives a limited excerpt after you choose Review. This does not save to chat history.",current),()=>stillHere()&&Current(ticket));
  }
 }
 internal string Choose(string selected,Func<string,Func<bool>,bool> approve,Func<bool> uiCurrent) {
  if(approve==null||uiCurrent==null)throw new ArgumentNullException();
  int ticket;
  lock(gate){Open();if(active!=null||choosing||fileCount>=LocalReviewSession.MaxFiles||!uiCurrent())return null;choosing=true;ticket=epoch;}
  try{
   string label=Path.GetFileName(selected);string ext=Path.GetExtension(label);
   if(!new[]{".txt",".md",".csv",".tsv",".json",".yml",".yaml",".log",".ini"}.Contains(ext,StringComparer.OrdinalIgnoreCase)||
      String.IsNullOrWhiteSpace(label)||label.Length>120||label.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
    throw new IOException("Choose a supported local text file.");
   Func<bool> current=()=>uiCurrent()&&Current(ticket);
   using(var lease=open(selected)){
    if(!current()||!approve(label,current)||!current())return null;
    byte[] b;
    // Serialize the short local read against Clear/Cancel. Never read a denied or stale approval.
    lock(gate){
     if(!current())return null;
     b=lease.Read();
     if(!current())return null;
     if(b==null||b.Length<1||b.Length>SourceLimit)throw new IOException("Invalid document size.");
     string text;
     using(var ms=new MemoryStream(b,false))
     using(var reader=new StreamReader(ms,utf8,true)){
      char[] chars=new char[LocalReviewSession.MaxExcerptChars+1];int used=0,n;
      while(used<chars.Length&&(n=reader.Read(chars,used,chars.Length-used))>0)used+=n;
      int end=Math.Min(used,LocalReviewSession.MaxExcerptChars);
      if(end>0&&Char.IsHighSurrogate(chars[end-1]))end--;
      text=new String(chars,0,end);
      var id=session.AddApproved(label,text,used>end);fileCount++;revision++;return id;
     }
    }
   }
  }finally{lock(gate)choosing=false;}
 }

 internal LocalReviewSession.DocumentLabel[] Documents(){lock(gate){Open();return session.Documents();}}
 internal bool Remove(string id){lock(gate){Open();if(active!=null||choosing||!session.Remove(id))return false;fileCount--;revision++;return true;}}
 internal async Task<Result> Review(){
  LocalReviewSession.Request request;CancellationTokenSource call;
  lock(gate){Open();if(active!=null||choosing)throw new InvalidOperationException("Finish the current review action first.");
   request=session.Begin();revision++;call=new CancellationTokenSource();active=call;}
  try{
   var raw=await localReview(request,call.Token);
   lock(gate){
    if(disposed||active!=call||call.IsCancellationRequested)throw new OperationCanceledException();
    string answer;string[] cites;Parse(raw,out answer,out cites);
    var result=session.Complete(request.Id,answer,cites); fileCount=0;return new Result(ownerId,revision,result);
   }
  }finally{lock(gate){if(active==call){active=null;}call.Dispose();}}
 }

 void Parse(string raw,out string answer,out string[] cites){
  if(String.IsNullOrWhiteSpace(raw)||raw.Length>MaxResponseBytes||utf8.GetByteCount(raw)>MaxResponseBytes)
   throw new IOException("The local review did not return a bounded response.");
  Dictionary<string,object> parsed;
  try{parsed=json.DeserializeObject(raw) as Dictionary<string,object>;}
  catch(ArgumentException){throw new IOException("The local review returned invalid response data.");}
  catch(InvalidOperationException){throw new IOException("The local review returned invalid response data.");}
  object a,b;
  if(parsed==null||parsed.Count!=2||!parsed.TryGetValue("answer",out a)||!parsed.TryGetValue("citations",out b))
   throw new IOException("The local review did not include the expected answer and source references.");
  answer=a as string;var refs=b as object[];
  if(answer==null||refs==null||refs.Length<1||refs.Length>LocalReviewSession.MaxCitations||refs.Any(x=>!(x is string)))
   throw new IOException("The local review returned invalid source references.");
  cites=refs.Cast<string>().ToArray();
 }
 internal void Clear(){
  CancellationTokenSource old;
  lock(gate){if(disposed)return;epoch++;revision++;session.Clear();fileCount=0;old=active;active=null;}
  CancelCall(old);
 }
 static void CancelCall(CancellationTokenSource old){ if(old!=null)try{old.Cancel();}catch(ObjectDisposedException){} }
 bool Current(int ticket){lock(gate)return !disposed&&epoch==ticket;}
 void Open(){if(disposed)throw new ObjectDisposedException("Local document review");}
 public void Dispose(){
  CancellationTokenSource old;
  lock(gate){if(disposed)return;disposed=true;epoch++;revision++;fileCount=0;session.Dispose();old=active;active=null;}
  CancelCall(old);
 }
}
