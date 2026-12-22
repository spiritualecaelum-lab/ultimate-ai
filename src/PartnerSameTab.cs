using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;

internal sealed partial class ReferenceWindow {
 IntPtr partnerSearchWindow,partnerSearchForegroundHook;
 PartnerSearchForegroundCallback partnerSearchForegroundCallback;
 delegate void PartnerSearchForegroundCallback(IntPtr hook,uint evt,IntPtr hwnd,int objectId,int childId,uint tid,uint time);
 bool TrackPartnerActionSession(){
  if(captureDir!=null)return true;
  if(!PartnerCanActNow())return false;
  if(partnerSearchForegroundHook!=IntPtr.Zero)return true;
  if(partnerLive){ObservePartnerSearchWindow(PartnerGetForegroundWindow());if(!partnerLive)return false;}
  partnerSearchForegroundCallback=(hook,evt,hwnd,obj,child,tid,time)=>{
   if(hwnd!=PartnerGetForegroundWindow())return;
   if(partnerLive)ObservePartnerSearchWindow(hwnd);
   else PartnerCheckScreen(InspectPartnerScreen(hwnd));
  };
  partnerSearchForegroundHook=PartnerSearchSetWinEventHook(3,3,IntPtr.Zero,partnerSearchForegroundCallback,0,0,0);
  if(partnerSearchForegroundHook!=IntPtr.Zero)return true;
  PartnerStop(false,"Partner stopped because it could not verify which app is active.");return false;
 }
 void StopPartnerSearchForegroundTracking(){
  if(partnerSearchForegroundHook!=IntPtr.Zero){
   PartnerSearchUnhookWinEvent(partnerSearchForegroundHook);
   partnerSearchForegroundHook=IntPtr.Zero;
  }
  partnerSearchForegroundCallback=null;ClearPartnerSearchWindow();
 }
 uint partnerSearchPid;
 long partnerSearchProcessStart;
 void ClearPartnerSearchWindow(){partnerSearchWindow=IntPtr.Zero;partnerSearchPid=0;partnerSearchProcessStart=0;}
 void ObservePartnerSearchWindow(IntPtr window){
  try{
   if(window!=IntPtr.Zero && window==PartnerGetForegroundWindow() && IsPartnerForeground())return;
   if(partnerLive){
    var destination=InspectPartnerScreen(window);
    if(!PartnerCheckScreen(destination))return;
    if(partnerFrame!=null&&!partnerFrameTarget.Same(destination))ForgetPartnerFrame();
   }
   ObservePartnerControlWindow(window);
   ClearPartnerSearchWindow();
   if(window==IntPtr.Zero||window!=PartnerGetForegroundWindow())return;
   uint pid;PartnerGetWindowThreadProcessId(window,out pid);
   using(var p=Process.GetProcessById((int)pid)){
    if(!IsPartnerSearchBrowser(p.ProcessName))return;
    partnerSearchWindow=window;partnerSearchPid=pid;partnerSearchProcessStart=p.StartTime.ToUniversalTime().Ticks;
   }
  }catch{ClearPartnerSearchWindow();}
 }
 static bool IsPartnerSearchBrowser(string name){
  return String.Equals(name,"chrome",StringComparison.OrdinalIgnoreCase)||String.Equals(name,"msedge",StringComparison.OrdinalIgnoreCase);
 }
 internal static bool IsPartnerYouTubePage(Uri uri){
  return uri!=null && uri.Scheme==Uri.UriSchemeHttps && uri.UserInfo.Length==0 && uri.IsDefaultPort &&
   (uri.IdnHost=="www.youtube.com"||uri.IdnHost=="youtube.com"||uri.IdnHost=="m.youtube.com");
 }
 static bool IsPartnerYouTubeAddress(string value){
  if(String.IsNullOrWhiteSpace(value))return false;
  value=value.Trim();
  if(!value.Contains("://"))value="https://"+value;
  Uri uri;
  return Uri.TryCreate(value,UriKind.Absolute,out uri)&&IsPartnerYouTubePage(uri);
 }
 enum PartnerTabResult {Unavailable,Sent,Interrupted}
 bool PartnerSearchWindowMatches(IntPtr window){
  if(window==IntPtr.Zero||window!=partnerSearchWindow)return false;
  uint pid;PartnerGetWindowThreadProcessId(window,out pid);
  if(pid==0||pid!=partnerSearchPid)return false;
  using(var p=Process.GetProcessById((int)pid)){
   return IsPartnerSearchBrowser(p.ProcessName)&&partnerSearchProcessStart==p.StartTime.ToUniversalTime().Ticks;
  }
 }
 AutomationElement FindPartnerBrowserAddress(IntPtr window){
  var root=AutomationElement.FromHandle(window);
  if(root==null||root.Current.NativeWindowHandle!=window.ToInt64()||root.Current.ProcessId!=(int)partnerSearchPid)return null;
  var walker=TreeWalker.ControlViewWalker;
  var scan=new Queue<Tuple<AutomationElement,int>>();
  scan.Enqueue(Tuple.Create(root,0));
  AutomationElement found=null;
  var sw=Stopwatch.StartNew();
  int limit=240;
  while(scan.Count>0 && limit-->0 && sw.ElapsedMilliseconds<900){
   var item=scan.Dequeue();
   var e=item.Item1;
   var type=e.Current.ControlType;
   if(e.Current.ProcessId!=(int)partnerSearchPid||type==ControlType.Document||type==ControlType.TabItem)continue;
   if(type==ControlType.Edit){
    string id=e.Current.AutomationId,name=e.Current.Name;
    if(!e.Current.IsOffscreen && e.Current.IsEnabled &&
      (String.Equals(id,"addressEditBox",StringComparison.OrdinalIgnoreCase)||String.Equals(id,"view_1012",StringComparison.OrdinalIgnoreCase)||
       String.Equals(name,"Address and search bar",StringComparison.OrdinalIgnoreCase)||
       String.Equals(name,"Barra de direcciones y de búsqueda",StringComparison.OrdinalIgnoreCase)||
       String.Equals(name,"Barra de direcciones y búsqueda",StringComparison.OrdinalIgnoreCase))){
     if(found!=null)return null;
     found=e;
    }
    continue;
   }
   if(item.Item2==12)continue;
   var child=walker.GetFirstChild(e);
   for(int i=0;child!=null&&i<28&&sw.ElapsedMilliseconds<900;i++,child=walker.GetNextSibling(child))
    scan.Enqueue(Tuple.Create(child,item.Item2+1));
  }
  return scan.Count==0?found:null;
 }
 bool HasVerifiedActivePartnerYouTube(){
  if(!partnerLive)return false;
  try{
   var front=PartnerGetForegroundWindow();
   if(front!=partnerSearchWindow&&!IsPartnerForeground())return false;
   var window=partnerSearchWindow;
   if(!PartnerSearchWindowMatches(window)||IsPartnerProtectedScreen(window))return false;
   var bar=FindPartnerBrowserAddress(window); object raw;
   return bar!=null&&bar.TryGetCurrentPattern(ValuePattern.Pattern,out raw)&&
    IsPartnerYouTubeAddress(((ValuePattern)raw).Current.Value)&&PartnerGetForegroundWindow()==front;
  }catch{return false;}
 }
 PartnerTabResult TryPartnerReuseYouTubeTab(Uri destination,string browser=null,Uri expectedPage=null){
  bool results=IsPartnerYouTubePage(destination)&&destination.AbsolutePath=="/results"&&destination.Query.StartsWith("?search_query=",StringComparison.Ordinal);
  bool watch=expectedPage!=null&&IsPartnerYouTubePage(expectedPage)&&expectedPage.AbsolutePath=="/results"&&PartnerMediaRequest.CanonicalVideo(destination.AbsoluteUri)==destination;
  if(!partnerLive||(!results&&!watch))return PartnerTabResult.Unavailable;
   var epoch=partnerLiveEpoch;var gate=partnerSessionPolicy.Generation;
   if(!PartnerCanActNow())return PartnerTabResult.Interrupted;
  Func<string,bool> validAddress=address=>{
   if(!IsPartnerYouTubeAddress(address))return false;
   if(expectedPage==null)return true;
   var rawAddress=address.Trim();
   if(!rawAddress.Contains("://"))rawAddress="https://"+rawAddress;
   Uri current;
   return Uri.TryCreate(rawAddress,UriKind.Absolute,out current)&&current==expectedPage;
  };
    bool modified=false;
  try{
   var front=PartnerGetForegroundWindow();
   if(!IsPartnerForeground())ObservePartnerSearchWindow(front);
   var window=partnerSearchWindow;
   if(!PartnerSearchWindowMatches(window)||IsPartnerProtectedScreen(window))return PartnerTabResult.Unavailable;
   if(browser!=null){using(var p=Process.GetProcessById((int)partnerSearchPid)){if(!String.Equals(p.ProcessName,browser=="Chrome"?"chrome":"msedge",StringComparison.OrdinalIgnoreCase))return PartnerTabResult.Unavailable;}}
   var bar=FindPartnerBrowserAddress(window);
   object raw;
   if(bar==null||!bar.TryGetCurrentPattern(ValuePattern.Pattern,out raw))return PartnerTabResult.Unavailable;
   var value=(ValuePattern)raw;
   if(value.Current.IsReadOnly||!validAddress(value.Current.Value))return PartnerTabResult.Unavailable;
   var now=PartnerGetForegroundWindow();
   if(now!=front&&now!=window)return PartnerTabResult.Interrupted;
   if(now!=window){
    if(!IsPartnerForeground()||!PartnerFocusSearchWindow(window))return PartnerTabResult.Unavailable;
   }
   if(PartnerGetForegroundWindow()!=window||!PartnerSearchWindowMatches(window))return PartnerTabResult.Interrupted;
   if(!validAddress(value.Current.Value))return PartnerTabResult.Interrupted;
   bar.SetFocus();
   if(PartnerGetForegroundWindow()!=window||!bar.Current.HasKeyboardFocus||!validAddress(value.Current.Value))
    return PartnerTabResult.Interrupted;
   if(!PartnerLiveCurrent(epoch,gate)||!PartnerCanActNow())return PartnerTabResult.Interrupted;
    modified=true;
   value.SetValue(destination.AbsoluteUri);
   if(PartnerGetForegroundWindow()!=window||!bar.Current.HasKeyboardFocus||
      !String.Equals(value.Current.Value,destination.AbsoluteUri,StringComparison.Ordinal))return PartnerTabResult.Interrupted;
   if(PartnerKeyIsDown(0x10)||PartnerKeyIsDown(0x11)||PartnerKeyIsDown(0x12)||PartnerKeyIsDown(0x5B)||PartnerKeyIsDown(0x5C))
    return PartnerTabResult.Interrupted;
       if(!PartnerLiveCurrent(epoch,gate)||!PartnerCanActNow())return PartnerTabResult.Interrupted;
    System.Windows.Forms.SendKeys.SendWait("{ENTER}");
   return PartnerTabResult.Sent;
  }catch{return modified?PartnerTabResult.Interrupted:PartnerTabResult.Unavailable;}
 }
 static bool PartnerKeyIsDown(int key){return (PartnerSearchKeyState(key)&0x8000)!=0;}
 [DllImport("user32.dll",EntryPoint="SetWinEventHook")]static extern IntPtr PartnerSearchSetWinEventHook(uint eventMin,uint eventMax,IntPtr module,PartnerSearchForegroundCallback callback,uint pid,uint tid,uint flags);
 [DllImport("user32.dll",EntryPoint="UnhookWinEvent")]static extern bool PartnerSearchUnhookWinEvent(IntPtr hook);
 [DllImport("user32.dll",EntryPoint="SetForegroundWindow")]static extern bool PartnerFocusSearchWindow(IntPtr window);
 [DllImport("user32.dll",EntryPoint="GetAsyncKeyState")]static extern short PartnerSearchKeyState(int key);
}
