
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Collections.Generic;

internal sealed class ApprovedLocalFile : IDisposable {
 readonly List<SafeFileHandle> folders=new List<SafeFileHandle>();
 FileStream stream;
 readonly string path;
 internal long Length { get { return stream.Length; } }
 internal string PathName { get {return path;} }
 internal ApprovedLocalFile(string selected,bool fixedOnly,long min,long max) {
  path=Canonical(selected,fixedOnly);
  try{
   var pending=new Stack<string>();
   for(var d=new DirectoryInfo(Path.GetDirectoryName(path));d!=null;d=d.Parent)pending.Push(d.FullName);
   while(pending.Count>0){
    var p=pending.Pop();
    var h=Open(p,0x80,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
    folders.Add(h);Validate(h,p,true);
   }
   var target=Open(path,0x80000000U,1U,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
   try {
    Validate(target,path,false);
    stream=new FileStream(target,FileAccess.Read);
   }catch{target.Dispose();throw;}
   if(stream.Length<min||stream.Length>max)throw new IOException("The selected file is empty or outside the supported size limit.");
  }catch{Dispose();throw;}
 }
 static string Canonical(string selected,bool fixedOnly){
  if(String.IsNullOrWhiteSpace(selected)||selected.Length<4||selected[1]!=':'||selected[2]!='\\'||selected.IndexOf(':',2)>=0)
   throw new IOException("Choose a regular file on this PC.");
  var p=Path.GetFullPath(selected);
  if(!String.Equals(p,selected,StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a regular file on this PC.");
  var type=new DriveInfo(Path.GetPathRoot(p)).DriveType;
  if(type!=DriveType.Fixed&&(fixedOnly||type!=DriveType.Removable))throw new IOException("Choose a supported local drive.");
  return p;
 }
 static void Validate(SafeFileHandle h,string expected,bool directory) {
  FileInfoNative info;
  if(h.IsInvalid||!GetFileInformationByHandle(h,out info)||(info.Attributes&0x1440)!=0||
    ((info.Attributes&16)!=0)!=directory||(!directory&&info.Links!=1))
   throw new IOException("The selected local file or folder could not be securely opened.");
  var final=new StringBuilder(32768);
  uint n=GetFinalPathNameByHandle(h,final,(uint)final.Capacity,0);
  var resolved=final.ToString();
  if(n==0||n>=final.Capacity||!resolved.StartsWith(@"\\?\",StringComparison.Ordinal)||
     !String.Equals(resolved.Substring(4).TrimEnd('\\'),expected.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
   throw new IOException("The selected path could not be verified.");
 }
 internal string ComparePhysicalIdentity(){
  if(stream==null)throw new ObjectDisposedException("Approved local file");
  FileInfoNative info;
  if(!GetFileInformationByHandle(stream.SafeFileHandle,out info)||info.Links!=1||(info.Attributes&0x1440)!=0||(info.Attributes&16)!=0)
   throw new IOException("Cannot verify the held local model file.");
  return info.Volume.ToString("X8")+":"+info.IndexHigh.ToString("X8")+":"+info.IndexLow.ToString("X8");
 }
 internal bool CompareHasGgufHeader(){
  if(stream==null)throw new ObjectDisposedException("Approved local file");
  stream.Position=0;return stream.ReadByte()==71&&stream.ReadByte()==71&&stream.ReadByte()==85&&stream.ReadByte()==70;
 }
 internal string ComputeModelChecksum(System.Threading.CancellationToken cancel){ stream.Position=0;return ModelChecksum.HashStream(stream,stream.Length,cancel); }
 internal byte[] ReadBytes(int limit) {
  stream.Position=0;long length=stream.Length;
  if(length>limit)throw new IOException("The selected file is outside the supported size limit.");
  var b=new byte[(int)length];int n=0,r;while(n<b.Length&&(r=stream.Read(b,n,b.Length-n))>0)n+=r;
  if(n!=b.Length||stream.ReadByte()!=-1)throw new IOException("The selected file changed while open.");
  return b;
 }

 internal static bool Confirm(System.Windows.Forms.IWin32Window owner,string title,string text,Func<bool> current) {
  if(!current())return false;
  using(var box=new System.Windows.Forms.Form {
    Text=title,StartPosition=System.Windows.Forms.FormStartPosition.CenterParent,
    FormBorderStyle=System.Windows.Forms.FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
    ShowInTaskbar=false,ClientSize=new System.Drawing.Size(560,300) })
  using(var timer=new System.Windows.Forms.Timer {Interval=250}) {
   bool highContrast=System.Windows.Forms.SystemInformation.HighContrast;
   var ink=highContrast?System.Drawing.SystemColors.WindowText:System.Drawing.Color.FromArgb(239,244,255);
   var muted=highContrast?System.Drawing.SystemColors.WindowText:System.Drawing.Color.FromArgb(169,181,202);
   var canvas=highContrast?System.Drawing.SystemColors.Window:System.Drawing.Color.FromArgb(15,21,32);
   var surface=highContrast?System.Drawing.SystemColors.Window:System.Drawing.Color.FromArgb(27,35,52);
   var edge=highContrast?System.Drawing.SystemColors.WindowText:System.Drawing.Color.FromArgb(48,58,80);
   box.BackColor=canvas;box.ForeColor=ink;
   box.Font=System.Drawing.SystemFonts.MessageBoxFont;
   box.AutoScaleMode=System.Windows.Forms.AutoScaleMode.Dpi;
   box.ClientSize=new System.Drawing.Size(570,297);
   var layout=new System.Windows.Forms.TableLayoutPanel { Dock=System.Windows.Forms.DockStyle.Fill,
    BackColor=canvas,ColumnCount=1,RowCount=4,Padding=new System.Windows.Forms.Padding(22,16,22,12) };
   layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent,100));
   layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
   layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
   layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent,100));
   layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
   var badge=new System.Windows.Forms.Label { Text="ULTIMATE AI  /  LOCAL FILE ACCESS",AutoSize=true,
    ForeColor=highContrast?ink:System.Drawing.Color.FromArgb(164,236,220),
    Margin=new System.Windows.Forms.Padding(0,0,0,5) };
   var heading=new System.Windows.Forms.Label { Text=title,AutoSize=true,ForeColor=ink,
    Margin=new System.Windows.Forms.Padding(0,0,0,10) };
   var body=new System.Windows.Forms.Panel {Dock=System.Windows.Forms.DockStyle.Fill,BackColor=surface,
    Padding=new System.Windows.Forms.Padding(12),Margin=new System.Windows.Forms.Padding(0,0,0,8)};
   var copy=new System.Windows.Forms.TextBox { Text=text,Multiline=true,ReadOnly=true,
    Dock=System.Windows.Forms.DockStyle.Fill,ScrollBars=System.Windows.Forms.ScrollBars.Vertical,TabStop=true,
    BorderStyle=System.Windows.Forms.BorderStyle.None,BackColor=surface,ForeColor=ink,AccessibleName="Exact file and scope" };
   body.Controls.Add(copy);
   var actions=new System.Windows.Forms.FlowLayoutPanel { Dock=System.Windows.Forms.DockStyle.Fill,AutoSize=true,WrapContents=false,
    BackColor=canvas,FlowDirection=System.Windows.Forms.FlowDirection.RightToLeft,Margin=new System.Windows.Forms.Padding(0) };
   var no=new System.Windows.Forms.Button {Text="Cancel",MinimumSize=new System.Drawing.Size(96,34),AutoSize=true,
    Margin=new System.Windows.Forms.Padding(8,3,0,3),DialogResult=System.Windows.Forms.DialogResult.Cancel,TabIndex=0};
   var yes=new System.Windows.Forms.Button {Text="Approve once",MinimumSize=new System.Drawing.Size(114,34),AutoSize=true,
    Margin=new System.Windows.Forms.Padding(0,3,0,3),DialogResult=System.Windows.Forms.DialogResult.Yes,TabIndex=1};
   if(!highContrast){
    no.FlatStyle=System.Windows.Forms.FlatStyle.Flat;no.UseVisualStyleBackColor=false;
    no.BackColor=surface;no.ForeColor=muted;no.FlatAppearance.BorderColor=edge;
    no.FlatAppearance.MouseOverBackColor=System.Drawing.Color.FromArgb(43,58,78);
    yes.FlatStyle=System.Windows.Forms.FlatStyle.Flat;yes.UseVisualStyleBackColor=false;
    yes.BackColor=System.Drawing.Color.FromArgb(164,236,220);yes.ForeColor=System.Drawing.Color.FromArgb(16,38,38);
    yes.FlatAppearance.BorderColor=System.Drawing.Color.FromArgb(158,234,215);
    yes.FlatAppearance.MouseOverBackColor=System.Drawing.Color.FromArgb(190,248,234);
   }
   actions.Controls.Add(no);actions.Controls.Add(yes);
   layout.Controls.Add(badge,0,0);layout.Controls.Add(heading,0,1);layout.Controls.Add(body,0,2);layout.Controls.Add(actions,0,3);
   box.Controls.Add(layout);
   box.CancelButton=no;box.AcceptButton=no;box.Shown+=(s,e)=>{copy.Select(0,0);no.Select();};
   var deadline=System.Diagnostics.Stopwatch.StartNew();
   timer.Tick+=(s,e)=>{if(!current()||deadline.ElapsedMilliseconds>=60000)box.DialogResult=System.Windows.Forms.DialogResult.Cancel;};
   timer.Start();
   var answer=box.ShowDialog(owner);
   return answer==System.Windows.Forms.DialogResult.Yes&&deadline.ElapsedMilliseconds<60000&&current();
  }
 }

 public void Dispose(){try{if(stream!=null){stream.Dispose();stream=null;}}finally{for(int i=folders.Count-1;i>=0;i--)folders[i].Dispose();folders.Clear();}}
 [StructLayout(LayoutKind.Sequential)]struct FileInfoNative { public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Creation,Access,Write;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow; }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]static extern SafeFileHandle Open(string p,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr templateUnused);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle h,out FileInfoNative info);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="GetFinalPathNameByHandleW")]static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder path,uint size,uint flags);
}
