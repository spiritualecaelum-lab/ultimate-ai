using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

internal static class LocalWebBoundary {
 internal const string AppHost="app.ultimate.local", ImagesHost="images.ultimate.local", VideosHost="videos.ultimate.local";
 internal const string Entry="https://app.ultimate.local/index.html";
 internal const int MaxMessageChars=50000;
 static readonly HashSet<string> UiAssets=new HashSet<string>(StringComparer.Ordinal){
  "/benchmark-settings.js","/voice-readiness.js","/voice-readiness.css","/index.html","/app.js","/chat-big.js","/code-file.js","/models.js","/partner.js","/prompt-library.js",
  "/resource-big.js","/studio-big.js","/button-glass.css","/chat-big.css","/code-file.css","/motion.css","/partner.css",
  "/prompt-library.css","/resource-big.css","/studio-big.css","/style.css","/video.css","/window-motion.css",
  "/partner-logo.svg","/preset-landscape.svg","/preset-portrait.svg","/preset-city.svg","/favicon.ico"
 };
 static readonly Regex ImageName=new Regex(@"\Aua-[a-zA-Z0-9._-]{1,140}\.png\z",RegexOptions.CultureInvariant);
 static readonly Regex VideoName=new Regex(@"\Aua-video-[a-f0-9]{32}\.mp4\z",RegexOptions.CultureInvariant);
 static bool Parse(string value,out Uri u){
  return Uri.TryCreate(value,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&u.Query.Length==0&&u.Fragment.Length==0;
 }
 internal static bool IsEntry(string value){
  Uri u;return String.Equals(value,Entry,StringComparison.Ordinal)&&Parse(value,out u);
 }
 internal static bool UiAsset(Uri u){return u.Host==AppHost&&UiAssets.Contains(u.AbsolutePath);}
 internal static bool AllowedUrl(string value,out Uri uri){return Parse(value,out uri);}
 internal static bool MediaAsset(Uri u,out string name,out bool video){
  name="";video=false;
  if(u.Host!=ImagesHost&&u.Host!=VideosHost)return false;
  name=u.AbsolutePath.Substring(1);
  if(VideoName.IsMatch(name)){video=true;return true;} // Generated MP4s may still live in legacy Pictures.
  return u.Host==ImagesHost&&ImageName.IsMatch(name);
 }
 static readonly HashSet<string> Empty=new HashSet<string>(StringComparer.Ordinal){
  "chatBigReady","checkpoint","codeFileCancel","codeFileChoose","document","documentHubChoose","folder",
  "docReviewState","docReviewChoose","docReviewRun","docReviewClear",
  "modelsOpenFolder","modelsSelectCheckpoint","modelsStatusRequest","modelReadinessRequest","modelChecksumState","new","partnerBackup","partnerLiveInit","partnerLiveStart",
  "partnerRefresh","partnerScan","partnerStop","promptLibraryReady","ready","studioBrowse","studioReady",
  "studioUseBuiltin","studioUseV2","videoFolder","visualReady","voice","workflowClearWaiting","workflowFreeGpu","workflowResumeStudio","workflowUsage"
 };
 // Field specs = exact field name, optional prefix ?, kind s/i/b, max length for strings.
 static readonly Dictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal){
  {"window",new[]{"action:s:32"}},{"chatBigSearch",new[]{"query:s:100"}},{"chatBigScope",new[]{"scope:s:24"}},
  {"chatBigOpen",new[]{"id:s:48"}},{"chatBigDrop",new[]{"index:i"}},{"chatBigSaving",new[]{"enabled:b"}},
  {"docReviewRemove",new[]{"id:s:5"}},
  {"model",new[]{"key:s:24"}},{"clipboard",new[]{"text:s:24000"}},{"request",new[]{"text:s:3500"}},
  {"workflowGaming",new[]{"enabled:b"}},{"imageModel",new[]{"key:s:24","?variant:s:48"}},
  {"voiceReadinessRequest",new[]{"request:s:16"}},
  {"benchmarkViewStatus",new[]{"request:s:32"}},{"benchmarkViewLeave",new[]{"request:s:32"}},
  {"benchmarkViewRun",new[]{"request:s:32"}},{"benchmarkViewStop",new[]{"request:s:32"}},{"modelChecksumChoose",new[]{"request:s:32"}},{"modelChecksumCancel",new[]{"id:s:32"}},{"modelsImport",new[]{"slot:s:24"}},{"partnerMessage",new[]{"question:s:500"}},{"partnerAsk",new[]{"question:s:500"}},
  {"partnerChoose",new[]{"id:s:180"}},{"partnerGuide",new[]{"id:s:180"}},{"partnerClick",new[]{"id:s:180"}},
  {"promptLibrarySave",new[]{"id:s:48"}},{"promptLibraryRemove",new[]{"id:s:48"}},
  {"chatStop",new[]{"id:s:48"}},{"studioCancelActive",new[]{"id:s:48"}},{"studioRemove",new[]{"id:s:48"}},{"studioMetadata",new[]{"file:s:150"}},
  {"studioPhotoInfo",new[]{"file:s:150"}},
  {"studioSubmit",new[]{"prompt:s:1500","negativePrompt:s:1500","width:i","height:i","steps:i","seed:i"}},
  {"image",new[]{"prompt:s:1500","negativePrompt:s:1500","width:i","height:i","steps:i","seed:i"}},
  {"studioEdit",new[]{"source:s:150","prompt:s:1500","negativePrompt:s:1500","steps:i","seed:i","strength:i"}},
  {"studioVideo",new[]{"?source:s:150","prompt:s:1500","negative:s:1500","frames:i","mode:s:24","seed:i","?resolution:i","?fps:i"}}
 };
 internal static bool TryMessage(string content,out Dictionary<string,object> parsed){
  parsed=null;if(String.IsNullOrEmpty(content)||content.Length>MaxMessageChars)return false;
  Dictionary<string,object> dict;
  try{dict=new JavaScriptSerializer{MaxJsonLength=MaxMessageChars,RecursionLimit=6}.DeserializeObject(content) as Dictionary<string,object>;}
  catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
  object obj;if(dict==null||!dict.TryGetValue("type",out obj)||!(obj is string))return false;
  var type=(string)obj;
  if(Empty.Contains(type)){if(dict.Count!=1)return false;parsed=dict;return true;}
  string[] specs;if(!Fields.TryGetValue(type,out specs)||dict.Count>specs.Length+1)return false;
  int present=1;
  foreach(string spec in specs){
   var p=spec.Split(':');string name=p[0];bool optional=name.StartsWith("?",StringComparison.Ordinal);if(optional)name=name.Substring(1);
   object value;if(!dict.TryGetValue(name,out value)){if(optional)continue;return false;}
   present++;
   if(p[1]=="i"&&!(value is int))return false;
   if(p[1]=="b"&&!(value is bool))return false;
   if(p[1]=="s"&&(!(value is string)||((string)value).Length>Int32.Parse(p[2],CultureInfo.InvariantCulture)))return false;
  }
  if(dict.Count!=present)return false;if(type=="voiceReadinessRequest"&&!VoiceReadinessCheck.ValidId((string)dict["request"]))return false;
  if((type=="benchmarkViewStatus"||type=="benchmarkViewLeave"||type=="benchmarkViewRun"||type=="benchmarkViewStop")&&!ModelChecksum.Token((string)dict["request"]))return false;
  parsed=dict;return true;
 }

