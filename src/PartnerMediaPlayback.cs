using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Automation;

internal sealed partial class ReferenceWindow {
 int partnerMediaVersion;
 struct PartnerMediaView {
  internal IntPtr Window;
  internal Uri Address;
 }
 bool TryPartnerMediaView(out PartnerMediaView view){
  view=new PartnerMediaView();
  try{
   var front=PartnerGetForegroundWindow();
   if(IsPartnerForeground())return false;
   if(front!=partnerSearchWindow)ObservePartnerSearchWindow(front);
   if(!PartnerSearchWindowMatches(front)||IsPartnerProtectedScreen(front))return false;
   var bar=FindPartnerBrowserAddress(front);
   if(bar==null)return false;
   object state;
   if(!bar.TryGetCurrentPattern(ValuePattern.Pattern,out state))return false;
   string val=((ValuePattern)state).Current.Value.Trim();
   if(!val.Contains("://"))val="https://"+val;
   Uri address;
   if(!Uri.TryCreate(val,UriKind.Absolute,out address)||!IsPartnerYouTubePage(address)||PartnerGetForegroundWindow()!=front)return false;
   view.Address=address;view.Window=front;return true;
  }catch{return false;}
 }
 internal static List<PartnerMediaRequest.Candidate> ReadPartnerMediaLinks(IntPtr hwnd,PartnerMediaRequest request){
  var results=new List<PartnerMediaRequest.Candidate>();
  var root=AutomationElement.FromHandle(hwnd);
  if(root==null)return results;
  var links=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Hyperlink));
  for(int n=0;n<Math.Min(links.Count,160);n++){
   var l=links[n];
   try{
    if(!l.Current.IsEnabled||l.Current.AutomationId!="video-title")continue;
    var name=l.Current.Name;
    if(String.IsNullOrWhiteSpace(name)||name.Length>450)continue;
    var val=l.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
    if(PartnerMediaRequest.CanonicalVideo(val)==null||request.Score(name)==0)continue;
    var candidate=new PartnerMediaRequest.Candidate{Label=name,Link=val};
    ReadPartnerResultChannel(l,candidate);
    results.Add(candidate);
   }catch(ElementNotAvailableException){}
  }
  return results;
 }
 static void ReadPartnerResultChannel(AutomationElement title,PartnerMediaRequest.Candidate match){
  var walker=TreeWalker.ControlViewWalker;
  var channelId=new PropertyCondition(AutomationElement.AutomationIdProperty,"channel-thumbnail");
  var titleId=new PropertyCondition(AutomationElement.AutomationIdProperty,"video-title");
  var badge=new OrCondition(new PropertyCondition(AutomationElement.NameProperty,"Official Artist Channel",PropertyConditionFlags.IgnoreCase),
   new PropertyCondition(AutomationElement.NameProperty,"Canal oficial de artista",PropertyConditionFlags.IgnoreCase),
   new PropertyCondition(AutomationElement.NameProperty,"Canal oficial del artista",PropertyConditionFlags.IgnoreCase));
  var node=title;
  for(int n=0;n<6;n++){
   node=walker.GetParent(node);
   if(node==null||node.Current.ControlType==ControlType.Document)break;
   var channels=node.FindAll(TreeScope.Descendants,channelId);
   if(channels.Count==0)continue;
   if(channels.Count!=1||node.FindAll(TreeScope.Descendants,titleId).Count!=1)break;
   var channel=channels[0];var label=channel.Current.Name;
   var raw=channel.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
   Uri address;
   if(!Uri.TryCreate(raw,UriKind.Absolute,out address)||!IsPartnerYouTubePage(address)||
       !(address.AbsolutePath.StartsWith("/@",StringComparison.Ordinal)||address.AbsolutePath.StartsWith("/channel/",StringComparison.Ordinal)))break;
   match.Channel=label;
   match.Official=node.FindFirst(TreeScope.Descendants,badge)!=null;
   break;
  }
 }
  static bool PartnerMediaLooksPlaying(IntPtr hwnd) {
  try {
   var root=AutomationElement.FromHandle(hwnd);if(root==null)return false;
   var query=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
    new OrCondition(new PropertyCondition(AutomationElement.NameProperty,"Pause (k)",PropertyConditionFlags.IgnoreCase),
     new PropertyCondition(AutomationElement.NameProperty,"Pausa (k)",PropertyConditionFlags.IgnoreCase),
     new PropertyCondition(AutomationElement.NameProperty,"Pausar (k)",PropertyConditionFlags.IgnoreCase)));
   var el=root.FindFirst(TreeScope.Descendants,query);
   return el!=null&&el.Current.IsEnabled;
  }catch{return false;}
 }
 static bool TryInvokePartnerMediaPlay(IntPtr hwnd,Func<bool> stillOnTrack) {
  try {
   if(PartnerGetForegroundWindow()!=hwnd||IsPartnerProtectedScreen(hwnd))return false;
   var root=AutomationElement.FromHandle(hwnd);if(root==null)return false;
   var options=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
    new OrCondition(new PropertyCondition(AutomationElement.NameProperty,"Play (k)",PropertyConditionFlags.IgnoreCase),
     new PropertyCondition(AutomationElement.NameProperty,"Reproducir (k)",PropertyConditionFlags.IgnoreCase)));
   var found=root.FindAll(TreeScope.Descendants,options);
   if(found.Count!=1||!found[0].Current.IsEnabled||PartnerGetForegroundWindow()!=hwnd)return false;
   object inv;
   if(!found[0].TryGetCurrentPattern(InvokePattern.Pattern,out inv))return false;
   if(!stillOnTrack()||PartnerGetForegroundWindow()!=hwnd)return false;
   ((InvokePattern)inv).Invoke();return true;
  }catch{return false;}
 }
  bool PartnerMediaCurrent(int version,int epoch) {
  return !IsDisposed&&partnerLive&&version==partnerMediaVersion&&epoch==partnerLiveEpoch&&PartnerCanActNow();
 }
 async Task HandlePartnerMedia(PartnerMediaRequest request,int version) {
  Uri results=request.Results();
  if(captureDir!=null){partnerWebQaTarget=results;return;}
  if(request.Service!="youtube"){
   try {
    using(var launch=Process.Start(new ProcessStartInfo(results.AbsoluteUri){UseShellExecute=true,ErrorDialog=false})){ }
    RememberPartnerWebTarget(results);
   }catch {
    PublishPartnerAnswer("Couldn't open that music service.",false);return;
   }
   PublishPartnerAnswer("I opened the "+(request.Service=="spotify"?"Spotify":"SoundCloud")+" search. Automatic playback isn't supported there yet.",false);
   return;
  }
  int epoch=partnerLiveEpoch;
  var sent=TryPartnerReuseYouTubeTab(results);
  if(sent==PartnerTabResult.Interrupted){
   PublishPartnerAnswer("The browser focus changed before I could search.",false);return;
  }
  if(sent==PartnerTabResult.Unavailable&&!TryPartnerOpenWebsite("open "+results.AbsoluteUri))return;
  RememberPartnerWebTarget(results);
  if(!partnerLive){PublishPartnerAnswer("I opened YouTube results. Start Partner to let it select a match.",false);return;}
  // Use only the foreground browser and this exact search. Recheck before every side effect.
  IntPtr verified=IntPtr.Zero;
  UInt32 verifiedPid=0;long verifiedStart=0;
  Uri match=null;
  string failure="No clear match.";
  var clock=Stopwatch.StartNew();
  while(clock.ElapsedMilliseconds<6500){
   await Task.Delay(350);
   if(!PartnerMediaCurrent(version,epoch))return;
   PartnerMediaView view;
   if(!TryPartnerMediaView(out view)||!request.IsSameSearch(view.Address)){
    if(verified!=IntPtr.Zero)break;
    continue;
   }
   if(verified==IntPtr.Zero){verified=view.Window;verifiedPid=partnerSearchPid;verifiedStart=partnerSearchProcessStart;}
   if(view.Window!=verified||verifiedPid!=partnerSearchPid||verifiedStart!=partnerSearchProcessStart)break;
   try{
    var scan=Task.Run(()=>ReadPartnerMediaLinks(verified,request));
    if(await Task.WhenAny(scan,Task.Delay(3800))!=scan){failure="YouTube results took too long to read.";break;}
    var links=await scan;
    if(!PartnerMediaCurrent(version,epoch))return;
    if(!TryPartnerMediaView(out view)||view.Window!=verified||!request.IsSameSearch(view.Address)||
      verifiedPid!=partnerSearchPid||verifiedStart!=partnerSearchProcessStart)break;
    match=request.Pick(links);
    if(match!=null){
     if(TryPartnerReuseYouTubeTab(match,null,view.Address)!=PartnerTabResult.Sent){failure="Found the track, but the tab changed.";break;}
     var watch=Stopwatch.StartNew();bool attemptedPlay=false;
     while(watch.ElapsedMilliseconds<5500){
      await Task.Delay(450);
      if(!PartnerMediaCurrent(version,epoch))return;
      if(!TryPartnerMediaView(out view)||view.Window!=verified||verifiedPid!=partnerSearchPid||verifiedStart!=partnerSearchProcessStart)break;
      var current=PartnerMediaRequest.CanonicalVideo(view.Address.AbsoluteUri);
      if(current!=match)continue;
      if(await Task.Run(()=>PartnerMediaLooksPlaying(verified))){
       if(PartnerMediaCurrent(version,epoch)&&TryPartnerMediaView(out view)&&view.Window==verified&&PartnerMediaRequest.CanonicalVideo(view.Address.AbsoluteUri)==match)
        PublishPartnerRoutineSuccess("YouTube playback started.");
       return;
      }
      if(!attemptedPlay&&watch.ElapsedMilliseconds>1300&&PartnerMediaCurrent(version,epoch)&&
       TryPartnerMediaView(out view)&&view.Window==verified&&PartnerMediaRequest.CanonicalVideo(view.Address.AbsoluteUri)==match)
              attemptedPlay=TryInvokePartnerMediaPlay(verified,()=>{
        PartnerMediaView active;
        return PartnerMediaCurrent(version,epoch)&&TryPartnerMediaView(out active)&&
         active.Window==verified&&verifiedPid==partnerSearchPid&&verifiedStart==partnerSearchProcessStart&&
         PartnerMediaRequest.CanonicalVideo(active.Address.AbsoluteUri)==match;
       });
           }
     if(PartnerMediaCurrent(version,epoch))PublishPartnerAnswer("Track opened, but playback wasn't confirmed.",false);
     return;
    }
   }catch{break;}
  }
  if(PartnerMediaCurrent(version,epoch))PublishPartnerAnswer(failure,false);
 }
}
