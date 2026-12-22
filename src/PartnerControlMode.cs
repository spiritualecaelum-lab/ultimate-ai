using System;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class ReferenceWindow {
 IntPtr partnerControlObservedWindow;
 string partnerControlWindowId;
 int partnerControlGeneration;
 bool PartnerControlArmed {get{return !String.IsNullOrEmpty(partnerControlWindowId);}}
 static int ParsePartnerControlMode(string text){
  var m=Regex.Match(text??"", @"\A\s*(?:please\s+|can you\s+|could you\s+)?(?<command>control\s+my\s+screen|stop\s+controlling(?:\s+my\s+screen)?)\s*[.!]?\s*\z",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
  if(!m.Success)return 0;
  return m.Groups["command"].Value.StartsWith("stop",StringComparison.OrdinalIgnoreCase)?-1:1;
 }
 readonly PartnerSessionPolicy partnerSessionPolicy=new PartnerSessionPolicy();
 void OnPartnerControlSessionSwitch(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
  if(!partnerSessionPolicy.WindowSessionChanged(e.Reason))return;
  RevokeBenchmarkSettings();
  try{
   if(IsDisposed||!IsHandleCreated)return;
   BeginInvoke(new Action(()=>{
    if(!IsDisposed){CancelTrayDictation();PartnerStop(false,"Partner stopped because the Windows session was locked, disconnected or signed out. Start it again when ready.");}
   }));
  }catch(InvalidOperationException){}
 }
 void ClearPartnerControlMode(){
  if(!PartnerControlArmed)return;
  partnerControlWindowId=null;
  partnerControlGeneration++;
  if(partnerMouse!=null)partnerMouse.Cancel();
 }
 void ObservePartnerControlWindow(IntPtr window){
  if(window!=IntPtr.Zero&&IsPartnerForeground())return;
  if(window==partnerControlObservedWindow&&!IsPartnerProtectedScreen(window))return;
  partnerControlObservedWindow=window;
  if(!PartnerControlArmed)return;
  ClearPartnerControlMode();
  PartnerStatus("Control paused when the active window changed.");
  LiveState();
 }
 bool PartnerControlScopeAllowsClick(){
  if(partnerSessionPolicy.Suspended||!partnerLive||!PartnerControlArmed||partnerSnapshot==null||partnerSnapshot.WindowId!=partnerControlWindowId||
     partnerChosen!=partnerControlWindowId||partnerControlObservedWindow==IntPtr.Zero||IsPartnerProtectedScreen(partnerControlObservedWindow))return false;
  var fore=PartnerGetForegroundWindow();
  if(!IsPartnerForeground()&&fore!=partnerControlObservedWindow)return false;
  return partnerTargets.Any(t=>t.Id==partnerControlWindowId&&t.Hwnd==partnerControlObservedWindow&&t.CanClick);
 }
 bool TryPartnerControlMode(string message){
  int cmd=ParsePartnerControlMode(message);
  if(cmd==0)return false;
  if(cmd<0){
   ClearPartnerControlMode();
   if(partnerMouse!=null)partnerMouse.Cancel();
   PartnerStatus(partnerLive?"Control off. Live viewing is still on.":"Control is off.",false);
   PublishPartnerAnswer(partnerLive?"Control off. I can still read your screen.":"Control is off.",false);
   if(partnerLive)LiveState();
   return true;
  }
  if(!partnerLive){
   PublishPartnerAnswer("Start Live screen first, then say ‘control my screen’.",false);return true;
  }
  if(!IsPartnerForeground())ObservePartnerControlWindow(PartnerGetForegroundWindow());
  if(partnerSnapshot==null||partnerControlObservedWindow==IntPtr.Zero||IsPartnerProtectedScreen(partnerControlObservedWindow)||
     !partnerTargets.Any(t=>t.Id==partnerChosen&&t.Id==partnerSnapshot.WindowId&&t.Hwnd==partnerControlObservedWindow&&t.CanClick)){
   ClearPartnerControlMode();
   LiveState();
   PublishPartnerAnswer("Bring a supported app forward and wait for Partner to read its controls, then try again.",false);return true;
  }
  partnerControlWindowId=partnerChosen;
  PartnerStatus("Control on for the current window.",false);
  PublishPartnerAnswer("Control on for this window. Type ‘click’ and the exact button label. I’ll ask before each click.",false);
  LiveState();
  return true;
 }
}
