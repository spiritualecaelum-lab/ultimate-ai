using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 Uri partnerWebQaTarget;
 bool partnerRecentYouTube;
 long partnerSearchContextAt;
 void ResetPartnerSearchContext(){partnerRecentYouTube=false;partnerSearchContextAt=0;ClearPartnerSearchWindow();}
 bool HasRecentPartnerYouTube(){
  return partnerRecentYouTube && Stopwatch.GetTimestamp()-partnerSearchContextAt < 600L*Stopwatch.Frequency;
 }
 void RememberPartnerWebTarget(Uri uri){
  string host=uri.IdnHost.TrimEnd('.');
  partnerRecentYouTube=host.Equals("youtube.com",StringComparison.OrdinalIgnoreCase)||host.EndsWith(".youtube.com",StringComparison.OrdinalIgnoreCase);
  partnerSearchContextAt=partnerRecentYouTube?Stopwatch.GetTimestamp():0;
 }
 static readonly Dictionary<string,string> PartnerSites=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
  {"youtube","https://www.youtube.com/"},{"google","https://www.google.com/"},{"wikipedia","https://www.wikipedia.org/"},
  {"github","https://github.com/"},{"reddit","https://www.reddit.com/"},{"twitch","https://www.twitch.tv/"},
  {"steam","https://store.steampowered.com/"},{"chatgpt","https://chatgpt.com/"}
 };
 static bool ParsePartnerWebsite(string input,out Uri target,out string reason){
  return ParsePartnerWebsite(input,false,out target,out reason);
 }
 static bool ParsePartnerWebsite(string input,bool preferYouTube,out Uri target,out string reason){
  target=null;reason=null;if(String.IsNullOrWhiteSpace(input))return false;
  string text=input.Trim();
  const RegexOptions options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
  const string prefix=@"\A(?:please\s+|can you\s+|could you\s+)?";
  var youtube=Regex.Match(text,prefix+@"search\s+(?:on\s+)?youtube\s+for\s+(.+?)\s*\z",options);
  var web=Regex.Match(text,prefix+@"(?:search\s+(?:the\s+)?web\s+for|look up)\s+(.+?)\s*\z",options);
  var contextual=Regex.Match(text,prefix+@"search\s+(?:for\s+)?(.+?)\s*\z",options);
  Match search=youtube.Success?youtube:web.Success?web:contextual;
  if(search.Success){
   var term=search.Groups[1].Value.Trim();
   if(term.Length==0||term.Length>250||term.Any(Char.IsControl)){reason="Enter a single search of 1 to 250 characters.";return true;}
   bool useYoutube=youtube.Success||(!web.Success&&preferYouTube);
   target=new Uri((useYoutube?"https://www.youtube.com/results?search_query=":"https://www.google.com/search?q=")+Uri.EscapeDataString(term));return true;
  }
  var m=Regex.Match(text,@"\A(?:please\s+|can you\s+|could you\s+)?(?:open|go to|visit|navigate to|take me to|launch)\s+(.+?)\s*\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  string addr=text;
  if(m.Success){
   addr=m.Groups[1].Value.Trim();
   addr=Regex.Replace(addr,@"\A(?:the\s+)?(?:website|site|url|web page|webpage)(?:\s+|\z)", "", RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   addr=Regex.Replace(addr,@"(?:\s+(?:website|site|webpage|web page)|\s+please|\s+in (?:my |the )?(?:default )?browser)[.!?]*\z","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   addr=addr.Trim().Trim('"','\'','<','>');
   if(addr.EndsWith(".")&&!addr.Contains("://"))addr=addr.TrimEnd('.');
  }else if(!Regex.IsMatch(text,@"\A(?:https?://|www\.)\S+\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return false;
  string known;if(PartnerSites.TryGetValue(addr,out known))addr=known;
  if(String.IsNullOrWhiteSpace(addr)||addr.Any(c=>Char.IsWhiteSpace(c)||Char.IsControl(c))||addr.IndexOfAny(new[]{'\\','"','<','>'})>=0){reason="Send the website address, for example: open wikipedia.org.";return true;}
  if(!addr.Contains("://")){
   if(!Regex.IsMatch(addr,@"\A[\p{L}\p{Nd}](?:[\p{L}\p{Nd}-]*[\p{L}\p{Nd}])?(?:\.[\p{L}\p{Nd}](?:[\p{L}\p{Nd}-]*[\p{L}\p{Nd}])?)+(?:[:/?#].*)?\z",RegexOptions.CultureInvariant)){
    reason="I need a website address for that. Try: open https://example.com.";
    return true;
   }
   addr="https://"+addr;
  }
  Uri uri;
  if(!Uri.TryCreate(addr,UriKind.Absolute,out uri)||(uri.Scheme!=Uri.UriSchemeHttps&&uri.Scheme!=Uri.UriSchemeHttp)||uri.UserInfo.Length!=0||uri.HostNameType!=UriHostNameType.Dns||!uri.IdnHost.Contains(".")||uri.IsLoopback||uri.AbsoluteUri.Length>2048){
   reason="Use a normal HTTP or HTTPS website address, without credentials.";
   return true;
  }
  target=uri;return true;
 }
 static string ExtractPartnerNamedBrowser(ref string text){
  var m=Regex.Match(text??"", @"\A\s*((?:please\s+|can you\s+|could you\s+)?(?:search\s+|look\s+up\s+).+?)\s+(?:in|on|using)\s+(?:(?:google|microsoft)\s+)?(chrome|edge)\s*[.!]?\s*\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(!m.Success)return null;
  text=m.Groups[1].Value.Trim();
  return String.Equals(m.Groups[2].Value,"chrome",StringComparison.OrdinalIgnoreCase)?"Chrome":"Edge";
 }
 const string PartnerPlaybackSearchNotice="I opened the YouTube results but did not start a video. Paste the exact video link to open it.";
 bool TryPartnerOpenWebsite(string text,bool playbackFallback=false){
  string browser=ExtractPartnerNamedBrowser(ref text);
  Uri target; string reason;
  bool recentYouTube=HasRecentPartnerYouTube();
  const string thisTab=@"\s+in\s+(?:this|the\s+same)\s+tab\s*[.!]?\s*\z";
  bool requireSameTab=Regex.IsMatch(text??"",thisTab,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)&&
      Regex.IsMatch(text??"", @"\A\s*(?:(?:please|can you|could you)\s+)?search\s+",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(requireSameTab)text=Regex.Replace(text,thisTab,"",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(!ParsePartnerWebsite(text,recentYouTube||requireSameTab,out target,out reason))return false;
  if(target==null){PartnerStatus("No website was opened.");PublishPartnerAnswer(reason,false);return true;}
  try{
   if(captureDir!=null)partnerWebQaTarget=target;
   else{
    bool youtubeSearch=IsPartnerYouTubePage(target)&&target.AbsolutePath=="/results"&&target.Query.StartsWith("?search_query=",StringComparison.Ordinal);
    if(youtubeSearch){
     var result=TryPartnerReuseYouTubeTab(target,browser);
     if(result!=PartnerTabResult.Unavailable){
      if(result==PartnerTabResult.Sent){
       RememberPartnerWebTarget(target);
       if(playbackFallback)PublishPartnerAnswer(PartnerPlaybackSearchNotice,false);else PublishPartnerRoutineSuccess("Search sent to the active YouTube tab.");
      }else{
       PartnerStatus("Search paused before opening a new tab.");
       PublishPartnerAnswer("The browser focus or address changed. Bring the YouTube tab forward and retry.",false);
      }
      return true;
     }
    }
    if(requireSameTab){
     PartnerStatus("Search not sent.");
     PublishPartnerAnswer("Bring the YouTube tab forward and retry.",false);
     return true;
    }
    // Windows dispatches a validated HTTP(S) URI to the default browser. Do not construct a command line.
    if(browser==null){
     using(var launch=Process.Start(new ProcessStartInfo(target.AbsoluteUri){UseShellExecute=true,ErrorDialog=false})){ }
    }else{
     var path=FindKnownPartnerApp(browser);
     if(path==null){PartnerStatus("Browser not found.");PublishPartnerAnswer("I did not find "+browser+" in its standard installation location.",false);return true;}
     // The parser constructs a fixed search HTTPS URL with an escaped query. Do not pass user-supplied flags or raw addresses.
     bool google=target.Scheme==Uri.UriSchemeHttps&&target.IdnHost=="www.google.com"&&target.AbsolutePath=="/search"&&target.Query.StartsWith("?q=",StringComparison.Ordinal);
     if(!youtubeSearch&&!google)throw new InvalidOperationException("Unsupported named-browser search.");
     using(var launch=Process.Start(new ProcessStartInfo(path,"\""+target.AbsoluteUri+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=System.IO.Path.GetDirectoryName(path)})){ }
    }
   }
   RememberPartnerWebTarget(target);
   if(playbackFallback){PartnerStatus("YouTube search requested.");PublishPartnerAnswer(PartnerPlaybackSearchNotice,false);}
   else if(recentYouTube&&IsPartnerYouTubePage(target)&&target.AbsolutePath=="/results"){
    PartnerStatus("Search sent to the browser.");
    PublishPartnerAnswer("Couldn’t reuse that tab. Search sent separately.",false);
   }else PublishPartnerRoutineSuccess("Website request sent to "+(browser??"your default browser")+".");
  }catch(Exception){
   PartnerStatus("Windows could not open the website.");PublishPartnerAnswer("Windows did not launch "+(browser??"your default browser")+".",false);
  }
  return true;
 }
}
