using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal sealed partial class ReferenceWindow {
 const int PartnerFileMaxBytes=32768;
 string partnerWorkspace;
 int partnerFileEpoch;
 bool partnerFileWorking;
 static readonly UTF8Encoding PartnerFileUtf8=new UTF8Encoding(false,true);
 static readonly HashSet<string> PartnerFileExtensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".txt",".md",".csv",".tsv",".json",".yaml",".yml"};
 const string PartnerFileHelp="Choose one workspace folder to work in. Commands: choose workspace; list files; read file NAME; create file NAME: TEXT; replace file NAME: TEXT; append file NAME: TEXT; delete file NAME; forget workspace. Use a single filename in that folder, not a path. Edits and recycling require confirmation.";
 void ResetPartnerFiles(){partnerWorkspace=null;partnerFileEpoch++;}
 void PartnerFileResult(string value){PublishPartnerAnswer(value,false);}
 bool TryPartnerFiles(string message){
  var m=message.Trim();
  if(String.Equals(m,"file help",StringComparison.OrdinalIgnoreCase)){PartnerFileResult(PartnerFileHelp);return true;}
  if(String.Equals(m,"forget workspace",StringComparison.OrdinalIgnoreCase)){ResetPartnerFiles();PartnerFileResult("Workspace access cleared.");return true;}
  bool choose=Regex.IsMatch(m,@"\A(?:choose|select|set) (?:a |my |the )?(?:workspace|folder)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  var list=Regex.IsMatch(m,@"\Alist (?:my |the )?(?:workspace )?files\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  var cmd=Regex.Match(m,@"\A(?:please\s+|can you\s+|could you\s+)?(read|create|replace|append|delete|recycle)\s+(?:(?:the|a)\s+)?file\s+(.+)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Singleline);
  if(!choose&&!list&&!cmd.Success)return false;
  if(partnerFileWorking){PartnerFileResult("Finish the current file action or dismiss its review first.");return true;}
  partnerFileWorking=true;
  try{
   if(choose){
    int epoch=partnerFileEpoch;
    using(var dialog=new FolderBrowserDialog{Description="Choose one local workspace folder for this live session",ShowNewFolderButton=false,SelectedPath=partnerWorkspace??""}){
     if(dialog.ShowDialog(PartnerModalOwner)!=DialogResult.OK||epoch!=partnerFileEpoch){PartnerFileResult("Workspace selection cancelled.");return true;}
     using(var holds=HoldPartnerWorkspace(dialog.SelectedPath,out partnerWorkspace)){}
     PartnerFileResult("Workspace: "+partnerWorkspace+"\nAccess resets when Partner stops. Type file help for commands.");
    }
    return true;
   }
   if(partnerWorkspace==null){PartnerFileResult("Type choose workspace to authorize one local folder first.");return true;}
   string root;
   using(var holds=HoldPartnerWorkspace(partnerWorkspace,out root)){
    if(list){
     var names=new List<string>();bool truncated=false;
     foreach(var item in Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly).Take(201)){
      if(names.Count>=30){truncated=true;break;}
      try{string name=Path.GetFileName(item);PartnerFilePath(root,name);ValidatePartnerFile(item);names.Add(name);}catch(IOException){}catch(UnauthorizedAccessException){}
     }
     PartnerFileResult(names.Count==0?"No supported text files found directly in the workspace.":"Workspace files:\n"+String.Join("\n",names.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))+(truncated?"\n(List limited to 30 files.)":""));
     return true;
    }
    var verb=cmd.Groups[1].Value.ToLowerInvariant();var arg=cmd.Groups[2].Value;
    bool write=verb=="create"||verb=="replace"||verb=="append";
    int divider=write?arg.IndexOf(':'):-1;
    if(write&&divider<1){PartnerFileResult("Use "+verb+" file NAME: TEXT");return true;}
    string path=PartnerFilePath(root,write?arg.Substring(0,divider).Trim():arg.Trim());
    string contents=write?arg.Substring(divider+1):null;
    if(contents!=null&&contents.StartsWith(" ",StringComparison.Ordinal))contents=contents.Substring(1);
    if(contents!=null&&(contents.Length>4000||contents.Any(c=>Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t')))throw new IOException("Text must be 4,000 characters or fewer and contain no control characters.");
    if(verb=="read"){PartnerFileResult("File: "+Path.GetFileName(path)+"\n"+ReadPartnerText(path));return true;}
    bool create=verb=="create";
    if(create&&File.Exists(path))throw new IOException("A file already exists with that name. Nothing was overwritten.");
    byte[] before=create?null:ReadPartnerBytes(path);
    string oldText=before==null?"":DecodePartnerText(before);
    int permission=partnerFileEpoch;
    string action=write?verb+" this file":"Move this file to the Recycle Bin";
    string review=action+"?\n\n"+path;
    if(write)review+="\n\n"+(verb=="append"?"Text to append:":"New text:")+"\n"+contents+(verb=="replace"?"\n\nExisting text will be replaced.":"");
    else review+="\n\nPartner will not permanently delete it.";
    if(MessageBox.Show(PartnerModalOwner,review,"Review one file action",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes||permission!=partnerFileEpoch){PartnerFileResult("File action cancelled.");return true;}
    if(!create&&!before.SequenceEqual(ReadPartnerBytes(path)))throw new IOException("File changed during review. Nothing was modified.");
    if(write){
     var newBytes=PartnerFileUtf8.GetBytes(verb=="append"?oldText+contents:contents);
     if(newBytes.Length>PartnerFileMaxBytes)throw new IOException("The edited file would exceed 32 KiB. Nothing was changed.");
     WritePartnerText(path,newBytes,create);
     PartnerFileResult((create?"Created: ":"Updated: ")+path);
    }else{
     RecyclePartnerFile(path,PartnerModalOwner.Handle);
     PartnerFileResult("Moved to Recycle Bin: "+path);
    }
   }
  }catch(Exception e){PartnerStatus("File action did not complete.");PartnerFileResult(e.Message);}
  finally{partnerFileWorking=false;}
  return true;
 }

 static string PartnerFilePath(string root,string name){
  name=(name??"").Trim().Trim('"');
  if(name.Length<1||name.Length>120||name!=name.Trim()||name.StartsWith(".",StringComparison.Ordinal)||name.EndsWith(".",StringComparison.Ordinal)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains("/")||name.Contains("\\")||name.Contains(":")||name.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
   throw new IOException("Use one ordinary file name, not a folder or path.");
  if(Regex.IsMatch(name.Split('.')[0].TrimEnd(),@"\A(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]|CONIN\$|CONOUT\$)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)||!PartnerFileExtensions.Contains(Path.GetExtension(name)))
   throw new IOException("Supported text file types: .txt, .md, .csv, .tsv, .json, .yaml and .yml.");
  var path=Path.GetFullPath(Path.Combine(root,name));
  if(!String.Equals(Path.GetDirectoryName(path),root,StringComparison.OrdinalIgnoreCase))throw new IOException("That file is outside the chosen workspace.");
  return path;
 }
 static bool PartnerFileUnder(string p,string root){
  if(String.IsNullOrEmpty(root))return false;
  root=Path.GetFullPath(root).TrimEnd('\\');
  return p.Equals(root,StringComparison.OrdinalIgnoreCase)||p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase);
 }
 sealed class PartnerFileHandles:IDisposable{
  public readonly List<SafeFileHandle> All=new List<SafeFileHandle>();
  public void Dispose(){for(int i=All.Count-1;i>=0;i--)All[i].Dispose();}
 }
 static PartnerFileHandles HoldPartnerWorkspace(string selected,out string root){
  root=null;
  var result=new PartnerFileHandles();
  try{
   if(String.IsNullOrWhiteSpace(selected)||selected.Length<3||selected[1]!=':'||selected[2]!='\\'||selected.Substring(2).Contains(":"))throw new IOException("Choose a normal folder on your PC.");
   string full=Path.GetFullPath(selected).TrimEnd('\\');string drive=Path.GetPathRoot(full);
   if(full.Length<4||new DriveInfo(drive).DriveType!=DriveType.Fixed)throw new IOException("Choose a folder on a fixed local drive.");
   var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
   var areas=new[]{Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),Path.Combine(home,"Downloads")};
   var protectedPaths=new[]{ChatProgram.Home.TrimEnd(Path.DirectorySeparatorChar),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)};
   if(!areas.Any(x=>PartnerFileUnder(full,x))||protectedPaths.Any(x=>PartnerFileUnder(full,x)))throw new IOException("Choose an ordinary folder under Documents, Desktop, Downloads, Pictures, Music or Videos. App and system folders are not available.");
   var chain=new Stack<string>();for(DirectoryInfo dir=new DirectoryInfo(full);dir.Parent!=null;dir=dir.Parent)chain.Push(dir.FullName);
   while(chain.Count!=0){
    var p=chain.Pop();
    var hold=OpenPartnerHandle(p,0x80,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
    if(hold.IsInvalid){var code=Marshal.GetLastWin32Error();hold.Dispose();throw new Win32Exception(code,"Could not secure the workspace folder.");}
    result.All.Add(hold);
    PartnerFileInfo info;
    if(!GetPartnerHandleInfo(hold,out info)||(info.Attributes&0x410)!=0x10)throw new IOException("Linked or unavailable folders are not supported.");
    if(String.Equals(p,full,StringComparison.OrdinalIgnoreCase)&&(info.Attributes&0x6)!=0)throw new IOException("Hidden or system workspace folders are not supported.");
   }
   root=full;return result;
  }catch{result.Dispose();throw;}
 }
 static void ValidatePartnerFile(string path){
  var attrs=File.GetAttributes(path);
  if((attrs&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline|FileAttributes.Device))!=0)
   throw new IOException("The selected entry is not a supported regular file.");
 }
 static byte[] ReadPartnerBytes(string path){
  var h=OpenPartnerHandle(path,0x80000000,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
  if(h.IsInvalid){var code=Marshal.GetLastWin32Error();h.Dispose();throw new Win32Exception(code,"Could not open that regular file.");}
  using(h){
   PartnerFileInfo info;
   if(!GetPartnerHandleInfo(h,out info)||(info.Attributes&0x1456)!=0||info.Links!=1)throw new IOException("Linked, hidden, protected and nonregular files are not supported.");
   using(var stream=new FileStream(h,FileAccess.Read)){
    if(stream.Length>PartnerFileMaxBytes)throw new IOException("Only text files up to 32 KiB are supported.");
    var bytes=new byte[(int)stream.Length];int read=0,n;
    while(read<bytes.Length&&(n=stream.Read(bytes,read,bytes.Length-read))!=0)read+=n;
    if(read!=bytes.Length)throw new IOException("The file changed while being read.");
    return bytes;
   }
  }
 }
 static string DecodePartnerText(byte[] contents){
  bool bom=contents.Length>=3&&contents[0]==239&&contents[1]==187&&contents[2]==191;
  var text=PartnerFileUtf8.GetString(contents,bom?3:0,contents.Length-(bom?3:0));
  if(text.Any(c=>Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t'))throw new IOException("The file is not ordinary UTF-8 text.");
  return text;
 }
 static string ReadPartnerText(string path){
  var text=DecodePartnerText(ReadPartnerBytes(path));return text.Length>4000?text.Substring(0,4000)+"\n(Preview limited to 4,000 characters.)":text;
 }
 static void WritePartnerText(string path,byte[] content,bool create){
  var temp=Path.Combine(Path.GetDirectoryName(path),".ultimate-"+Guid.NewGuid().ToString("N")+".tmp");
  bool created=false;
  try{
   using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){created=true;f.Write(content,0,content.Length);f.Flush(true);}
   if(create)File.Move(temp,path);else{ValidatePartnerFile(path);File.Replace(temp,path,null);}
   created=false;
  }finally{if(created&&File.Exists(temp))File.Delete(temp);}
 }
 static void RecyclePartnerFile(string path,IntPtr owner){
  ValidatePartnerFile(path);
  var itemId=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
  IPartnerShellItem item=null;
  IPartnerFileOperation operation=null;
  try{
   Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path,IntPtr.Zero,ref itemId,out item));
   operation=(IPartnerFileOperation)new PartnerShellFileOperation();
   // Explicit recycle operation; no permanent File.Delete fallback or elevation prompt.
   Marshal.ThrowExceptionForHR(operation.SetOperationFlags(0x00080000|0x00100000|0x00800000|0x00001000|0x00000400|0x00000004));
   Marshal.ThrowExceptionForHR(operation.SetOwnerWindow(owner));
   Marshal.ThrowExceptionForHR(operation.DeleteItem(item,IntPtr.Zero));
   Marshal.ThrowExceptionForHR(operation.PerformOperations());
   bool aborted;Marshal.ThrowExceptionForHR(operation.GetAnyOperationsAborted(out aborted));
   if(aborted||File.Exists(path))throw new IOException("Windows did not recycle the file. No permanent deletion was attempted.");
  }finally{
   if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);
   if(operation!=null&&Marshal.IsComObject(operation))Marshal.ReleaseComObject(operation);
  }
 }
 [StructLayout(LayoutKind.Sequential)]struct PartnerFileInfo{public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Creation,Access,Write;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]
 static extern SafeFileHandle OpenPartnerHandle(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr templateUnused);
 [DllImport("kernel32.dll",SetLastError=true,EntryPoint="GetFileInformationByHandle")]
 static extern bool GetPartnerHandleInfo(SafeFileHandle h,out PartnerFileInfo info);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
 static extern int SHCreateItemFromParsingName(string path,IntPtr binding,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPartnerShellItem item);
 [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IPartnerShellItem{}
 [ComImport,Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]class PartnerShellFileOperation{}
 [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IPartnerFileOperation {
  [PreserveSig]int Advise(IntPtr sink,out uint cookie); [PreserveSig]int Unadvise(uint cookie);
  [PreserveSig]int SetOperationFlags(uint flags); [PreserveSig]int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string message);
  [PreserveSig]int SetProgressDialog(IntPtr dialog); [PreserveSig]int SetProperties(IntPtr props); [PreserveSig]int SetOwnerWindow(IntPtr owner);
  [PreserveSig]int ApplyPropertiesToItem(IntPtr item); [PreserveSig]int ApplyPropertiesToItems(IntPtr items);
  [PreserveSig]int RenameItem(IntPtr item,IntPtr name,IntPtr sink); [PreserveSig]int RenameItems(IntPtr items,IntPtr name);
  [PreserveSig]int MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink); [PreserveSig]int MoveItems(IntPtr items,IntPtr folder);
  [PreserveSig]int CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink); [PreserveSig]int CopyItems(IntPtr items,IntPtr folder);
  [PreserveSig]int DeleteItem([MarshalAs(UnmanagedType.Interface)]IPartnerShellItem item,IntPtr sink); [PreserveSig]int DeleteItems(IntPtr items);
  [PreserveSig]int NewItem(IntPtr folder,uint attrs,IntPtr name,IntPtr template,IntPtr sink);
  [PreserveSig]int PerformOperations(); [PreserveSig]int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
 }
}
