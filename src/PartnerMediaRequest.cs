using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

internal sealed class PartnerMediaRequest {
 internal string Query,Title,Artist,Service;
 const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
 internal static PartnerMediaRequest Parse(string raw,bool youtubeContext) {
  if(String.IsNullOrWhiteSpace(raw)||raw.Length>500||Regex.IsMatch(raw,@"[\p{Cc};]",Opt))return null;
  var text=raw.Trim();
  if(text.EndsWith("?")&&!Regex.IsMatch(text,@"^(?:(?:please|hey partner)[,\s]+)?(?:can|could|would) you\s+(?:play|open|launch|visit|go|bring|pull|put)\b",Opt))return null;
  text=Regex.Replace(text,@"^(?:(?:please|hey\s+partner)[,\s]+|(?:can|could|would)\s+you\s+){1,2}","",Opt);
  text=Regex.Replace(text,@"(?:,\s*|\s+)please[.!?]?$","",Opt).TrimEnd('!','?');
  // Opening one of these services followed by play is one music request, not two browser actions.
  var compound=Regex.Match(text,@"^(?:open|launch|visit|go\s+to|go\s+on|bring\s+up|pull\s+up)\s+(YouTube|Spotify|SoundCloud)(?:\s*,\s*(?:and\s+|then\s+)?|\s+and\s+(?:then\s+)?|\s+then\s+)((?:play|put\s+on)\s+.+)$",Opt);
  string requestedService=compound.Success?compound.Groups[1].Value.ToLowerInvariant():null;
  if(compound.Success)text=compound.Groups[2].Value;
  if(Regex.IsMatch(text,@"\b(?:and\s+then|then)\s+(?:play|open|search|run|click|delete|close|install|send|go|shut|exit)\b",Opt))return null;
  var verb=Regex.Match(text,@"^(?:play|put\s+on)\s+(.+)$",Opt);
  if(verb.Success)text=verb.Groups[1].Value.Trim();
  var service=Regex.Match(text,@"\s+(?:on|in|using|via)\s+(YouTube|Spotify|SoundCloud)[.!]?$",Opt);
  if(service.Success){
   var explicitService=service.Groups[1].Value.ToLowerInvariant();
   if(requestedService!=null&&requestedService!=explicitService)return null;
   requestedService=explicitService;
   text=text.Substring(0,service.Index).Trim();
  }
  else if(Regex.IsMatch(text,@"\s+(?:on|via|using)\s+(?:YouTube Music|Apple Music|Tidal|Deezer|Bandcamp|Amazon Music)[.!]?$",Opt))return null;
  var by=Regex.Match(text,verb.Success?@"^(.{1,160})\s+(?:by|from)\s+(.{1,80})$":@"^(.{1,160})\s+by\s+(.{1,80})$",Opt);
  if(!verb.Success&&(!(youtubeContext||service.Success)||!by.Success||
    Regex.IsMatch(text,@"^(?:find|show|tell|search|look|pull|bring|what|who|why|where|when|how|is|was|explain|describe|compare|give|help|could|would|do|does|did|open|launch|stop|never|not|don|dont|no|avoid)\b|\b(?:is|are|was|were|performed|written|recorded|released)\s+by\b",Opt)))return null;
  if(text.Length==0||text.Length>220||Regex.IsMatch(text,@"^(?:https?://|www\.|what|who|information about)\b",Opt))return null;
  var p=new PartnerMediaRequest {Query=by.Success?by.Groups[1].Value+" by "+by.Groups[2].Value:text,Title=by.Success?by.Groups[1].Value:text,Artist=by.Success?by.Groups[2].Value:"",Service=requestedService??"youtube"};
  return Key(p.Title).Length==0?null:p;
 }
 internal Uri Results() {
  var q=Uri.EscapeDataString(Query);
  return new Uri(Service=="spotify"?"https://open.spotify.com/search/"+q:Service=="soundcloud"?"https://soundcloud.com/search/sounds?q="+q:"https://www.youtube.com/results?search_query="+q);
 }
 internal bool IsSameSearch(Uri uri) {
  return ReferenceWindow.IsPartnerYouTubePage(uri)&&uri.AbsolutePath=="/results"&&
   String.Equals(HttpUtility.ParseQueryString(uri.Query)["search_query"],Query,StringComparison.Ordinal);
 }
 internal static string Key(string val) {
  var b=new StringBuilder(); bool sep=true;
  foreach(char c in (val??"").Normalize(NormalizationForm.FormD).ToLowerInvariant()){
   if(CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.NonSpacingMark)continue;
   if(Char.IsLetterOrDigit(c)){b.Append(c);sep=false;}else if(!sep){b.Append(' ');sep=true;}
  }
  return b.ToString().Trim();
 }
 static bool Has(string hay,string needle){return needle.Length!=0&&(" "+hay+" ").Contains(" "+needle+" ");}
 internal int Score(string label) {
  var originalLabel=Key(label);
  var l=Key(Regex.Replace(label??"", @"\s*\([^()]{1,60}\)", " ")); var title=Key(Title); var artist=Key(Artist);
  var liveRequest=Regex.Match(title,@"^(.+?)\s+live(?:\s+version)?$");
  bool liveLabel=Regex.IsMatch(label??"",@"[\(\[]\s*live\b|\blive\s+(?:at|from|in|on|version|performance)\b",Opt);
  if(liveRequest.Success){
   if(!liveLabel)return 0;
   title=liveRequest.Groups[1].Value;
  }else if(liveLabel&&!Has(title,"live"))return 0;
  if(l.Length==0||!Has(l,title))return 0;
  foreach(var variant in new[]{"reaction","karaoke","cover","cover version","nightcore","slowed","sped up","instrumental","tutorial","loop","remix","1 hour"})
   if(Has(originalLabel,variant)&&!Has(title,variant))return 0;
  if(artist.Length>0&&!Has(l,artist))return 0;
  bool lyricsVariant=(Has(originalLabel,"lyrics")||Has(originalLabel,"lyric video"))&&
    !Has(title,"lyrics")&&!Has(title,"lyric video");
  if(l==title)return lyricsVariant?2:5;
  var segment=Regex.Split(l,@"\b(?:official music video|official video|official audio|m v|music video|lyrics|lyric video|[0-9]+ (?:hours?|minutes?|seconds?))\b")[0].Trim();
  var exact=segment==title||(artist.Length>0&&(segment==artist+" "+title||segment==title+" "+artist||segment==title+" by "+artist));
    if(!exact&&artist.Length==0){
   var halves=Regex.Split(label??"", @"\s+[-–—]\s+");
   if(halves.Length==2){
    var after=Key(Regex.Replace(halves[1],@"\s*\([^()]{1,60}\)"," "));
    var suffix=Regex.Split(after,@"\b(?:official music video|official video|official audio|m v|music video|lyrics|lyric video|[0-9]+ (?:hours?|minutes?|seconds?))\b")[0].Trim();
    exact=suffix==title&&(Has(l,"official music video")||Has(l,"official video")||Has(l,"m v")||Has(l,"official audio"));
   }
  }
  if(!exact)return 0;
  if(liveRequest.Success)return 5;
  if(lyricsVariant)return 2;
  if((Has(originalLabel,"live")||Has(originalLabel,"concert")||Has(originalLabel,"ball")||Has(originalLabel,"remaster")||Has(originalLabel,"performance"))&&
    !(Has(title,"live")||Has(title,"concert")||Has(title,"remaster")||Has(title,"performance")))return 1;
  if(Has(originalLabel,"audio")&&!Has(title,"audio"))return 3;
  return (Has(originalLabel,"official music video")||Has(originalLabel,"official video")||Has(originalLabel,"m v"))?7:Has(originalLabel,"official audio")?6:5;
 }
 internal static Uri CanonicalVideo(string link){
  Uri uri;
  if(!Uri.TryCreate(link,UriKind.Absolute,out uri)||!ReferenceWindow.IsPartnerYouTubePage(uri)||uri.AbsolutePath!="/watch")return null;
  var query=HttpUtility.ParseQueryString(uri.Query);
  var id=query["v"];
  if(!Regex.IsMatch(id??"",@"\A[A-Za-z0-9_-]{11}\z"))return null;
  return new Uri("https://www.youtube.com/watch?v="+id);
 }
 internal bool IsArtistChannel(string label) {
  var artist=Key(Artist).Replace(" ","");
  if(artist.Length<2)return false;
  var name=Regex.Replace(Key(label),@"^(?:go to channel|ir al canal|visit channel)\s+","",Opt).Replace(" ","");
  return name==artist||name==artist+"vevo"||name==artist+"official"||name==artist+"topic";
 }
 internal sealed class Candidate {
  internal string Label,Link,Channel;
  internal bool Official;
 }
 internal Uri Pick(IEnumerable<Candidate> links) {
  int best=0;
  var winners=new HashSet<string>(StringComparer.Ordinal);
  foreach(var item in links){
   var score=Score(item.Label);var uri=CanonicalVideo(item.Link);
   if(uri==null||score==0)continue;
   if(IsArtistChannel(item.Channel))score+=item.Official?24:8;
   if(score<best)continue;
   if(score>best){winners.Clear();best=score;}
   winners.Add(uri.AbsoluteUri);
  }
  if(winners.Count!=1)return null;
  foreach(string url in winners)return new Uri(url);
  return null;
 }
  internal Uri Pick(IEnumerable<KeyValuePair<string,string>> links) {
  int best=0; var winners=new HashSet<string>(StringComparer.Ordinal);
  foreach(var pair in links){
   var score=Score(pair.Key);var uri=CanonicalVideo(pair.Value);
   if(uri==null||score==0||score<best)continue;
   if(score>best){winners.Clear();best=score;}
   winners.Add(uri.AbsoluteUri);
  }
  if(winners.Count!=1)return null;
  foreach(string url in winners)return new Uri(url);
  return null;
 }
}
