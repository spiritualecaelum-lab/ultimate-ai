using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal sealed partial class ReferenceWindow {
 IntPtr partnerHotkeyHandle; readonly System.Windows.Forms.Timer partnerLiveTimer=new System.Windows.Forms.Timer();
 bool partnerLive,partnerLiveTicking,partnerHotkey,partnerLiveCaptureFailed;
 int partnerLiveEpoch;
 DateTime partnerLiveScanAt;
 byte[] partnerFrame;
 PartnerFrameSample partnerFrameSample;
 PartnerScreenTarget partnerFrameTarget;
 string partnerFrameSource="";
 DateTime partnerFrameAt;
 LiveCaptureBanner partnerBanner;
 const int PartnerHotkeyId=0x5D11;

 void InitPartnerLive(){
  if(captureDir==null){
   Microsoft.Win32.SystemEvents.SessionSwitch+=OnPartnerControlSessionSwitch;
   FormClosed+=(s,e)=>{Microsoft.Win32.SystemEvents.SessionSwitch-=OnPartnerControlSessionSwitch;};
  }
  partnerLiveTimer.Interval=1100;
  partnerLiveTimer.Tick+=async(s,e)=>await PartnerLiveTick();
  HandleCreated+=(s,e)=>{if(captureDir==null){partnerHotkeyHandle=Handle;partnerHotkey=RegisterHotKey(partnerHotkeyHandle,PartnerHotkeyId,0x4002,0x20);}};
  HandleDestroyed+=(s,e)=>{if(partnerHotkey){UnregisterHotKey(partnerHotkeyHandle,PartnerHotkeyId);partnerHotkey=false;}};
 }
 protected override void WndProc(ref Message m){
  if(HandleWindowChrome(ref m))return;
  if(m.Msg==0x312&&m.WParam.ToInt32()==PartnerHotkeyId){
   if(partnerLive||partnerMouse!=null)PartnerStop();
   else StartWithPartnerHotkey();
   return;
  }
  base.WndProc(ref m);
  FinishWindowChrome(ref m);
 }
 async void StartWithPartnerHotkey(){
  try{
   if(!PartnerCanActNow())return;
   SetPartnerLive(true);
   var epoch=partnerLiveEpoch;var gate=partnerSessionPolicy.Generation;
   if(!partnerLive)return;
   if(captureDir==null)await PartnerLiveTick();
   if(!PartnerLiveCurrent(epoch,gate)||!PartnerCanActNow())return;
   if(partnerBanner!=null){partnerBanner.Close();partnerBanner.Dispose();partnerBanner=null;}
   var target=PartnerNative.ForegroundTarget();OpenPartnerFloat(target==null?Screen.FromPoint(Cursor.Position):Screen.FromHandle(target.Hwnd));
  }catch(Exception){PartnerStatus("Could not open Partner from the shortcut. Use the in-app Start button.");}
 }
 void PublishPartnerRoutineSuccess(string summary){
  Post(new {type="partnerStatus",text=summary,busy=false});
  if(partnerFloat!=null&&!partnerFloat.IsDisposed){
   partnerFloat.SetReply("",false);
   partnerFloat.SetStatus("",false);
   LiveState();
  }
 }
 void LiveState(string note=null){
  if(partnerFloat!=null&&!partnerFloat.IsDisposed)partnerFloat.SetSource(partnerFrameSource,partnerFrameAt==DateTime.MinValue?"":partnerFrameAt.ToLocalTime().ToString("HH:mm:ss"),note,PartnerControlArmed);
  Post(new {type="partnerLive",active=partnerLive,controlArmed=PartnerControlArmed,source=partnerFrameSource,frameTime=partnerFrameAt==DateTime.MinValue?"":partnerFrameAt.ToLocalTime().ToString("HH:mm:ss"),vision=PartnerVision.Available,hotkey=partnerHotkey,note=note??""});
 }
 void SetPartnerLive(bool on,bool closing=false,string note=null){
  if(!on){
   partnerLive=false;ClearPartnerControlMode();partnerControlObservedWindow=IntPtr.Zero;StopPartnerSearchForegroundTracking();partnerLiveEpoch++;partnerLiveTimer.Stop();ClosePartnerFloat();
   ForgetPartnerFrame();
   if(partnerBanner!=null){partnerBanner.Close();partnerBanner.Dispose();partnerBanner=null;}
   if(closing)partnerLiveTimer.Dispose();
   if(!closing)LiveState(note);
   return;
  }
  if(partnerLive){LiveState();return;}
  if(partnerSessionPolicy.Suspended)return;
  partnerLive=true;partnerLiveEpoch++;partnerLiveCaptureFailed=false;partnerLiveScanAt=DateTime.MinValue;
  if(captureDir==null){partnerBanner=new LiveCaptureBanner(partnerHotkey);partnerBanner.Show();}
  if(captureDir==null){if(!TrackPartnerActionSession()||!partnerLive)return;partnerLiveTimer.Start();}LiveState("Live screen is on. Switch to any app; no window picker needed.");
 }
 async Task CapturePartnerOnStart(){
  if(captureDir!=null||!partnerLive||partnerFrame!=null||!IsPartnerForeground())return;
  var epoch=partnerLiveEpoch;var gate=partnerSessionPolicy.Generation;
  var before=InspectPartnerScreen(PartnerGetForegroundWindow());
  if(!PartnerCheckScreen(before))return;
  try{
   var bounds=Screen.FromHandle(before.Window).Bounds;
   var frame=await Task.Run(()=>TakePartnerFrame(bounds,null));
   if(!PartnerLiveCurrent(epoch,gate))return;
   var after=InspectPartnerScreen(PartnerGetForegroundWindow());
   if(!PartnerCheckScreen(after)||!before.Same(after)||partnerFrame!=null)return;
   StorePartnerFrame(frame,after,"Desktop at start");LiveState();
  }catch{if(PartnerLiveCurrent(epoch,gate))PartnerStop(false,"Partner stopped because the display could not be read.");}
 }
 void ForgetPartnerFrame(){
  partnerFrame=null;partnerFrameSample=null;partnerFrameTarget=new PartnerScreenTarget();
  partnerFrameSource="";partnerFrameAt=DateTime.MinValue;
 }
 void StorePartnerFrame(PartnerFrameSample frame,PartnerScreenTarget target,string title){
  if(frame!=null){partnerFrame=frame.Jpeg;partnerFrameSample=frame;}
  partnerFrameTarget=target;partnerFrameSource=title;partnerFrameAt=DateTime.UtcNow;
 }
 bool PartnerLiveCurrent(int epoch,int gate){
  return !IsDisposed&&partnerLive&&partnerLiveEpoch==epoch&&partnerSessionPolicy.IsCurrent(gate);
 }
 bool PartnerCanPublish(int actionEpoch,int gate){
  return !IsDisposed&&partnerEpoch==actionEpoch&&partnerSessionPolicy.IsCurrent(gate)&&PartnerCanActNow();
 }
 bool PartnerCanActNow(){
  if(IsDisposed||partnerSessionPolicy.Suspended)return false;
  return captureDir!=null||PartnerCheckScreen(InspectPartnerScreen(PartnerGetForegroundWindow()));
 }
 bool PartnerCheckScreen(PartnerScreenTarget target){
  if(partnerSessionPolicy.Suspended||IsDisposed)return false;
  if(target.Access==PartnerScreenAccess.Safe)return true;
  PartnerStop(false,target.Access==PartnerScreenAccess.Protected
    ?"Partner stopped on a protected screen. Return to an ordinary app and start a new session."
    :"Partner stopped because the screen target was unavailable. Bring an ordinary app forward and start a new session.");
  return false;
 }
 bool PartnerFrameStillUsable(PartnerScreenTarget frame,int epoch,int gate){
  if(!PartnerLiveCurrent(epoch,gate)||partnerFrame==null)return false;
  var front=InspectPartnerScreen(PartnerGetForegroundWindow());
  if(!PartnerCheckScreen(front))return false;
  var original=InspectPartnerScreen(frame.Window);
  if(!PartnerCheckScreen(original))return false;
  if(!frame.Same(original)||!frame.Same(partnerFrameTarget)||!partnerSessionPolicy.IsCurrent(gate))return false;
  return frame.Same(front)||IsPartnerForeground();
 }
 async Task PartnerLiveTick(){
  if(!partnerLive||partnerLiveTicking||partnerPromptOpen||partnerMouse!=null||IsDisposed)return;
  partnerLiveTicking=true;
  int epoch=partnerLiveEpoch;int gate=partnerSessionPolicy.Generation;
  try{
   if(!PartnerLiveCurrent(epoch,gate))return;
   var before=InspectPartnerScreen(PartnerGetForegroundWindow());
   if(!PartnerCheckScreen(before))return;
   var foreground=before.Window;var own=IsPartnerForeground();
   if(!own)ObservePartnerSearchWindow(foreground);
   if(!PartnerLiveCurrent(epoch,gate))return;
   if(own&&partnerFrame!=null){
    // Retain a previously read app only while that same source still exists and is safe.
    var original=InspectPartnerScreen(partnerFrameTarget.Window);
    if(!PartnerCheckScreen(original))return;
    if(!partnerFrameTarget.Same(original))PartnerStop(false,"Partner stopped because the screen target changed identity. Start it again when ready.");
    return;
   }
   var current=own?null:PartnerNative.ForegroundTarget(true);
   var monitor=foreground==IntPtr.Zero?Screen.FromPoint(Cursor.Position):Screen.FromHandle(foreground);
   if(partnerBanner!=null)partnerBanner.MoveTo(monitor);
   var prior=before.Same(partnerFrameTarget)&&partnerFrame!=null?partnerFrameSample:null;
   var bounds=monitor.Bounds;
   var frame=await Task.Run(()=>TakePartnerFrame(bounds,prior));
   if(!PartnerLiveCurrent(epoch,gate))return;
   var after=InspectPartnerScreen(PartnerGetForegroundWindow());
   if(!PartnerCheckScreen(after)||!before.Same(after))return;
   var title=current==null?"Active display":current.Title;
   var changed=frame!=null||!after.Same(partnerFrameTarget)||title!=partnerFrameSource;
   StorePartnerFrame(frame,after,title);
   partnerLiveCaptureFailed=false;if(changed)LiveState();
   // Window metadata helps optional clicks; it cannot delay or prevent desktop capture.
   if(current==null){
    if(!own&&partnerChosen.Length!=0){partnerChosen="";partnerSnapshot=null;PartnerWindows();PartnerControls();}
    return;
   }
   var knownTarget=partnerTargets.FirstOrDefault(x=>x.Id==current.Id);
   if(knownTarget==null||knownTarget.CanClick!=current.CanClick)
    partnerTargets=partnerTargets.Where(x=>x.Id!=current.Id).Concat(new[]{current}).ToArray();
   if(partnerChosen!=current.Id){
    partnerChosen=current.Id;partnerSnapshot=null;
    PartnerWindows();PartnerControls();partnerLiveScanAt=DateTime.MinValue;
   }
   if(!partnerReadRunning&&(DateTime.UtcNow-partnerLiveScanAt).TotalSeconds>=5)RefreshLiveControls(current,epoch);
  }catch(Exception){
   if(PartnerLiveCurrent(epoch,gate)&&!partnerLiveCaptureFailed){partnerLiveCaptureFailed=true;PartnerStop(false,"Partner stopped because the display could not be read. Start it again when ready.");}
  }finally{partnerLiveTicking=false;}
 }
 async void RefreshLiveControls(PartnerNative.WindowTarget current,int epoch){
  if(partnerReadRunning)return;
  var gate=partnerSessionPolicy.Generation;partnerLiveScanAt=DateTime.UtcNow;partnerReadRunning=true;
  try{
   var snap=await Task.Run(()=>PartnerNative.Scan(current.Id,true));
   if(PartnerLiveCurrent(epoch,gate)&&partnerChosen==current.Id&&PartnerCanActNow()){partnerSnapshot=snap;PartnerControls();}
  }catch(Exception){}finally{partnerReadRunning=false;}
 }
 static bool IsPartnerProtectedScreen(IntPtr window){
  return InspectPartnerScreen(window).Access!=PartnerScreenAccess.Safe;
 }
 static PartnerScreenTarget InspectPartnerScreen(IntPtr window){
  var result=new PartnerScreenTarget{Window=window,Access=PartnerScreenAccess.Unavailable};
  if(window==IntPtr.Zero||!PartnerIsWindow(window))return result;
  uint pid;if(PartnerGetWindowThreadProcessId(window,out pid)==0)return result;
  if(pid==0)return result;
  try{
   using(var p=System.Diagnostics.Process.GetProcessById((int)pid)){
    if(p.HasExited)return result;
    result.Pid=pid;result.ProcessStart=p.StartTime.ToUniversalTime().Ticks;
    if(new[]{"consent","credentialuibroker","logonui","lockapp","keepass","1password","bitwarden","lastpass"}.Any(n=>String.Equals(n,p.ProcessName,StringComparison.OrdinalIgnoreCase))){
     result.Access=PartnerScreenAccess.Protected;return result;
    }
   }
   var text=new System.Text.StringBuilder(256);
   if(PartnerGetWindowText(window,text,text.Capacity)>0&&System.Text.RegularExpressions.Regex.IsMatch(text.ToString(),
     @"\b(password|passcode|sign.in|credentials?|Windows Security|contrase[a-zñ]+|Seguridad de Windows)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant)){
    result.Access=PartnerScreenAccess.Protected;return result;
   }
   uint finalPid;if(PartnerGetWindowThreadProcessId(window,out finalPid)==0)return result;
   if(pid==finalPid&&PartnerIsWindow(window))result.Access=PartnerScreenAccess.Safe;
  }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  return result;
 }
 [DllImport("user32.dll",EntryPoint="IsWindow")]static extern bool PartnerIsWindow(IntPtr hwnd);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="GetWindowTextW")]static extern int PartnerGetWindowText(IntPtr hwnd,System.Text.StringBuilder text,int max);
 bool IsPartnerForeground(){uint pid;PartnerGetWindowThreadProcessId(PartnerGetForegroundWindow(),out pid);return pid==(uint)System.Diagnostics.Process.GetCurrentProcess().Id;}
 static PartnerFrameSample TakePartnerFrame(Rectangle bounds,PartnerFrameSample previous){
  if(bounds.Width<1||bounds.Height<1||bounds.Width>8192||bounds.Height>8192)throw new IOException("Unsupported display size.");
  using(var source=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb)){
   using(var g=Graphics.FromImage(source))g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy);
   var scale=Math.Min(1,Math.Min(1280.0/bounds.Width,900.0/bounds.Height));
   using(var scaled=new Bitmap(Math.Max(1,(int)(bounds.Width*scale)),Math.Max(1,(int)(bounds.Height*scale)))){
    using(var g=Graphics.FromImage(scaled)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(source,0,0,scaled.Width,scaled.Height);}
    return PartnerFrameSample.Prepare(scaled,previous);
   }
  }
 }
 async Task PartnerLiveMessage(string message){
  if(!PartnerCanActNow())return;
  message=(message??"").Trim();
  if(message.Length==0||message.Length>500){PartnerStatus("Enter a message of 1–500 characters.");return;}
  if(String.Equals(message,"help",StringComparison.OrdinalIgnoreCase)||String.Equals(message,"commands",StringComparison.OrdinalIgnoreCase)){
   PublishPartnerAnswer("Open an app: open app Chrome, or launch game Roblox. Search a named browser: search the web for medieval maps in Edge. Open a site: open wikipedia.org\nSearch: search the web for medieval maps\nFiles: choose workspace, then list files or read file notes.txt. Type file help for write and Recycle Bin commands.\nScreen: ask what is visible. Say control my screen to enable approved clicks, or stop controlling to return to viewing only.\nBackground job: back up my project.",false);return;
  }
  int mediaVersion=++partnerMediaVersion;
    if(TryPartnerControlMode(message))return;
  if(TryPartnerFiles(message))return;
  if(TryPartnerRobloxExperience(message))return;
  var media=PartnerMediaRequest.Parse(message,false);
  if(media==null&&message.IndexOf(" by ",StringComparison.OrdinalIgnoreCase)>=0&&(HasRecentPartnerYouTube()||HasVerifiedActivePartnerYouTube()))
   media=PartnerMediaRequest.Parse(message,true);
  if(media!=null){await HandlePartnerMedia(media,mediaVersion);return;}
    var actionMessage=PartnerNaturalIntent.Normalize(message,()=>HasRecentPartnerYouTube()||HasVerifiedActivePartnerYouTube());
  if(PartnerNaturalIntent.WantsYouTubePlayback(message,actionMessage)&&TryPartnerOpenWebsite(actionMessage,true))return;
  if(TryPartnerOpenApp(actionMessage)||TryPartnerOpenWebsite(actionMessage))return;
  if(System.Text.RegularExpressions.Regex.IsMatch(message,@"\A(?:please\s+)?back\s+up\s+(?:my\s+mod|Age\s+of\s+Iron)[.!]?\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
   await PartnerBackupAsync();return;
  }
  if(message.StartsWith("click ",StringComparison.OrdinalIgnoreCase)){
   if(!PartnerControlScopeAllowsClick()){
    ClearPartnerControlMode();if(partnerLive)LiveState();
    PublishPartnerAnswer("Control is off. Say ‘control my screen’ while Partner is viewing the app you want to use.",false);
    return;
   }
   var name=message.Substring(6).Trim().Trim('"','\'','.');
   var candidates=partnerSnapshot==null?new PartnerNative.ScreenControl[0]:partnerSnapshot.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(candidates.Length!=1){PartnerStatus("No single match for that control. Use its exact label or try Guide.");return;}
   if(!candidates[0].CanClick){PartnerStatus("I can describe that control, but it isn't enabled for physical clicks.");return;}
   await PartnerClickAsync(candidates[0].Id,true);return;
  }
  if(!partnerLive){await PartnerAskAsync(message);return;}
  var visionEpoch=partnerLiveEpoch;var visionGate=partnerSessionPolicy.Generation;var visionTarget=partnerFrameTarget;
  if(partnerFrame==null||(DateTime.UtcNow-partnerFrameAt).TotalSeconds>90){PartnerStatus("Switch to the app you want me to see, then ask again. No recent frame was available.");return;}
  if(!PartnerFrameStillUsable(visionTarget,visionEpoch,visionGate)){if(PartnerLiveCurrent(visionEpoch,visionGate))PartnerStatus("Wait for a current frame, then ask again.");return;}
  if(!PartnerVision.Available){await PartnerAskAsync(message);return;}
  if(busy||partnerText!=null||imageJob!=null){PartnerStatus("Let the current local chat or image job finish before asking about the screen.");return;}
  await RunPartnerVision(message,visionTarget,visionEpoch,visionGate);
 }
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll",EntryPoint="GetForegroundWindow")]static extern IntPtr PartnerGetForegroundWindow();
 [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]static extern uint PartnerGetWindowThreadProcessId(IntPtr h,out uint pid);

 sealed class PartnerMark:Control {
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   var r=new Rectangle(4,4,24,24);
   using(var fill=new LinearGradientBrush(r,Color.FromArgb(47,126,185),Color.FromArgb(47,41,131),45f))g.FillEllipse(fill,r);
   using(var border=new Pen(Color.FromArgb(122,238,245),1.2f))g.DrawEllipse(border,r);
   using(var pen=new Pen(Color.FromArgb(215,255,255),2.7f)){pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round; g.DrawLines(pen,new[]{new Point(10,11),new Point(10,17),new Point(12,21),new Point(16,22),new Point(19,21),new Point(21,17),new Point(21,12)});}
   using(var star=new SolidBrush(Color.White))g.FillEllipse(star,21,6,3,3);
  }
 }
 sealed class LiveCaptureBanner:Form{
  public LiveCaptureBanner(bool key){
   Text="Ultimate AI Partner screen sharing";ShowInTaskbar=false;TopMost=true;
   FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
   Size=new Size(key?266:185,32);
   BackColor=Color.FromArgb(22,54,51);ForeColor=Color.White;
   var mark=new PartnerMark{Dock=DockStyle.Left,Width=32};
   Controls.Add(new Label{Dock=DockStyle.Fill,Padding=new Padding(28,0,3,0),Text=key?"Partner live screen   ·   Ctrl+Space stops":"Partner live screen",TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.White});Controls.Add(mark);
   MoveTo(Screen.PrimaryScreen);
  }
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
  protected override void OnShown(EventArgs e){base.OnShown(e);try{SetWindowDisplayAffinity(Handle,0x11);}catch{}}
  public void MoveTo(Screen screen){var r=screen.WorkingArea;var p=new Point(r.Left+(r.Width-Width)/2,r.Top+8);if(Location!=p)Location=p;}
  [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr h,uint affinity);
 }
}
