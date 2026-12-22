using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Paint-only layer. Button still owns WinForms focus, hit-testing, click and accessibility.
internal class PartnerGlassButton : Button {
 internal const int HoverDurationMs=160;
 readonly Timer hoverTimer = new Timer { Interval=16 };
 readonly Stopwatch clock = new Stopwatch();
 readonly Color normal;
 float hover,from,to;
 bool released, mouseInside;
 protected float HoverFraction { get {return hover;} }
 internal bool HoverAnimating {get{return hoverTimer.Enabled;}}
 internal PartnerGlassButton(Color color){
  normal=color;
  FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
  BackColor=color;ForeColor=Color.FromArgb(224,236,255);
  SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
  hoverTimer.Tick+=(sender,e)=>PaintStep();
 }
 internal static float Ease(float from,float to,double elapsedMs){
  var x=Math.Min(1d,Math.Max(0d,elapsedMs/HoverDurationMs));
  return from+(to-from)*(float)(1d-Math.Pow(1d-x,3d));
 }
 protected virtual bool MotionEnabled(){
  int value;
  return SystemParametersInfo(0x1042,0,out value,0)&&value!=0; // SPI_GETCLIENTAREAANIMATION
 }
 [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
 void WantHover(float value){
  if(released)return;
  if(!MotionEnabled()||!Visible||!Enabled){ClearHover(value);return;}
  if(value==to&&hoverTimer.Enabled)return;
  from=hover;to=value;
  if(from==value){ClearHover(value);return;}
  clock.Restart();hoverTimer.Start();Invalidate();
 }
 void ClearHover(float value){
  hoverTimer.Stop();clock.Reset();from=to=hover=value;Invalidate();
 }
 void PaintStep(){
  if(released)return;
  if(!Visible||!Enabled){ClearHover(0f);return;}
  if(clock.ElapsedMilliseconds>=HoverDurationMs||!MotionEnabled()){ClearHover(to);return;}
  hover=Ease(from,to,clock.Elapsed.TotalMilliseconds);Invalidate();
 }
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);mouseInside=true;WantHover(Enabled?1f:0f);}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);mouseInside=false;WantHover(0f);}
 protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);if(!released){if(!Enabled)ClearHover(0f);else WantHover(mouseInside?1f:0f);}}
 protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!released&&!Visible){mouseInside=false;ClearHover(0f);}}
 protected override void OnHandleDestroyed(EventArgs e){if(!released){mouseInside=false;ClearHover(0f);}base.OnHandleDestroyed(e);}
 protected override void Dispose(bool disposing){
  if(disposing&&!released){released=true;hoverTimer.Stop();hoverTimer.Dispose();clock.Stop();}
  base.Dispose(disposing);
 }
 internal static Color Blend(Color a,Color b,float t){
  return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
 }
 internal static GraphicsPath Outline(Rectangle r,int radius){
  var shape=new GraphicsPath();
  int d=Math.Max(2,Math.Min(2*radius,Math.Min(r.Width,r.Height)));
  shape.AddArc(r.Left,r.Top,d,d,180,90);shape.AddArc(r.Right-d,r.Top,d,d,270,90);
  shape.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);shape.AddArc(r.Left,r.Bottom-d,d,d,90,90);shape.CloseFigure();
  return shape;
 }
 protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.Clear(Color.FromArgb(28,37,52));}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;var rect=Rectangle.Inflate(ClientRectangle,-1,-1);if(rect.Width<3||rect.Height<3)return;
  float t=Enabled?HoverFraction:0f;
  var left=Blend(normal,Color.FromArgb(49,101,135),t);
  var right=Blend(normal,Color.FromArgb(68,62,121),t);
  if(!Enabled){left=Blend(left,Color.FromArgb(25,33,45),.60f);right=left;}
  var edge=Blend(Color.FromArgb(64,78,100),Color.FromArgb(129,211,237),t);
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var path=Outline(rect,7))
  using(var glass=new LinearGradientBrush(rect,left,right,18f))
  using(var border=new Pen(edge)){g.FillPath(glass,path);g.DrawPath(border,path);}
  if(Focused&&ShowFocusCues){
   var focus=Rectangle.Inflate(rect,-3,-3);
   if(focus.Width>0&&focus.Height>0)ControlPaint.DrawFocusRectangle(g,focus,ForeColor,normal);
  }
  TextRenderer.DrawText(g,Text,Font,rect,Enabled?ForeColor:Color.FromArgb(143,156,182),
   TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
 }
}
