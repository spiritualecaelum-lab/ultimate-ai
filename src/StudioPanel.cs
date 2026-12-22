using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;

internal sealed class StudioPanel:UserControl {
 static readonly Color Bg=Color.FromArgb(17,21,30), Panel=Color.FromArgb(28,36,55), Ink=Color.FromArgb(240,242,255), Muted=Color.FromArgb(163,176,208), Accent=Color.FromArgb(160,177,255);
 readonly TextBox prompt=new TextBox(), negative=new TextBox(), seed=new TextBox();
 readonly ComboBox size=new ComboBox(), checkpoint=new ComboBox();
 readonly NumericUpDown steps=new NumericUpDown();
 readonly Button generate=new Button(), cancel=new Button(), open=new Button();
 readonly Label status=new Label();
 readonly PictureBox preview=new PictureBox();
 readonly FlowLayoutPanel gallery=new FlowLayoutPanel();
 readonly string output=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"Ultimate AI");
 readonly string engine=Path.Combine(ChatProgram.Home,"ImageStudio.ps1");
 readonly string runtime=Path.Combine(ChatProgram.Root,"Image Studio");
 Process worker;
 IntPtr job=IntPtr.Zero;
 bool stopping;
 internal bool Busy {get{return worker!=null;}}
 internal StudioPanel(){
  BackColor=Bg;ForeColor=Ink;Dock=DockStyle.Fill;
  var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(23,16,23,10)};
  layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,345));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  var controls=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(2,0,13,0)};
  controls.Controls.Add(Title("Image Studio",22,41));
  controls.Controls.Add(Title("Text to image · on this PC",10,28));
  controls.Controls.Add(Title("PROMPT",9,23));
  TextStyle(prompt,true,89);controls.Controls.Add(prompt);
  controls.Controls.Add(Title("NEGATIVE PROMPT  /  OPTIONAL",9,24));
  TextStyle(negative,true,49);controls.Controls.Add(negative);
  controls.Controls.Add(Title("CHECKPOINT",9,24));
  Combo(checkpoint,309);controls.Controls.Add(checkpoint);RefreshModels();
  var load=new Button();Btn(load,"Choose local .safetensors",309);load.Click+=(s,e)=>Choose();controls.Controls.Add(load);
  var opts=new FlowLayoutPanel{Width=316,Height=63,WrapContents=false,Padding=new Padding(0),Margin=new Padding(0)};
  var sz=new Panel{Width=105,Height=56};var st=new Panel{Width=78,Height=56};var se=new Panel{Width=114,Height=56};
  var l1=Title("SIZE",9,20);var l2=Title("STEPS",9,20);var l3=Title("SEED (OPTIONAL)",8,20);
  foreach(var l in new[]{l1,l2,l3})l.Width=105;
  sz.Controls.Add(l1);st.Controls.Add(l2);se.Controls.Add(l3);
  Combo(size,100);size.Location=new Point(0,22);size.Items.AddRange(new object[]{"512 × 512","512 × 768","768 × 512","768 × 768","1024 × 1024"});size.SelectedIndex=0;sz.Controls.Add(size);
  steps.Minimum=4;steps.Maximum=40;steps.Value=20;steps.Location=new Point(0,22);steps.Width=72;steps.BackColor=Panel;steps.ForeColor=Ink;st.Controls.Add(steps);
  TextStyle(seed,false,24);seed.Location=new Point(0,22);seed.Width=108;seed.MaxLength=10;se.Controls.Add(seed);
  opts.Controls.AddRange(new Control[]{sz,st,se});controls.Controls.Add(opts);
  var go=new FlowLayoutPanel{Width=316,Height=42,WrapContents=false};
  Btn(generate,"Generate image",187);generate.BackColor=Accent;generate.ForeColor=Bg;Btn(cancel,"Stop",109);cancel.Enabled=false;
  generate.Click+=async(s,e)=>await Generate();cancel.Click+=(s,e)=>Stop();go.Controls.AddRange(new Control[]{generate,cancel});controls.Controls.Add(go);
  status.Text="Ready";status.MaximumSize=new Size(305,0);status.AutoSize=true;status.ForeColor=Muted;status.Margin=new Padding(3,8,2,0);controls.Controls.Add(status);
  var right=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=4,ColumnCount=1,Padding=new Padding(8,3,0,0)};
  right.RowStyles.Add(new RowStyle(SizeType.Absolute,36));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));right.RowStyles.Add(new RowStyle(SizeType.Absolute,105));right.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
  right.Controls.Add(Title("Local gallery",16,33),0,0);preview.Dock=DockStyle.Fill;preview.SizeMode=PictureBoxSizeMode.Zoom;preview.BackColor=Panel;preview.AccessibleName="Generated image preview";right.Controls.Add(preview,0,1);
  gallery.Dock=DockStyle.Fill;gallery.WrapContents=false;gallery.AutoScroll=true;gallery.AccessibleName="Recent generated images";right.Controls.Add(gallery,0,2);
  Btn(open,"Open image folder",149);open.Click+=(s,e)=>{Directory.CreateDirectory(output);Process.Start(new ProcessStartInfo(output){UseShellExecute=true});};right.Controls.Add(open,0,3);
  layout.Controls.Add(controls,0,0);layout.Controls.Add(right,1,0);Controls.Add(layout);
  RefreshGallery(null);
 }
 Label Title(string t,float pt,int h){return new Label{Text=t,Width=307,Height=h,ForeColor=pt>=14?Ink:Muted,Font=new Font("Segoe UI",pt,pt>=14?FontStyle.Bold:FontStyle.Regular)};}
 void TextStyle(TextBox b,bool multi,int height){b.Multiline=multi;b.Width=309;b.Height=height;b.BackColor=Panel;b.ForeColor=Ink;b.BorderStyle=BorderStyle.FixedSingle;b.ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None;b.MaxLength=1500;}
 void Combo(ComboBox b,int w){b.Width=w;b.BackColor=Panel;b.ForeColor=Ink;b.FlatStyle=FlatStyle.Flat;b.DropDownStyle=ComboBoxStyle.DropDownList;b.Margin=new Padding(3,0,3,4);}
 void Btn(Button b,string t,int w){b.Text=t;b.Width=w;b.Height=33;b.BackColor=Panel;b.ForeColor=Ink;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(63,77,111);b.Cursor=Cursors.Hand;}
 sealed class Choice{internal string Label,Path;internal Choice(string l,string p){Label=l;Path=p;}public override string ToString(){return Label;}}
 void RefreshModels(){
  checkpoint.Items.Clear();checkpoint.Items.Add(new Choice(File.Exists(Path.Combine(runtime,"juggernautXL_version2.safetensors")) ? "Juggernaut XL v2 (default)" : "Installed default (local)",null));
  if(Directory.Exists(runtime))foreach(string f in Directory.GetFiles(runtime,"*.safetensors",SearchOption.TopDirectoryOnly).OrderBy(f=>f,StringComparer.OrdinalIgnoreCase)){
   checkpoint.Items.Add(new Choice(Path.GetFileNameWithoutExtension(f),f));
  }
  checkpoint.SelectedIndex=0;
 }
 void Choose(){
  using(var pick=new OpenFileDialog{Title="Choose a trusted SD 1.5 or SDXL checkpoint",Filter="Safetensors checkpoint|*.safetensors",Multiselect=false,CheckFileExists=true}){
   if(pick.ShowDialog(this)!=DialogResult.OK)return;string file=Path.GetFullPath(pick.FileName);
   for(int i=1;i<checkpoint.Items.Count;i++)if(String.Equals(((Choice)checkpoint.Items[i]).Path,file,StringComparison.OrdinalIgnoreCase)){checkpoint.SelectedIndex=i;return;}
   int n=checkpoint.Items.Add(new Choice(Path.GetFileNameWithoutExtension(file),file));checkpoint.SelectedIndex=n;
  }
 }
 internal void EnterPrompt(string value){if(!String.IsNullOrWhiteSpace(value))prompt.Text=value.Trim();prompt.Focus();}
 void RefreshGallery(string select){
  foreach(Control c in gallery.Controls.Cast<Control>().ToArray()){var box=c as PictureBox;if(box!=null&&box.Image!=null)box.Image.Dispose();c.Dispose();}
  if(!Directory.Exists(output))return;
  var files=Directory.GetFiles(output,"ua-*.png").OrderByDescending(File.GetLastWriteTimeUtc).Take(12).ToArray();
  foreach(string f in files){
   var p=new PictureBox{Width=81,Height=81,BackColor=Panel,SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(4,8,4,0),Cursor=Cursors.Hand,AccessibleName=Path.GetFileName(f)};
   try{using(var b=new Bitmap(f))p.Image=b.GetThumbnailImage(85,85,null,IntPtr.Zero);}catch(ArgumentException){p.Dispose();continue;}
   string imagePath=f;p.Click+=(a,b)=>ShowFile(imagePath);gallery.Controls.Add(p);
  }
  string show=select??files.FirstOrDefault();if(show!=null)ShowFile(show);
 }
 void ShowFile(string f){
  try{Image old=preview.Image;using(var b=new Bitmap(f))preview.Image=new Bitmap(b);if(old!=null)old.Dispose();}
  catch(Exception e){status.Text="Could not open this image: "+e.Message;}
 }
 static string Quote(string s){return "\""+s.Replace("\"","\\\"")+"\"";}
 async Task Generate(){
  if(worker!=null)return;
  string text=prompt.Text.Trim();if(text.Length==0){status.Text="Describe the image you want.";prompt.Focus();return;}
  if(!File.Exists(engine)){status.Text="Image Studio runtime is not installed.";return;}
  int random=-1;if(seed.Text.Trim().Length>0&&(!Int32.TryParse(seed.Text,NumberStyles.None,CultureInfo.InvariantCulture,out random)||random<0)){status.Text="Enter a seed from 0 to 2147483647, or leave it blank.";return;}
  var dimensions=new[]{new[]{512,512},new[]{512,768},new[]{768,512},new[]{768,768},new[]{1024,1024}};
  var wh=dimensions[size.SelectedIndex];string id=Guid.NewGuid().ToString("N");string filename=Path.Combine(output,"ua-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+ "-"+id.Substring(0,6)+".png");
  string jobfile=Path.Combine(runtime,"image-job-"+id+".json");
  try{
   Directory.CreateDirectory(output);Directory.CreateDirectory(runtime);
   var model=(Choice)checkpoint.SelectedItem;
   File.WriteAllText(jobfile,ChatProgram.Json.Serialize(new {prompt=text,negativePrompt=negative.Text.Trim(),width=wh[0],height=wh[1],steps=(int)steps.Value,seed=random,output=filename,checkpoint=model.Path}));
   var psi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","WindowsPowerShell","v1.0","powershell.exe"));
   psi.Arguments="-NoProfile -NonInteractive -File "+Quote(engine)+" -Job "+Quote(jobfile);psi.UseShellExecute=false;psi.CreateNoWindow=true;psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;psi.WorkingDirectory=ChatProgram.Home;
   job=CreateJobObject(IntPtr.Zero,null);if(job==IntPtr.Zero)throw new IOException("Could not create an isolated image job.");
   var limits=new ExtendedLimit();limits.BasicLimit.LimitFlags=0x2000;
   if(!SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(ExtendedLimit))))throw new IOException("Could not configure image-job cancellation.");
   worker=Process.Start(psi);if(!AssignProcessToJobObject(job,worker.Handle)){if(!worker.HasExited)worker.Kill();throw new IOException("Could not keep the image job isolated.");}
   try{worker.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
   var proc=worker;stopping=false;generate.Enabled=false;cancel.Enabled=true;status.Text="Rendering locally. This may use your GPU.";
   var stderr=proc.StandardError.ReadToEndAsync();var stdout=proc.StandardOutput.ReadToEndAsync();
   await Task.WhenAll(stderr,stdout,Task.Run(()=>proc.WaitForExit()));
   if(IsDisposed)return;
   if(stopping){status.Text="Stopped.";return;}
   if(proc.ExitCode!=0||!File.Exists(filename)){string detail=(stderr.Result+"\n"+stdout.Result).Trim();if(detail.Length>250)detail="…"+detail.Substring(detail.Length-249);throw new IOException("Render failed. "+detail);}
   using(var verify=new Bitmap(filename)){if(verify.Width!=wh[0]||verify.Height!=wh[1])throw new IOException("Output size does not match the request.");}
   RefreshGallery(filename);status.Text="Saved "+wh[0]+" × "+wh[1]+" to Pictures / Ultimate AI.";
  }catch(Exception e){if(!IsDisposed)status.Text=e.Message;}
  finally{
   if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
   if(worker!=null){worker.Dispose();worker=null;}
   try{if(File.Exists(jobfile))File.Delete(jobfile);}catch{}
   if(!IsDisposed){generate.Enabled=true;cancel.Enabled=false;}
  }
 }
 internal void Stop(){stopping=true;cancel.Enabled=false;if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}}
 protected override void Dispose(bool disposing){if(disposing){Stop();if(preview.Image!=null)preview.Image.Dispose();foreach(var p in gallery.Controls.OfType<PictureBox>())if(p.Image!=null)p.Image.Dispose();}base.Dispose(disposing);}
 [StructLayout(LayoutKind.Sequential)] struct BasicLimit{public long ProcessTime,JobTime;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Schedule;}
 [StructLayout(LayoutKind.Sequential)] struct ExtendedLimit{public BasicLimit BasicLimit;public ulong ReadCount,WriteCount,OtherCount,ReadBytes,WriteBytes,OtherBytes;public UIntPtr ProcessMem,JobMem,PeakProcessMem,PeakJobMem;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr attrs,string name);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int kind,ref ExtendedLimit info,uint size);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool CloseHandle(IntPtr handle);
}
