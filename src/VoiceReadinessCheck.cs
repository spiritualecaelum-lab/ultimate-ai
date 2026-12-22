using System;
using System.Speech.Recognition;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// Remote/device identity/permission APIs are intentionally outside this probe.
internal sealed class VoiceReadinessCheck {
 static readonly Regex Token=new Regex(@"\A[a-f0-9]{16}\z",RegexOptions.CultureInvariant);
 readonly Func<bool> probe;
 readonly int timeoutMs;
 readonly object sync=new object();
 Task<string> flight;
 internal VoiceReadinessCheck(Func<bool> metadataProbe,int deadline=1600){
  if(metadataProbe==null||deadline<1||deadline>10000)throw new ArgumentException();
  probe=metadataProbe;timeoutMs=deadline;
 }
 internal static bool ValidId(string id){return id!=null&&Token.IsMatch(id);}
 internal static bool HasLanguage(){foreach(var r in SpeechRecognitionEngine.InstalledRecognizers())if(r.Culture.Name=="en-US")return true;return false;}
 async internal Task<string> Read(Func<bool> current,Func<bool> busy){
  if(current==null||busy==null||!current())return null;
  if(busy())return "busy";
  Task<string> job;
  lock(sync){
   if(flight!=null&&!flight.IsCompleted)return current()?"busy":null;
   flight=job=Task.Run(()=>{try{return probe()?"ready":"missing";}catch(Exception){return "unknown";}});
  }
  var completed=await Task.WhenAny(job,Task.Delay(timeoutMs));
  if(!current())return null;
  if(busy())return "busy";
  return completed==job?await job:"unknown";
 }
}
