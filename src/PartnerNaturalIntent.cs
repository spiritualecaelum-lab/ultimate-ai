using System;
using System.Linq;
using System.Text.RegularExpressions;

// Convert explicit conversational requests into existing app/web command syntax.
// Never accepts model or page content; caller passes only the user's typed message.
internal static class PartnerNaturalIntent {
 const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
 const string Apps=@"(?:google chrome|microsoft edge|roblox player|googlechrome|chrome|edge|roblox|steam|discord|notepad|calculator)";
 const string Sites=@"(?:youtube|google|wikipedia|github|reddit|twitch|chatgpt)";
 const string Browser=@"(?<browser>(?:google\s+)?chrome|(?:microsoft\s+)?edge)";
 const string Retrieval=@"(?:pull\s+up|bring\s+up|find(?:\s+me)?|look\s+up|show\s+me|search(?:\s+for)?)";
 static bool CanUseMediaSearch(string value){
  return value.Length>0&&value.Length<=250&&!Regex.IsMatch(value,@"\A(?:out\s+how|out\s+why|if|whether|who|what|why|when|where|how|is|was|were|do|does|did|can|could|would|should|will|tell|explain|describe|compare|give|help|don't|don’t|never|not)\b",Options);
 }
 public static bool WantsYouTubePlayback(string original,string normalized) {
  if(String.IsNullOrWhiteSpace(original)||String.IsNullOrWhiteSpace(normalized)||
    !normalized.StartsWith("search YouTube for ",StringComparison.OrdinalIgnoreCase))return false;
  string text=original.Trim();
  text=Regex.Replace(text,@"\A(?:(?:please|hey\s+partner)[,\s]+|(?:can|could|would)\s+you\s+){1,2}","",Options);
  text=Regex.Replace(text,@"(?:,\s*|\s+)please[.!?]?\z","",Options);
  if(Regex.IsMatch(text,@"\Aplay\s+\S",Options))return true;
  if(Regex.IsMatch(text,@"\A(?:"+Retrieval+@"|open|launch|start|put)\s+",Options)||text.EndsWith("?",StringComparison.Ordinal))return false;
  return CanUseMediaSearch(text)&&Regex.IsMatch(text,@"\A.+\s+by\s+.{1,80}[.!]?\z",Options)&&
    !Regex.IsMatch(text,@"\b(?:is|are|was|were|performed|written|recorded|released)\s+by\b",Options);
 }
 public static string Normalize(string original,Func<bool> hasYouTubeContext=null) {
  if(String.IsNullOrWhiteSpace(original)||original.Length>500||original.Any(Char.IsControl))return original;
  string text=original.Trim();
  text=Regex.Replace(text,@"\A(?:(?:please|hey\s+partner)[,\s]+|(?:can|could|would)\s+you\s+){1,2}","",Options);
  text=Regex.Replace(text,@"(?:,\s*|\s+)please[.!?]?\z","",Options);
  text=Regex.Replace(text,@"(?<=[\p{L}\p{N}])\?\z","",Options);
  // One search is supported, not a series of actions disguised as its query.
  if(Regex.IsMatch(text,@"(?:\b(?:and\s+then|then)\s+(?:open|launch|click|delete|send|run|search|play|close|install|go)\b|;)",Options))return original;
  var m=Regex.Match(text,@"\A"+Retrieval+@"\s+(?<query>.+?)\s+(?:on|in|using)\s+(?<service>YouTube|Google)(?<tab>\s+in\s+(?:this|the\s+same)\s+tab)?(?:\s+(?:in|on|using)\s+"+Browser+@")?[.!]?\z",Options);
  if(m.Success){
   var query=m.Groups["query"].Value;
   bool youtube=m.Groups["service"].Value.Equals("YouTube",StringComparison.OrdinalIgnoreCase);
   if(query.Length<=250&&!Regex.IsMatch(query,@"\A(?:out\s+how|out\s+why|whether|how\s+(?:do|does|can|to)|why\s+(?:do|does|is))\b",Options)&&(!m.Groups["tab"].Success||youtube))
    return (youtube?"search YouTube for ":"search the web for ")+query+(m.Groups["tab"].Success?" in this tab":"")+(m.Groups["browser"].Success?" in "+m.Groups["browser"].Value:"");
  }
  // Bare title+artist and play/find aliases are text searches, never playback commands.
  bool question=text.EndsWith("?",StringComparison.Ordinal)||original.TrimEnd().EndsWith("?",StringComparison.Ordinal);
  bool politeRequest=Regex.IsMatch(original.TrimStart(),@"\A(?:(?:please|hey\s+partner)[,\s]+)?(?:can|could|would)\s+you\s+(?:play|find|search|pull\s+up|look\s+up)\b",Options);
  var media=Regex.Match(text,@"\A(?:(?<verb>"+Retrieval+@"|play)\s+)?(?<term>.+?)\s+(?:on|in)\s+YouTube(?<tab>\s+in\s+(?:this|the\s+same)\s+tab)?(?:\s+(?:in|on|using)\s+"+Browser+@")?[.!]?\z",Options);
  if(media.Success&&(!question||politeRequest)&&CanUseMediaSearch(media.Groups["term"].Value)){
   var term=media.Groups["term"].Value;
   bool explicitRetrieval=media.Groups["verb"].Success;
   if(explicitRetrieval||Regex.IsMatch(term,@"\A.+\s+by\s+.{1,80}\z",Options))
    return "search YouTube for "+term+(media.Groups["tab"].Success?" in this tab":"")+(media.Groups["browser"].Success?" in "+media.Groups["browser"].Value:"");
  }
  media=Regex.Match(text,@"\A(?:(?<verb>"+Retrieval+@"|play)\s+)?(?<term>[^?]+?)\s*[.!]?\z",Options);
  if(media.Success&&(!question||politeRequest)&&CanUseMediaSearch(media.Groups["term"].Value)&&
      Regex.IsMatch(media.Groups["term"].Value,@"\A.+\s+by\s+.{1,80}\z",Options)&&!Regex.IsMatch(media.Groups["term"].Value,@"\b(?:is|are|was|were|performed|written|recorded|released)\s+by\b",Options)&&hasYouTubeContext!=null&&hasYouTubeContext())
   return "search YouTube for "+media.Groups["term"].Value;
  m=Regex.Match(text,@"\A(?:pull\s+up|bring\s+up|show\s+me|take\s+me\s+to|go\s+to|open|start|launch)\s+(?:(?:the\s+)?(?:app|game)\s+)?(?<app>"+Apps+@")(?:\s+for\s+me)?[.!]?\z",Options);
  if(m.Success){
   var app=m.Groups["app"].Value;
   // 'Open Steam' already means the website; only conversational aliases or explicit app/game wording change routing.
   if(!app.Equals("steam",StringComparison.OrdinalIgnoreCase)||!Regex.IsMatch(text,@"\Aopen\s+steam[.!]?\z",Options))
    return "open app "+(app.Equals("googlechrome",StringComparison.OrdinalIgnoreCase)?"Chrome":app);
  }
  m=Regex.Match(text,@"\A(?:pull\s+up|bring\s+up|show\s+me|open|visit|go\s+to|take\s+me\s+to)\s+(?:the\s+)?(?<site>"+Sites+@")(?:\s+(?:website|site))?(?:\s+for\s+me)?[.!]?\z",Options);
  if(m.Success)return "open "+m.Groups["site"].Value;
  m=Regex.Match(text,@"\A(?:look\s+up|find\s+me|google)\s+(?<query>.+?)(?:\s+on\s+the\s+web)?\z",Options);
  if(m.Success&&(m.Groups["query"].Value.Length<=250)&&!Regex.IsMatch(m.Groups["query"].Value,@"\A(?:out\s+how|out\s+why|whether|how\s+(?:do|does|can|to)|why\s+(?:do|does|is))\b",Options)&&!Regex.IsMatch(text,@"\s+(?:in|on|using)\s+"+Browser+@"[.!]?\z",Options))
   return "search the web for "+m.Groups["query"].Value;
  return original;
 }
}
