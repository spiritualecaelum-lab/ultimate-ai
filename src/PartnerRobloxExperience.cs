using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

internal sealed class PartnerRobloxRequest {
 internal string Title;
 internal ulong PlaceId;
 internal bool Launch;
 static readonly Dictionary<string,ulong> OfficialPlaces=new Dictionary<string,ulong>(StringComparer.OrdinalIgnoreCase) {
  {"Jujutsu Shenanigans",9391468976UL},{"DOORS",6516141723UL},
  {"RIVALS",17625359962UL},{"99 Nights in the Forest",79546208627805UL}
 };
 internal static PartnerRobloxRequest Parse(string raw){
  if(String.IsNullOrWhiteSpace(raw)||raw.Length>500||Regex.IsMatch(raw,@"[\p{Cc};]"))return null;
  const RegexOptions opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
  var text=Regex.Replace(raw.Trim(),@"\A(?:(?:please|hey\s+partner)[,\s]+|(?:can|could|would)\s+you\s+){1,2}","",opt);
  text=Regex.Replace(text,@"(?:,\s*|\s+)please[.!?]?\z","",opt).TrimEnd('.','!','?');
  const string title=@"(?<title>.+?)";
  var m=Regex.Match(text,@"\A(?:open|launch|join|play|select|start|find|search\s+for|show\s+me|pull\s+up)\s+(?:the\s+)?(?:game\s+|experience\s+)?"+title+
   @"\s+(?:on|in|inside|from)\s+Roblox(?:\s*(?:,|\band\b)\s*(?:then\s+)?(?:open\s+it(?:\s+and\s+play(?:\s+it)?)?|play(?:\s+it)?))?\z",opt);
  bool search=Regex.IsMatch(text,@"\A(?:find|search\s+for|show\s+me)\b",opt);
  if(!m.Success) m=Regex.Match(text,@"\A(?:open|launch|start)\s+Roblox\s+(?:and(?:\s+then)?|then)\s+(?:open|launch|join|play|start)\s+"+title+@"\z",opt);
  if(!m.Success)return null;
  var term=m.Groups["title"].Value.Trim().Trim('"','\'');
  if(term.Length<1||term.Length>120||Regex.IsMatch(term,@"https?://|\\|\b(?:and\s+then|then)\s+(?:open|click|delete|run|send|fight|farm)\b|\b(?:for me|for you)\z",opt))return null;
  ulong id;OfficialPlaces.TryGetValue(term,out id);
  return new PartnerRobloxRequest{Title=term,PlaceId=id,Launch=!search};
 }
 internal Uri Page(){
  return PlaceId==0?new Uri("https://www.roblox.com/discover/?Keyword="+Uri.EscapeDataString(Title)):
   new Uri("https://www.roblox.com/games/"+PlaceId.ToString(System.Globalization.CultureInfo.InvariantCulture));
 }
 internal string Native(){
  if(!Launch||PlaceId==0)return null;
  return "roblox://placeId="+PlaceId.ToString(System.Globalization.CultureInfo.InvariantCulture);
 }
}

internal sealed partial class ReferenceWindow {
 bool TryPartnerRobloxExperience(string message){
  var item=PartnerRobloxRequest.Parse(message);
  if(item==null)return false;
  try{
   var native=item.Native();
   if(captureDir!=null){partnerWebQaTarget=native==null?item.Page():new Uri("https://www.roblox.com/games/start?placeId="+item.PlaceId.ToString(System.Globalization.CultureInfo.InvariantCulture));return true;}
   if(native!=null){
    try{
     using(var p=Process.Start(new ProcessStartInfo(native){UseShellExecute=true,ErrorDialog=false})){ }
     PublishPartnerRoutineSuccess("Roblox launch request sent.");
     return true;
    }catch(System.ComponentModel.Win32Exception){}
   }
   using(var p=Process.Start(new ProcessStartInfo(item.Page().AbsoluteUri){UseShellExecute=true,ErrorDialog=false})){ }
   if(item.Launch)PublishPartnerAnswer(item.PlaceId==0?"I opened Roblox results. I did not join a game.":"I opened the experience. Use Play to join.",false);
   else PublishPartnerRoutineSuccess("Roblox search opened.");
  }catch{PublishPartnerAnswer("Could not open Roblox.",false);}
  return true;
 }
}
