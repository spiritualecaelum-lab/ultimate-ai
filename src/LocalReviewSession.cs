
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Pure host-side core. No IO, WebView, inference, persistence, or tool dependencies.
internal sealed class LocalReviewSession : IDisposable {
 internal const int MaxFiles=3, MaxExcerptChars=6000, MaxPacketBytes=2300, MaxResultChars=3200, MaxCitations=12;
 readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
 readonly List<ApprovedExcerpt> files=new List<ApprovedExcerpt>();
 int ordinal;
 Request current;
 bool disposed;
 internal sealed class Citation {
  internal string Id {get;private set;}
  internal string Label {get;private set;}
  internal string Excerpt {get;private set;}
  internal bool PartialLine {get;private set;}
  internal Citation(string id,string label,string excerpt,bool partial){Id=id;Label=label;Excerpt=excerpt;PartialLine=partial;}
 }
 internal sealed class Document {
  internal string Id {get;private set;}
  internal string Label {get;private set;}
  internal bool Partial {get;private set;}
  internal ReadOnlyCollection<Citation> Lines {get;private set;}
  internal Document(string id,string label,bool partial,List<Citation> lines){Id=id;Label=label;Partial=partial;Lines=lines.AsReadOnly();}
 }
 internal sealed class Request {
  internal Guid Id {get;private set;}
  internal ReadOnlyCollection<Document> Documents {get;private set;}
  internal int ExcerptBytes {get;private set;}
  internal Request(List<Document> docs,int bytes){Id=Guid.NewGuid();Documents=docs.AsReadOnly();ExcerptBytes=bytes;}
 }
 internal sealed class Review {
  internal string Text {get;private set;}
  internal ReadOnlyCollection<Citation> Sources {get;private set;}
  internal Review(string text,List<Citation> citations){Text=text;Sources=citations.AsReadOnly();}
 }
 sealed class ApprovedExcerpt{
  internal string Id,Label,Text; internal bool Partial;
 }
 internal string AddApproved(string label,string text,bool sourceTruncated) {
  Open();if(files.Count>=MaxFiles||ordinal>=9999)throw new InvalidOperationException("The review is full. Start a new review.");
  if(String.IsNullOrWhiteSpace(label)||label.Length>120||label.IndexOfAny(new[]{'/','\\',':'})>=0||label.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
   throw new ArgumentException("Expected a visible filename, not a local path.");
  if(String.IsNullOrWhiteSpace(text)||text.Length>MaxExcerptChars||text.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))
   throw new ArgumentException("Expected a bounded approved text excerpt.");
  utf8.GetByteCount(text); // reject malformed Unicode before keeping it.
  var id="D"+(++ordinal).ToString(System.Globalization.CultureInfo.InvariantCulture);
  files.Add(new ApprovedExcerpt{Id=id,Label=label,Text=text,Partial=sourceTruncated});current=null;return id;
 }
 internal sealed class DocumentLabel {
  internal string Id {get;private set;}
  internal string Label {get;private set;}
  internal DocumentLabel(string id,string label){Id=id;Label=label;}
 }
 internal DocumentLabel[] Documents(){Open();return files.Select(f=>new DocumentLabel(f.Id,f.Label)).ToArray();}
 internal bool Remove(string id){Open();var n=files.RemoveAll(x=>x.Id==id);if(n>0)current=null;return n>0;}
 internal void Clear(){Open();files.Clear();current=null;ordinal=0;}
 internal Request Begin(){
  Open();if(files.Count==0)throw new InvalidOperationException("Choose and approve documents first.");
  var docs=new List<Document>();int rest=MaxPacketBytes;
  for(int i=0;i<files.Count;i++){
   var f=files[i];int max=rest/(files.Count-i),used=0;
   var lines=new List<Citation>();bool partial=f.Partial;
   var src=f.Text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
   for(int l=0;l<src.Length;l++){
    if(l>=24){partial=true;break;}
    var line=src[l];var part=new StringBuilder();bool clipped=false;
    for(int k=0;k<line.Length;){
     var len=Char.IsHighSurrogate(line[k])?2:1;
     int bytes=utf8.GetByteCount(line.Substring(k,len));
     if(used+bytes+1>max){clipped=true;break;}
     part.Append(line,k,len);used+=bytes;k+=len;
    }
    if(used+1>max){partial=true;break;}
    used++;
    if(line.Length==0||part.Length>0)lines.Add(new Citation(f.Id+":L"+(l+1).ToString(System.Globalization.CultureInfo.InvariantCulture),f.Label,part.ToString(),clipped));
    if(clipped){partial=true;break;}
   }
   rest-=used;docs.Add(new Document(f.Id,f.Label,partial,lines));
  }
  current=new Request(docs,MaxPacketBytes-rest);return current;
 }
 internal Review Complete(Guid token,string answer,IEnumerable<string> citations) {
  Open();if(current==null||current.Id!=token)throw new InvalidOperationException("This result no longer belongs to the current review.");
  var own=current;current=null; // one-shot even when validation fails
  if(String.IsNullOrWhiteSpace(answer)||answer.Length>MaxResultChars||citations==null||
     answer.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))throw new ArgumentException("The review response was not valid.");
  utf8.GetByteCount(answer);
  var known=own.Documents.SelectMany(x=>x.Lines).Where(x=>!String.IsNullOrWhiteSpace(x.Excerpt)).ToDictionary(x=>x.Id,StringComparer.Ordinal);
  var refs=new List<Citation>();var seen=new HashSet<string>(StringComparer.Ordinal);int total=0;
  foreach(var id in citations) {
   Citation line;
   if(++total>MaxCitations||String.IsNullOrEmpty(id)||id.Length>12||!known.TryGetValue(id,out line))
     throw new ArgumentException("The result cited text not included in this review.");
   if(seen.Add(id))refs.Add(line);
  }
  if(refs.Count==0)throw new ArgumentException("The result provided no verifiable document references.");
  files.Clear(); // Successful review no longer needs entire input excerpts.
  return new Review(answer,refs);
 }
 internal void Cancel(){Clear();}
 void Open(){if(disposed)throw new ObjectDisposedException("Local review");}
 public void Dispose(){if(!disposed){Clear();disposed=true;}}
}
