using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Drawing.Imaging;
using Microsoft.Web.WebView2.Core;

internal sealed partial class ReferenceWindow {
 StartupSurface startupSurface;

 void AttachStartupSurface() {
  if(captureDir!=null)return;
  startupSurface=new StartupSurface();
  Controls.Add(startupSurface);
  startupSurface.BringToFront();
  Shown+=(s,e)=>{if(startupSurface!=null)startupSurface.Start();};
  FormClosed+=(s,e)=>ReleaseStartupSurface();
 }
 void KeepStartupSurfaceAboveBrowser(){
  if(startupSurface!=null)startupSurface.BringToFront();
 }
 async void StartupWebPainted(){
  var splash=startupSurface;
  if(splash==null||splash.IsReady)return;
  splash.MarkReady(ReleaseStartupSurface);
  if(!splash.CanCrossFade||web.CoreWebView2==null)return;
  try{
   using(var buffer=new MemoryStream()){
    // The local app's own startup UI only; never saved or streamed.
    await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,buffer);
    if(IsDisposed||startupSurface!=splash||buffer.Length<32||buffer.Length>4000000)return;
    var bytes=buffer.ToArray();
    var snapshot=await Task.Run(()=>DecodeStartupBackdrop(bytes));
    if(snapshot==null)return;
    if(IsDisposed||startupSurface!=splash||!splash.TrySetBackdrop(snapshot))snapshot.Dispose();
    }
  }catch(ArgumentException){}catch(InvalidOperationException){}catch(COMException){}
 }
 static Bitmap DecodeStartupBackdrop(byte[] bytes){
  using(var buffer=new MemoryStream(bytes,false))
  using(var frame=Image.FromStream(buffer,true,true)){
   if(frame.Width>3840||frame.Height>2160)return null;
   return new Bitmap(frame);
  }
 }
  protected override bool ProcessCmdKey(ref Message msg,Keys data){
  if(data==Keys.Escape&&startupSurface!=null){
   startupSurface.Skip();
   return true;
  }
  return base.ProcessCmdKey(ref msg,data);
 }
  void ReleaseStartupSurface(){
  if(startupSurface==null)return;
  var surface=startupSurface;
  startupSurface=null;
  Controls.Remove(surface);
  surface.Dispose();
 }
 internal sealed class StartupSurface : Control {

  [DllImport("user32.dll",SetLastError=true)]
  static extern bool SystemParametersInfo(uint action,uint arg,out int result,uint options);
  static bool MotionAllowed(){
   int clientArea;
   return SystemInformation.UIEffectsEnabled&&SystemParametersInfo(0x1042,0,out clientArea,0)&&clientArea!=0;
  }
  readonly bool motion=MotionAllowed();
  readonly System.Windows.Forms.Timer redraw=new System.Windows.Forms.Timer{Interval=15};
  readonly Stopwatch elapsed=new Stopwatch();
  readonly Font titleFont=new Font("Segoe UI Semibold",24,FontStyle.Regular,GraphicsUnit.Point);
  readonly Font labelFont=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Point);
  Action onReady;
  readonly Stopwatch playbackClock=new Stopwatch();
  StartupFrameQueue playback;
  Bitmap poster,backdrop;
  bool ready,skipped;
  internal bool IsReady {get{return ready;}}
  internal bool CanCrossFade {get{return motion&&!skipped&&!IsDisposed;}}
  readonly Stopwatch blend=new Stopwatch();
  const int FadeMilliseconds=320,FadeInMilliseconds=425;
  bool playbackFinished;
  internal StartupSurface(){
   Dock=DockStyle.Fill;
   BackColor=Color.FromArgb(15,21,32);
   TabStop=false;
   AccessibleName="Ultimate AI is starting";poster=StartupIntroClip.Poster();
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   redraw.Tick+=(s,e)=>Present();
   MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Skip();};
  }
  internal void Start(){
   if(elapsed.IsRunning)return;
   elapsed.Start();
   Invalidate();
   if(!motion)return;
   playback=new StartupFrameQueue();
   redraw.Start();
  }
  void Present(){
   bool changed=false;
   if(playback!=null&&!playbackFinished){
    changed=playback.Advance(playbackClock.ElapsedMilliseconds);
    if(!playbackClock.IsRunning&&playback.Current!=null)playbackClock.Start();
   }
   bool expired=playbackFinished||playback==null||
    (playbackClock.IsRunning&&playbackClock.ElapsedMilliseconds>=StartupIntroClip.MaximumMilliseconds)||
    (!playbackClock.IsRunning&&(elapsed.ElapsedMilliseconds>1100||playback.Finished));
   if(expired){
    playbackFinished=true;
    if(playback!=null)playback.Freeze();
    if(onReady==null){redraw.Stop();}
    else if(!blend.IsRunning){blend.Start();redraw.Start();}
    else if(blend.ElapsedMilliseconds>=FadeMilliseconds){
     redraw.Stop();
     var done=onReady;onReady=null;
     done();return;
    }
   }
   if(changed||blend.IsRunning||elapsed.ElapsedMilliseconds<=FadeInMilliseconds)Invalidate();
  }
    internal bool TrySetBackdrop(Bitmap image){
   if(!CanCrossFade||image==null||blend.IsRunning)return false;
   if(backdrop!=null)backdrop.Dispose();
   backdrop=image;
   return true;
  }
  internal void Skip(){
   skipped=true;redraw.Stop();
   if(playback!=null)playback.Freeze();

   var done=onReady;onReady=null;
   if(done!=null)done();else Invalidate();
  }
  internal void MarkReady(Action done){
   if(done==null||ready)return;
   ready=true;
   if(!motion||skipped){done();return;}
   onReady=done;
   Start();
   Present();
  }
  static float Smooth(double t){
   var p=(float)Math.Max(0,Math.Min(1,t));
   return p*p*(3-2*p);
  }
  bool DrawIntro(Graphics g){
   var frame=playback==null?poster:(playback.Current??poster);
   if(frame==null)return false;
   float fade=blend.IsRunning?Smooth(blend.ElapsedMilliseconds/(double)FadeMilliseconds):0;
   float entrance=motion&&!skipped?Smooth(elapsed.ElapsedMilliseconds/(double)FadeInMilliseconds):1;
   var theme=BackColor;
   if(fade>0&&backdrop!=null){
    g.DrawImage(backdrop,ClientRectangle);
    using(var matte=new SolidBrush(Color.FromArgb((int)(255*(1-fade)),theme)))g.FillRectangle(matte,ClientRectangle);
   }else g.Clear(theme);
   float gutter=Math.Min(20,Math.Max(0,Width*.025f));
   float scale=Math.Min((Width-gutter*2)/frame.Width,(Height-gutter*2)/frame.Height);
   int w=Math.Max(1,(int)Math.Round(frame.Width*scale));
   int h=Math.Max(1,(int)Math.Round(frame.Height*scale));
   var r=new Rectangle((Width-w)/2,(Height-h)/2,w,h);
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   if(entrance>=0.999f&&fade==0)g.DrawImage(frame,r,0,0,frame.Width,frame.Height,GraphicsUnit.Pixel);
   else using(var opacity=new ImageAttributes()){
    opacity.SetColorMatrix(new ColorMatrix{Matrix33=entrance*(1-fade)});
    g.DrawImage(frame,r,0,0,frame.Width,frame.Height,GraphicsUnit.Pixel,opacity);
   }
      int edge=Math.Max(2,Math.Min(24,Math.Min(r.Width,r.Height)/5));
   var clear=Color.FromArgb(0,theme);
   var edgeTint=Color.FromArgb((int)(255*(1-fade)),theme);
   BlendEdge(g,new Rectangle(r.Left,r.Top,edge,r.Height),edgeTint,clear,LinearGradientMode.Horizontal);
   BlendEdge(g,new Rectangle(r.Right-edge,r.Top,edge,r.Height),clear,edgeTint,LinearGradientMode.Horizontal);
   BlendEdge(g,new Rectangle(r.Left,r.Top,r.Width,edge),edgeTint,clear,LinearGradientMode.Vertical);
   BlendEdge(g,new Rectangle(r.Left,r.Bottom-edge,r.Width,edge),clear,edgeTint,LinearGradientMode.Vertical);
   if(motion&&!skipped&&fade<.65f&&elapsed.ElapsedMilliseconds>FadeInMilliseconds){
    using(var font=new Font(labelFont.FontFamily,8,FontStyle.Regular))
    using(var brush=new SolidBrush(Color.FromArgb((int)(160*(1-fade)),174,194,228)))
    using(var align=new StringFormat{Alignment=StringAlignment.Far,LineAlignment=StringAlignment.Far})
     g.DrawString("Esc to skip",font,brush,new RectangleF(0,0,Width-18,Height-14),align);
   }
   return true;
  }
   static void BlendEdge(Graphics graphics,Rectangle area,Color from,Color to,LinearGradientMode direction){
   using(var fill=new LinearGradientBrush(area,from,to,direction))graphics.FillRectangle(fill,area);
  }
   protected override void OnPaintBackground(PaintEventArgs e) {}
  protected override void OnPaint(PaintEventArgs e){
   if(Width<1||Height<1)return;
   var g=e.Graphics;
   if(DrawIntro(g))return;
   g.SmoothingMode=SmoothingMode.AntiAlias;
   const float ease=1;
   using(var back=new LinearGradientBrush(ClientRectangle,Color.FromArgb(13,20,34),Color.FromArgb(27,25,54),31f))g.FillRectangle(back,ClientRectangle);
   var x=Width/2f;var y=Height/2f-31+(1-ease)*12;
   float size=69+10*ease;
   var rect=new RectangleF(x-size/2,y-size/2,size,size);
   using(var halo=new SolidBrush(Color.FromArgb((int)(10+24*ease),132,161,255)))g.FillEllipse(halo,x-66,y-66,132,132);
   using(var glass=new LinearGradientBrush(rect,Color.FromArgb(38,142,201),Color.FromArgb(70,50,154),40f))g.FillEllipse(glass,rect);
   using(var border=new Pen(Color.FromArgb(125,215,253),1.25f))g.DrawEllipse(border,rect);
   using(var pen=new Pen(Color.FromArgb(237,251,255),4.4f)){
    pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
    g.DrawLines(pen,new[]{new PointF(x-13,y-12),new PointF(x-13,y+4),new PointF(x-9,y+13),new PointF(x,y+17),new PointF(x+9,y+13),new PointF(x+13,y+4),new PointF(x+13,y-12)});
   }
   using(var star=new SolidBrush(Color.White))g.FillEllipse(star,x+17,y-18,5,5);
   using(var center=new StringFormat{Alignment=StringAlignment.Center})
   using(var white=new SolidBrush(Color.FromArgb(235,240,255)))
   using(var dim=new SolidBrush(Color.FromArgb(167,193,221))){
    g.DrawString("Ultimate AI",titleFont,white,x,y+55,center);
    g.DrawString("Opening your local workspace",labelFont,dim,x,y+100,center);
   }
   using(var track=new SolidBrush(Color.FromArgb(49,58,87)))g.FillRectangle(track,x-57,y+132,114,2);
   using(var cold=new LinearGradientBrush(new RectangleF(x-57,y+132,114,2),Color.FromArgb(91,204,238),Color.FromArgb(151,128,255),0f))
    g.FillRectangle(cold,x-57,y+132,114*(.24f+.76f*ease),2);
  }
  protected override void Dispose(bool disposing){
   if(disposing){if(playback!=null){playback.Dispose();playback=null;}redraw.Dispose();if(poster!=null){poster.Dispose();poster=null;}if(backdrop!=null){backdrop.Dispose();backdrop=null;}titleFont.Dispose();labelFont.Dispose();onReady=null;}
   base.Dispose(disposing);
  }
 }
}