 [StructLayout(LayoutKind.Sequential)] struct FileInformation {
  internal uint Attributes,CreateLow,CreateHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder name,int cap,uint flags);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool GetFileInformationByHandle(SafeFileHandle h,out FileInformation info);
 internal static FileStream OpenMedia(string directory,string name,bool video){
  if(!(video?VideoName.IsMatch(name):ImageName.IsMatch(name)))throw new IOException("Media is unavailable.");
  var root=Path.GetFullPath(directory);
  var drive=Path.GetPathRoot(root);
  if(drive.Length!=3||drive[1]!=':'||new DriveInfo(drive).DriveType!=DriveType.Fixed)throw new IOException("Media is unavailable.");
  for(var d=new DirectoryInfo(root);d!=null;d=d.Parent)
   if(!d.Exists||(d.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new IOException("Media is unavailable.");
  var want=Path.Combine(root,name);
  if((File.GetAttributes(want)&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device|FileAttributes.Directory))!=0)throw new IOException("Media is unavailable.");
  FileStream opened=null;
  try{
   opened=new FileStream(want,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
   FileInformation info;var full=new StringBuilder(32768);
   uint got=GetFinalPathNameByHandle(opened.SafeFileHandle,full,full.Capacity,0);
   if(got<4||got>=full.Capacity||!String.Equals(full.ToString(),@"\\?\"+want,StringComparison.OrdinalIgnoreCase)||
      !GetFileInformationByHandle(opened.SafeFileHandle,out info)||info.Links!=1||
      (info.Attributes&(uint)(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device|FileAttributes.Directory))!=0)
    throw new IOException("Media is unavailable.");
   if(opened.Length<32||opened.Length>(video?16L*1024*1024*1024:64L*1024*1024))throw new IOException("Media is unavailable.");
   byte[] signature=new byte[8];int count=0,n;
   while(count<8&&(n=opened.Read(signature,count,8-count))>0)count+=n;
   var png=new byte[]{137,80,78,71,13,10,26,10};
   bool valid=count==8&&(video?signature[4]==102&&signature[5]==116&&signature[6]==121&&signature[7]==112:
    Convert.ToBase64String(signature)==Convert.ToBase64String(png));
   if(!valid)throw new IOException("Media is unavailable.");
   opened.Position=0;var result=opened;opened=null;return result;
  }finally{if(opened!=null)opened.Dispose();}
 }
 internal static bool ByteRange(string header,long length,out long start,out long count){
  start=0;count=length;
  if(String.IsNullOrEmpty(header))return true;
  if(header.Length>48||!header.StartsWith("bytes=",StringComparison.OrdinalIgnoreCase))return false;
  var parts=header.Substring(6).Split('-');
  long end;
  if(parts.Length!=2)return false;
  if(parts[0].Length==0){
   if(!Int64.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out end)||end<=0)return false;
   count=Math.Min(end,length);start=length-count;return count>0;
  }
  if(!Int64.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out start)||start>=length)return false;
  if(parts[1].Length==0)end=length-1;
  else if(!Int64.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out end))return false;
  end=Math.Min(end,length-1);if(end<start)return false;count=end-start+1;return true;
 }
}
// A bounded, seekable view needed for WebView2 media reads; owns the validated file handle.
internal sealed class LocalMediaBody:Stream {
 readonly FileStream native;readonly long start,length;
 long position;bool closed;
 internal LocalMediaBody(FileStream source,long start,long count){native=source;this.start=start;length=count;native.Position=start;}
 public override bool CanRead{get{return !closed;}}public override bool CanSeek{get{return !closed;}}public override bool CanWrite{get{return false;}}
 public override long Length{get{return length;}}
 public override long Position{get{return position;}set{Seek(value,SeekOrigin.Begin);}}
 public override long Seek(long x,SeekOrigin origin){
  if(closed)throw new ObjectDisposedException("Local media");
  long next=checked((origin==SeekOrigin.Current?position:origin==SeekOrigin.End?length:0)+x);
  if(next<0||next>length)throw new IOException("Invalid media position.");
  native.Position=start+next;position=next;return position;
 }
 public override int Read(byte[] data,int offset,int size){
  if(closed)throw new ObjectDisposedException("Local media");
  int actual=native.Read(data,offset,(int)Math.Min(size,length-position));position+=actual;return actual;
 }
 public override void Flush(){}public override void SetLength(long x){throw new NotSupportedException();}
 public override void Write(byte[] data,int offset,int size){throw new NotSupportedException();}
 protected override void Dispose(bool disposing){if(disposing&&!closed){closed=true;native.Dispose();}base.Dispose(disposing);}
}
