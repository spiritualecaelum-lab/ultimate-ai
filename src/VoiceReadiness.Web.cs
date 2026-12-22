using System.Threading.Tasks;

internal sealed partial class ReferenceWindow {
 readonly VoiceReadinessCheck voiceReadinessProbe=new VoiceReadinessCheck(VoiceReadinessCheck.HasLanguage);
 async Task SendVoiceReadiness(string request){
  if(!VoiceReadinessCheck.ValidId(request))return;
  int stamp=partnerSessionPolicy.Generation;
  System.Func<bool> current=()=>VoiceScopeCurrent(stamp)&&Visible;
  string state=await voiceReadinessProbe.Read(current,()=>busy||voiceActive||voiceOwner!=null);
  if(state!=null&&current())Post(new {type="voiceReadiness",request,state});
 }
}
