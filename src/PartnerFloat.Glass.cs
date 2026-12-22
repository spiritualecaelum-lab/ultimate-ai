using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 PartnerFloatingPanel partnerFloat;
 IWin32Window PartnerModalOwner {get{return partnerFloat!=null&&partnerFloat.Visible&&!partnerFloat.IsDisposed?(IWin32Window)partnerFloat:this;}}
 void OpenPartnerFloat(Screen monitor=null){
  if(!partnerLive||IsDisposed)return;
  if(partnerFloat==null||partnerFloat.IsDisposed){
   partnerFloat=new PartnerFloatingPanel(PartnerLiveMessage,()=>PartnerStop(),partnerHotkey,captureDir==null);
   if(captureDir!=null)partnerFloat.Opacity=.01;
   partnerFloat.PlaceOn(monitor??Screen.PrimaryScreen);
   partnerFloat.Show(); // Do not own it with the main form: it stays available while that form is minimized.
  }
  LiveState();
  partnerFloat.Activate();partnerFloat.FocusMessage();
 }
 void ClosePartnerFloat(){
  if(partnerFloat==null)return;
  var panel=partnerFloat;partnerFloat=null;
  panel.ReleaseAndClose();
 }
 void PublishPartnerAnswer(string text,bool delta){
  Post(new {type="partnerAnswer",text=text,delta=delta});
  if(partnerFloat!=null&&!partnerFloat.IsDisposed)partnerFloat.SetReply(text,delta);
 }
 void PublishPartnerBackup(string text){
  Post(new {type="partnerBackupResult",text=text});
  if(partnerFloat!=null&&!partnerFloat.IsDisposed)partnerFloat.SetReply(text,false);
 }

 sealed class PartnerFloatingPanel:Form {
  const int OrbSize=42,BarWidth=412,BarHeight=78,ReplyHeight=222;
  readonly Func<string,Task> submit;
  readonly Action stop;
  readonly TextBox input;
  readonly Button send,orb,collapse,stopBtn;
  readonly Label status,subheading;
  readonly RichTextBox reply;
  readonly TableLayoutPanel baseLayout;
  readonly Panel answer;
  readonly bool hotkey,allowReveal;
  readonly System.Windows.Forms.Timer revealTimer=new System.Windows.Forms.Timer{Interval=17};
  readonly System.Diagnostics.Stopwatch revealClock=new System.Diagnostics.Stopwatch();
  float revealProgress=1f;
  bool revealDisposed;
  readonly ToolTip hint=new ToolTip();
  bool controlArmedIndicator;
  bool closingByHost,sending,hostBusy,dragging,dragMoved,skipOrbClick,collapsed;
  Point dragFrom,origin;
  public PartnerFloatingPanel(Func<string,Task> ask,Action stopAction,bool hasHotkey,bool enableReveal=true){
   submit=ask;stop=stopAction;hotkey=hasHotkey;allowReveal=enableReveal;revealTimer.Tick+=(s,e)=>RevealTick();
   Text="Ultimate AI Partner";ShowInTaskbar=false;TopMost=true;FormBorderStyle=FormBorderStyle.None;
   StartPosition=FormStartPosition.Manual;KeyPreview=true;BackColor=Color.FromArgb(20,25,36);ForeColor=Color.FromArgb(239,247,254);
   DoubleBuffered=true;ResizeRedraw=true;Size=new Size(BarWidth,BarHeight);MinimumSize=new Size(OrbSize,OrbSize);Opacity=.91;
   Font=new Font("Segoe UI",9.25f);
   baseLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8,5,8,7),BackColor=Color.Transparent};
   baseLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
   baseLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
   baseLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   Controls.Add(baseLayout);
   var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0),BackColor=Color.Transparent};
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,31));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,45));
   var mark=new PartnerMark{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Color.FromArgb(30,40,56)};
   subheading=new Label{Dock=DockStyle.Fill,Text="Live  ·  Partner",ForeColor=Color.FromArgb(171,231,227),AutoEllipsis=true,Margin=new Padding(2,0,0,0),TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent};
   collapse=MakeButton("–",Color.FromArgb(38,49,66));collapse.AccessibleName="Collapse to Partner logo";
   collapse.Click+=(s,e)=>SetCollapsed(true);hint.SetToolTip(collapse,"Collapse to U");
   stopBtn=MakeButton("Stop",Color.FromArgb(48,46,63));stopBtn.AccessibleName="Stop live screen";
   stopBtn.Click+=(s,e)=>stop();hint.SetToolTip(stopBtn,hotkey?"Stop · Ctrl+Space or Esc":"Stop · Esc");
   header.Controls.Add(mark,0,0);header.Controls.Add(subheading,1,0);header.Controls.Add(collapse,2,0);header.Controls.Add(stopBtn,3,0);
   foreach(var target in new Control[]{header,subheading,mark})AttachDrag(target,false);
   var compose=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),BackColor=Color.Transparent};
   compose.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));compose.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));
   input=new TextBox{Dock=DockStyle.Fill,MaxLength=500,AccessibleName="Message Partner",Margin=new Padding(3,5,6,3),Font=new Font("Segoe UI",10.5f),BackColor=Color.FromArgb(34,43,59),ForeColor=Color.FromArgb(242,248,255),BorderStyle=BorderStyle.FixedSingle};
   send=MakeButton("Send",Color.FromArgb(49,67,103));send.AccessibleName="Send to Partner";
   send.Click+=async(s,e)=>await Send();
   input.TextChanged+=(s,e)=>UpdateSendEnabled();
   input.KeyDown+=async(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;e.Handled=true;await Send();}};
   compose.Controls.Add(input,0,0);compose.Controls.Add(send,1,0);
   status=new Label{Dock=DockStyle.Bottom,Height=20,Text="",AutoEllipsis=true,ForeColor=Color.FromArgb(165,192,218),Padding=new Padding(1,2,2,0),BackColor=Color.Transparent};
   reply=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.None,BackColor=Color.FromArgb(27,35,49),ForeColor=Color.FromArgb(240,245,251),AccessibleName="Partner reply",Font=new Font("Segoe UI",9.75f)};
   answer=new Panel{Dock=DockStyle.Fill,Margin=new Padding(3,3,3,0),Visible=false,BackColor=Color.Transparent};answer.Controls.Add(reply);answer.Controls.Add(status);
   baseLayout.Controls.Add(header,0,0);baseLayout.Controls.Add(compose,0,1);baseLayout.Controls.Add(answer,0,2);
   orb=new PartnerOrb{Dock=DockStyle.Fill,AccessibleName="Expand Partner logo",Visible=false};
   orb.Click+=(s,e)=>{if(!skipOrbClick)SetCollapsed(false);};AttachDrag(orb,true);
   var menu=new ContextMenuStrip();
   menu.Items.Add("Expand Partner",null,(s,e)=>SetCollapsed(false));
   menu.Items.Add("Stop live screen",null,(s,e)=>stop());
   orb.ContextMenuStrip=menu;hint.SetToolTip(orb,hotkey?"Partner is live · click to expand · Ctrl+Space stops":"Partner is live · click to expand · right-click to stop");
   Controls.Add(orb);
   KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){e.Handled=true;e.SuppressKeyPress=true;stop();}};
   FormClosing+=(s,e)=>{if(!closingByHost){e.Cancel=true;BeginInvoke(new Action(stop));}};
   Activated+=(s,e)=>ApplyOpacity();Deactivate+=(s,e)=>ApplyOpacity();
   SizeChanged+=(s,e)=>ApplyShape();
   ApplyShape();
  }
  static Button MakeButton(string t,Color c){
   var b=new PartnerGlassButton(c){Text=t,Dock=DockStyle.Fill,Margin=new Padding(1,3,1,3)};
   return b;
  }
  protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}}
  protected override void OnShown(EventArgs e){
   base.OnShown(e);try{SetWindowDisplayAffinity(Handle,0x11);}catch{}
   FocusMessage();
   StartReveal();
  }
  static bool WindowsMotionEnabled(){
   int animation;
   return SystemParametersInfo(0x1042,0,out animation,0)&&animation!=0; // SPI_GETCLIENTAREAANIMATION
  }
  void StartReveal(){
   StopReveal();
   if(IsDisposed||!Visible||!allowReveal||!WindowsMotionEnabled())return;
   revealProgress=0;
   revealClock.Start();revealTimer.Start();
   InvalidateReveal();
  }
  void StopReveal(){
   revealTimer.Stop();revealClock.Reset();revealProgress=1;
  }
  void RevealTick(){
   if(IsDisposed||!Visible){StopReveal();return;}
   revealProgress=Math.Min(1f,(float)revealClock.Elapsed.TotalMilliseconds/220f);
   if(revealProgress>=1f)StopReveal();
   InvalidateReveal();
  }
  void InvalidateReveal(){
   Invalidate();
   if(collapsed)orb.Invalidate();
  }
  protected override void OnVisibleChanged(EventArgs e){
   base.OnVisibleChanged(e);
   if(!Visible&&!revealDisposed&&revealTimer!=null)StopReveal();
  }
  static void PaintReveal(Graphics graphics,Rectangle bounds,float progress,bool compact){
   if(progress<0f||progress>=1f||bounds.Width<6||bounds.Height<6)return;
   float eased=1f-(1f-progress)*(1f-progress)*(1f-progress);
   float decay=(float)Math.Sin(Math.PI*(0.16+0.84*progress))*(1f-progress);
   float sweep=(compact?.2f+.58f*eased:-.14f+1.12f*eased)*bounds.Width;
   float wide=bounds.Width*(compact?1.15f:.72f);
   float tall=bounds.Height*(compact?1.18f:1.55f);
   PaintMist(graphics,new RectangleF(bounds.X+sweep-wide*.5f,bounds.Y-tall*.3f,wide,tall),Color.FromArgb((int)(76*decay),142,211,235));
   PaintMist(graphics,new RectangleF(bounds.X+sweep-wide*.76f,bounds.Y+bounds.Height*.12f,wide*.74f,tall),Color.FromArgb((int)(42*decay),171,154,219));
  }
  static void PaintMist(Graphics graphics,RectangleF bounds,Color center){
   if(center.A<1)return;
   using(var oval=new System.Drawing.Drawing2D.GraphicsPath()){
    oval.AddEllipse(bounds);
    using(var mist=new System.Drawing.Drawing2D.PathGradientBrush(oval)){
     mist.CenterColor=center;
     mist.SurroundColors=new[]{Color.FromArgb(0,center.R,center.G,center.B)};
     graphics.FillPath(mist,oval);
    }
   }
  }
  [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
  void ApplyOpacity(){if(!IsDisposed&&Opacity>.1)Opacity=collapsed?.84:(ContainsFocus?.94:.88);}
  void ApplyShape(){
   if(IsDisposed||Width<2||Height<2)return;
   using(var shape=RoundPath(new Rectangle(0,0,Width,Height),collapsed?OrbSize/2:15)){
    var previous=Region;Region=new Region(shape);if(previous!=null)previous.Dispose();
   }
   Invalidate();
  }
  static System.Drawing.Drawing2D.GraphicsPath RoundPath(Rectangle r,int radius){
   var path=new System.Drawing.Drawing2D.GraphicsPath();int d=Math.Max(2,Math.Min(2*radius,Math.Min(r.Width,r.Height)));
   path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
   path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();
   return path;
  }
  protected override void OnPaintBackground(PaintEventArgs e){
   if(ClientSize.Width<2||ClientSize.Height<2)return;
   var r=new Rectangle(Point.Empty,ClientSize);
   using(var glass=new System.Drawing.Drawing2D.LinearGradientBrush(r,Color.FromArgb(39,51,70),Color.FromArgb(12,17,28),58f))e.Graphics.FillRectangle(glass,r);
   PaintReveal(e.Graphics,r,revealProgress,collapsed);
   using(var outline=RoundPath(new Rectangle(1,1,r.Width-2,r.Height-2),collapsed?OrbSize/2:15))
   using(var edge=new Pen(Color.FromArgb(94,159,182),1f)){
    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;e.Graphics.DrawPath(edge,outline);
   }
  }
  void AttachDrag(Control control,bool forOrb){
   control.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left){dragging=true;dragMoved=false;skipOrbClick=false;dragFrom=Cursor.Position;origin=Location;control.Capture=true;}};
   control.MouseMove+=(s,e)=>{
    if(!dragging)return;var p=Cursor.Position;
    if(Math.Abs(p.X-dragFrom.X)>4||Math.Abs(p.Y-dragFrom.Y)>4)dragMoved=true;
    if(dragMoved){if(forOrb)skipOrbClick=true;Location=Clamp(new Point(origin.X+p.X-dragFrom.X,origin.Y+p.Y-dragFrom.Y),Screen.FromPoint(p).WorkingArea);}
   };
   control.MouseUp+=(s,e)=>{dragging=false;control.Capture=false;if(forOrb&&skipOrbClick&&IsHandleCreated)BeginInvoke(new Action(()=>skipOrbClick=false));};
  }
  Point Clamp(Point p,Rectangle s){
   return new Point(Math.Max(s.Left,Math.Min(p.X,Math.Max(s.Left,s.Right-Width))),Math.Max(s.Top,Math.Min(p.Y,Math.Max(s.Top,s.Bottom-Height))));
  }
  public void SetCollapsed(bool value){
   if(IsDisposed||collapsed==value)return;
   var screen=Screen.FromPoint(new Point(Right-1,Top+1));int right=Right;
   collapsed=value;baseLayout.Visible=!value;orb.Visible=value;
   Width=value?OrbSize:Math.Min(BarWidth,screen.WorkingArea.Width-16);
   Height=value?OrbSize:(reply.TextLength>0?ReplyHeight:BarHeight);
   Location=Clamp(new Point(right-Width,Top),screen.WorkingArea);
   if(value){orb.BringToFront();orb.Focus();}else{baseLayout.BringToFront();FocusMessage();}
   ApplyShape();ApplyOpacity();StartReveal();
  }
  async Task Send(){
   if(hostBusy||sending){
    if(ParsePartnerControlMode(input.Text)==-1){string cancel=input.Text;input.Clear();await submit(cancel);}
    return;
   }
   string line=input.Text.Trim();if(line.Length==0)return;
   sending=true;send.Enabled=false;input.Clear();
   SetReply("",false); SetStatus("Working on your message…",true);
   try{await submit(line);}
   catch(Exception e){SetStatus("Message could not be completed.",false);SetReply(e.Message,false);}
   finally{sending=false;if(!IsDisposed){UpdateSendEnabled();if(ContainsFocus&&!collapsed)FocusMessage();}}
  }
  public void PlaceOn(Screen screen){
   var r=screen.WorkingArea;Width=Math.Min(BarWidth,r.Width-16);
   Location=Clamp(new Point(r.Right-Width-18,r.Top+14),r);
  }
  public void FocusMessage(){if(!IsDisposed&&!collapsed&&input.CanFocus)input.Focus();}
  public void SetSource(string source,string time,string note,bool controlArmed){
   if(IsDisposed)return;
   controlArmedIndicator=controlArmed;
   if(source.Length==0)subheading.Text=(controlArmed?"CONTROL ON  ·  ":"LIVE  ·  ")+(String.IsNullOrEmpty(note)?"active display":note);
   else subheading.Text=(controlArmed?"CONTROL ON  ":"LIVE  ")+ "·  "+source;
   hint.SetToolTip(subheading,subheading.Text+(time.Length>0?"  ·  "+time:""));
  }
  void UpdateSendEnabled(){send.Enabled=(!hostBusy&&!sending)||ParsePartnerControlMode(input.Text)==-1;}
  public void SetStatus(string text,bool locked){
   if(IsDisposed)return;
   hostBusy=locked;UpdateSendEnabled();status.Text=text;
   if(reply.TextLength==0&&locked&&!controlArmedIndicator)subheading.Text=text;
  }
  public void SetReply(string text,bool delta){
   if(IsDisposed)return;
   if(delta)reply.AppendText(text);else reply.Text=text;
   answer.Visible=reply.TextLength>0;
   if(!collapsed){
    var screen=Screen.FromControl(this);
    int target=reply.TextLength>0?ReplyHeight:BarHeight;if(Height!=target)Height=target;
    Location=Clamp(Location,screen.WorkingArea);
   }
   reply.SelectionStart=reply.TextLength;reply.ScrollToCaret();
  }
  public void ReleaseAndClose(){if(IsDisposed)return;closingByHost=true;Close();Dispose();}
  protected override void Dispose(bool disposing){if(disposing&&!revealDisposed){StopReveal();revealDisposed=true;revealTimer.Dispose();hint.Dispose();}base.Dispose(disposing);}
  [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr h,uint affinity);
  [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

  sealed class PartnerOrb:PartnerGlassButton {
   public PartnerOrb():base(Color.FromArgb(21,29,46)){Cursor=Cursors.Hand;}
   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    var r=new RectangleF(3,3,Width-6,Height-6);
    using(var shell=new System.Drawing.Drawing2D.LinearGradientBrush(r,Blend(Color.FromArgb(47,97,135),Color.FromArgb(64,138,169),HoverFraction),Blend(Color.FromArgb(38,34,88),Color.FromArgb(77,57,139),HoverFraction),65f))g.FillEllipse(shell,r);
    var panel=FindForm() as PartnerFloatingPanel;
    if(panel!=null)PaintReveal(g,ClientRectangle,panel.revealProgress,true);
    using(var edge=new Pen(Blend(Color.FromArgb(100,233,218),Color.FromArgb(166,238,254),HoverFraction),Focused?2.0f:1.2f))g.DrawEllipse(edge,r);
    float s=Width/42f;g.ScaleTransform(s,s);
    using(var u=new Pen(Color.FromArgb(214,255,255),3.7f)){
     u.StartCap=System.Drawing.Drawing2D.LineCap.Round;u.EndCap=System.Drawing.Drawing2D.LineCap.Round;
     using(var glyph=new System.Drawing.Drawing2D.GraphicsPath()){glyph.AddLine(13,13,13,22);glyph.AddBezier(13,22,13,32,28,32,28,22);glyph.AddLine(28,22,28,13);g.DrawPath(u,glyph);}
    }
    using(var star=new SolidBrush(Color.FromArgb(177,255,242)))g.FillPolygon(star,new[]{new PointF(31,8),new PointF(32.4f,11.4f),new PointF(36,13),new PointF(32.4f,14.4f),new PointF(31,18),new PointF(29.6f,14.4f),new PointF(26,13),new PointF(29.6f,11.4f)});
   }
  }
 }
}
