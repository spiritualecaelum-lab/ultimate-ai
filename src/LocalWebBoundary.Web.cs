using System;
using System.IO;
using System.Globalization;
using Microsoft.Web.WebView2.Core;

internal sealed partial class ReferenceWindow {
 System.Collections.Generic.HashSet<string> shownImages=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
 System.Collections.Generic.HashSet<string> shownVideos=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
 void PublishGalleryUrls(System.Collections.Generic.IEnumerable<string> urls,bool video){
  var allow=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
  foreach(var u in urls){
   Uri uri;string name;bool isVideo;
   if(allow.Count==12)break;
   if(LocalWebBoundary.AllowedUrl(u,out uri)&&LocalWebBoundary.MediaAsset(uri,out name,out isVideo)&&isVideo==video)
    allow.Add(uri.AbsoluteUri);
  }
  if(video)shownVideos=allow;else shownImages=allow;
 }
 void ConfigureLocalWebBoundary(CoreWebView2 core,CoreWebView2Environment environment){
  core.SetVirtualHostNameToFolderMapping(LocalWebBoundary.AppHost,ui,CoreWebView2HostResourceAccessKind.DenyCors);
  core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
  core.WebResourceRequested+=(sender,args)=>ServeLocalResource(environment,args);
  core.NavigationStarting+=(sender,args)=>{RevokeBenchmarkSettings();if(!LocalWebBoundary.IsEntry(args.Uri))args.Cancel=true;};
  core.FrameNavigationStarting+=(sender,args)=>args.Cancel=true;
  core.NewWindowRequested+=(sender,args)=>args.Handled=true;
  core.PermissionRequested+=(sender,args)=>args.State=CoreWebView2PermissionState.Deny;
  core.WebMessageReceived+=async(sender,args)=>{
   if(!LocalWebBoundary.IsEntry(args.Source)||!LocalWebBoundary.IsEntry(core.Source))return;
   System.Collections.Generic.Dictionary<string,object> msg;
   if(!LocalWebBoundary.TryMessage(args.WebMessageAsJson,out msg))return;
   try{await Dispatch(msg);}
   catch(Exception){Post(new {type="status",text="Ultimate AI could not complete that action."});}
  };
 }
 void ServeLocalResource(CoreWebView2Environment environment,CoreWebView2WebResourceRequestedEventArgs args){
  Uri uri;
  string method=args.Request.Method;
  bool head=String.Equals(method,"HEAD",StringComparison.Ordinal);
  if((!head&&!String.Equals(method,"GET",StringComparison.Ordinal))||!LocalWebBoundary.AllowedUrl(args.Request.Uri,out uri)){
   args.Response=ResourceStatus(environment,403,"Forbidden");return;
  }
  if(LocalWebBoundary.UiAsset(uri))return;
  string name;bool video;
  if(!LocalWebBoundary.MediaAsset(uri,out name,out video)||!(video?shownVideos:shownImages).Contains(uri.AbsoluteUri)){
   args.Response=ResourceStatus(environment,403,"Forbidden");return;
  }
  FileStream opened=null;Stream responseBody=null;
  try{
   string folder=uri.Host==LocalWebBoundary.VideosHost?videoOutput:imageOutput;
   opened=LocalWebBoundary.OpenMedia(folder,name,video);
   long length=opened.Length,start,count;
   string range=args.Request.Headers.Contains("Range")?args.Request.Headers.GetHeader("Range"):"";
   if(!LocalWebBoundary.ByteRange(range,length,out start,out count)){
    args.Response=environment.CreateWebResourceResponse(new MemoryStream(),416,"Range Not Satisfiable",
      "Content-Range: bytes */"+length.ToString(CultureInfo.InvariantCulture)+"\r\nContent-Length: 0\r\nCache-Control: no-store\r\n");
    return;
   }
   bool partial=!String.IsNullOrEmpty(range);
   string headers="Content-Type: "+(video?"video/mp4":"image/png")+"\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nAccept-Ranges: bytes\r\nContent-Length: "+
    count.ToString(CultureInfo.InvariantCulture)+"\r\n";
   if(partial)headers+="Content-Range: bytes "+start.ToString(CultureInfo.InvariantCulture)+"-"+(start+count-1).ToString(CultureInfo.InvariantCulture)+"/"+length.ToString(CultureInfo.InvariantCulture)+"\r\n";
   if(head)responseBody=new MemoryStream();
   else{responseBody=new LocalMediaBody(opened,start,count);opened=null;}
   args.Response=environment.CreateWebResourceResponse(responseBody,partial?206:200,partial?"Partial Content":"OK",headers);
   responseBody=null;
  }catch(IOException){args.Response=ResourceStatus(environment,404,"Not Found");}
   catch(UnauthorizedAccessException){args.Response=ResourceStatus(environment,404,"Not Found");}
   catch(ArgumentException){args.Response=ResourceStatus(environment,404,"Not Found");}
  finally{if(opened!=null)opened.Dispose();if(responseBody!=null)responseBody.Dispose();}
 }
 static CoreWebView2WebResourceResponse ResourceStatus(CoreWebView2Environment environment,int code,string reason){
  return environment.CreateWebResourceResponse(new MemoryStream(),code,reason,
    "Content-Type: text/plain\r\nContent-Length: 0\r\nCache-Control: no-store\r\n");
 }
}
