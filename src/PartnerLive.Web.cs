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
 byte[] partnerFrame; PartnerFrameSample partnerFrameSample; IntPtr partnerFrameWindow;
 string partnerFrameSource="";
 DateTime partnerFrameAt;
 LiveCaptureBanner partnerBanner;
 const int PartnerHotkeyId=0x5D11;

 void InitPartnerLive(){
  partnerLiveTimer.Interval=1100;
  partnerLiveTimer.Tick+=async(s,e)=>await PartnerLiveTick();
  HandleCreated+=(s,e)=>{{partnerHotkeyHandle=Handle;partnerHotkey=RegisterHotKey(partnerHotkeyHandle,PartnerHotkeyId,0x4002,0x20);}};
  HandleDestroyed+=(s,e)=>{if(partnerHotkey){UnregisterHotKey(partnerHotkeyHandle,PartnerHotkeyId);partnerHotkey=false;}};
 }
 protected override void WndProc(ref Message m){if(HandleWindowChrome(ref m))return;
  if(m.Msg==0x312&&m.WParam.ToInt32()==PartnerHotkeyId){
   if(partnerLive||partnerMouse!=null)PartnerStop();
   else StartWithPartnerHotkey();
   return;
  }
  base.WndProc(ref m);FinishWindowChrome(ref m);
 }
 async void StartWithPartnerHotkey(){
  try{
   SetPartnerLive(true);
   if(!partnerLive)return;
   await PartnerLiveTick();
   if(IsDisposed||!partnerLive)return;
   if(partnerBanner!=null){partnerBanner.Close();partnerBanner.Dispose();partnerBanner=null;}
   var target=PartnerNative.ForegroundTarget();OpenPartnerFloat(target==null?Screen.FromPoint(Cursor.Position):Screen.FromHandle(target.Hwnd));
  }catch(Exception){PartnerStatus("Could not open Partner from the shortcut. Use the in-app Start button.");}
 }
 void LiveState(string note=null){
  if(partnerFloat!=null&&!partnerFloat.IsDisposed)partnerFloat.SetSource(partnerFrameSource,partnerFrameAt==DateTime.MinValue?"":partnerFrameAt.ToLocalTime().ToString("HH:mm:ss"),note);
  Post(new {type="partnerLive",active=partnerLive,source=partnerFrameSource,frameTime=partnerFrameAt==DateTime.MinValue?"":partnerFrameAt.ToLocalTime().ToString("HH:mm:ss"),vision=PartnerVision.Available,hotkey=partnerHotkey,note=note??""});
 }
 void SetPartnerLive(bool on,bool closing=false){
  if(!on){
   partnerLive=false;partnerLiveEpoch++;partnerLiveTimer.Stop();ClosePartnerFloat();
   partnerFrame=null;partnerFrameSample=null;partnerFrameWindow=IntPtr.Zero;partnerFrameSource="";partnerFrameAt=DateTime.MinValue;
   if(partnerBanner!=null){partnerBanner.Close();partnerBanner.Dispose();partnerBanner=null;}
   if(closing)partnerLiveTimer.Dispose();
   if(!closing)LiveState();
   return;
  }
  if(partnerLive){LiveState();return;}
  partnerLive=true;partnerLiveEpoch++;partnerLiveCaptureFailed=false;partnerLiveScanAt=DateTime.MinValue;
  {partnerBanner=new LiveCaptureBanner(partnerHotkey);partnerBanner.Show();}
  partnerLiveTimer.Start();LiveState("Live screen is on. Switch to any app; no window picker needed.");
 }
 async Task CapturePartnerOnStart(){
  if(!partnerLive||partnerFrame!=null||!IsPartnerForeground())return;
  var epoch=partnerLiveEpoch;var bounds=Screen.FromHandle(Handle).Bounds;
  try{
   var frame=await Task.Run(()=>TakePartnerFrame(bounds,null));
   if(partnerLive&&epoch==partnerLiveEpoch&&partnerFrame==null){partnerFrame=frame.Jpeg;partnerFrameSample=frame;partnerFrameAt=DateTime.UtcNow;partnerFrameSource="Desktop at start";LiveState();}
  }catch{if(partnerLive&&epoch==partnerLiveEpoch)LiveState("No initial frame. Switch to another app to refresh the live screen.");}
 }
 async Task PartnerLiveTick(){
  if(!partnerLive||partnerLiveTicking||partnerPromptOpen||partnerMouse!=null||IsDisposed)return;
  partnerLiveTicking=true;
  int epoch=partnerLiveEpoch;
  try{
   var foreground=PartnerGetForegroundWindow();
   var own=IsPartnerForeground();
   if(IsPartnerProtectedScreen(foreground)){
    partnerFrame=null;partnerFrameSample=null;partnerFrameWindow=IntPtr.Zero;partnerFrameSource="";partnerFrameAt=DateTime.MinValue;
    partnerSnapshot=null;partnerChosen="";PartnerControls();LiveState("Paused on a protected screen.");
    return;
   }
   if(own&&partnerFrame!=null)return; // Keep the frame taken before the floating input got focus.
   var current=own?null:PartnerNative.ForegroundTarget();
   var monitor=foreground==IntPtr.Zero?Screen.FromPoint(Cursor.Position):Screen.FromHandle(foreground);
   if(partnerBanner!=null)partnerBanner.MoveTo(monitor);
   var previous=foreground==partnerFrameWindow?partnerFrameSample:null; var bounds=monitor.Bounds; var frame=await Task.Run(()=>TakePartnerFrame(bounds,previous));
   if(!partnerLive||epoch!=partnerLiveEpoch||IsDisposed)return;
   var after=PartnerGetForegroundWindow();
   if(after!=foreground||IsPartnerProtectedScreen(after))return;
   if(frame!=null){partnerFrame=frame.Jpeg;partnerFrameSample=frame;} var title=current==null?"Active display":current.Title; var changed=frame!=null||partnerFrameSource!=title||partnerFrameWindow!=foreground; partnerFrameWindow=foreground;partnerFrameSource=title;partnerFrameAt=DateTime.UtcNow;
   partnerLiveCaptureFailed=false;if(changed)LiveState();
   // Window metadata helps optional clicks; it cannot delay or prevent desktop capture.
   if(current==null){
    if(!own&&partnerChosen.Length!=0){partnerChosen="";partnerSnapshot=null;PartnerWindows();PartnerControls();}
    return;
   }
   if(partnerChosen!=current.Id){
    partnerChosen=current.Id;partnerSnapshot=null;
    if(!partnerTargets.Any(x=>x.Id==current.Id))partnerTargets=partnerTargets.Concat(new[]{current}).ToArray();
    PartnerWindows();PartnerControls();partnerLiveScanAt=DateTime.MinValue;
   }
   if(!partnerReadRunning&&(DateTime.UtcNow-partnerLiveScanAt).TotalSeconds>=5)RefreshLiveControls(current,epoch);
  }catch(Exception){
   if(partnerLive&&!partnerLiveCaptureFailed){partnerLiveCaptureFailed=true;partnerFrame=null;partnerFrameSample=null;partnerFrameWindow=IntPtr.Zero;LiveState("Could not read the display. Switch windows or restart Live screen.");}
  }finally{partnerLiveTicking=false;}
 }
 async void RefreshLiveControls(PartnerNative.WindowTarget current,int epoch){
  if(partnerReadRunning)return;
  partnerLiveScanAt=DateTime.UtcNow;partnerReadRunning=true;
  try{
   var snap=await Task.Run(()=>PartnerNative.Scan(current.Id));
   if(partnerLive&&partnerLiveEpoch==epoch&&partnerChosen==current.Id&&!IsDisposed){partnerSnapshot=snap;PartnerControls();}
  }catch(Exception){}finally{partnerReadRunning=false;}
 }
 static bool IsPartnerProtectedScreen(IntPtr window){
  if(window==IntPtr.Zero)return false;
  uint pid;PartnerGetWindowThreadProcessId(window,out pid);
  if(pid==0)return false;
  try{
   using(var p=System.Diagnostics.Process.GetProcessById((int)pid)){
    if(new[]{"consent","credentialuibroker","logonui","lockapp","keepass","1password","bitwarden","lastpass"}.Any(n=>String.Equals(n,p.ProcessName,StringComparison.OrdinalIgnoreCase)))return true;
   }
  }catch(ArgumentException){}
  var text=new System.Text.StringBuilder(256);
  if(PartnerGetWindowText(window,text,text.Capacity)<=0)return false;
  return System.Text.RegularExpressions.Regex.IsMatch(text.ToString(),@"\b(password|passcode|sign.in|credentials?|Windows Security|contrase[a-zñ]+|Seguridad de Windows)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
 }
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
  message=(message??"").Trim();
  if(message.Length==0||message.Length>500){PartnerStatus("Enter a message of 1–500 characters.");return;}
  if(String.Equals(message,"help",StringComparison.OrdinalIgnoreCase)||String.Equals(message,"commands",StringComparison.OrdinalIgnoreCase)){
   PublishPartnerAnswer("Open a site: open wikipedia.org\nSearch: search the web for medieval maps\nFiles: choose workspace, then list files or read file notes.txt. Type file help for write and Recycle Bin commands.\nScreen: ask what is visible or use click + the exact name of a supported control.\nBackground job: back up my project.",false);return;
  }
  if(TryPartnerFiles(message)||TryPartnerOpenWebsite(message))return;
  if(System.Text.RegularExpressions.Regex.IsMatch(message,@"\A(?:please\s+)?back\s+up\s+(?:my\s+mod|Age\s+of\s+Iron)[.!]?\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
   await PartnerBackupAsync();return;
  }
  if(message.StartsWith("click ",StringComparison.OrdinalIgnoreCase)){
   var name=message.Substring(6).Trim().Trim('"','\'','.');
   var candidates=partnerSnapshot==null?new PartnerNative.ScreenControl[0]:partnerSnapshot.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(candidates.Length!=1){PartnerStatus("No single match for that control. Use its exact label or try Guide.");return;}
   if(!candidates[0].CanClick){PartnerStatus("I can describe that control, but it isn't enabled for physical clicks.");return;}
   await PartnerClickAsync(candidates[0].Id);return;
  }
  if(!partnerLive){await PartnerAskAsync(message);return;}
  if(partnerFrame==null||(DateTime.UtcNow-partnerFrameAt).TotalSeconds>90){PartnerStatus("Switch to the app you want me to see, then ask again. No recent frame was available.");return;}
  if(!PartnerVision.Available){await PartnerAskAsync(message);return;}
  if(busy||partnerText!=null||imageJob!=null){PartnerStatus("Let the current local chat or image job finish before asking about the screen.");return;}
  UnloadTextWorker();
  var frame=partnerFrame;
  var stop=new CancellationTokenSource();partnerText=stop;State(true);
  PartnerStatus("Reading the most recent screen snapshot with the local vision model.");
  PublishPartnerAnswer("",false);
  var result="Screen answer ready.";
  try{var answer=await PartnerVision.Answer(frame,message,stop.Token);if(!stop.IsCancellationRequested)PublishPartnerAnswer(answer,false);else result="Stopped.";}
  catch(OperationCanceledException){result="Stopped.";}
  catch(Exception e){result="The local vision model couldn't answer.";PublishPartnerAnswer(e.Message,false);}
  finally{partnerText=null;stop.Dispose();State(false);}
  PartnerStatus(result);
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