using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

internal sealed partial class ReferenceWindow {
 public sealed class ChatBigTurn { public string role {get;set;} public string text {get;set;} }
 public sealed class ChatBigConversation {
  public string id {get;set;} public string scope {get;set;} public string title {get;set;}
  public string when {get;set;} public List<ChatBigTurn> turns {get;set;}
 }
 private sealed class ChatBigAttachment { public string name,body; }
 private readonly JavaScriptSerializer chatBigJson=new JavaScriptSerializer{MaxJsonLength=12000000,RecursionLimit=24};
 private readonly List<ChatBigAttachment> chatBigAttachments=new List<ChatBigAttachment>();
 private List<ChatBigConversation> chatBigConversations;
 private ChatBigConversation chatBigCurrent;
 private string chatBigScope="general";
 private bool chatBigPicking,chatBigKeep=true,chatBigCanSave=true;
 private string ChatBigFolder {get{return captureDir==null?Path.Combine(ChatProgram.Root,"Conversations"):Path.Combine(captureDir,"qa-conversations");}}
 private string ChatBigStore {get{return Path.Combine(ChatBigFolder,"history.json");}}
 private static bool ChatBigId(string value){Guid id;return Guid.TryParseExact(value,"N",out id);}
 private static string ChatBigLabel(string key){return key=="workspace"?"Workspace":"General";}
 private static string ChatBigSafeScope(string value){return value=="workspace"?"workspace":"general";}
 private void ChatBigInit(){
  if(chatBigConversations!=null)return;
  chatBigConversations=new List<ChatBigConversation>();
  try{
   chatBigKeep=!File.Exists(Path.Combine(ChatBigFolder,"history-paused"));
   if(!File.Exists(ChatBigStore))return;
   var info=new FileInfo(ChatBigStore);
   if(info.Length>14000000)throw new IOException("Chat history exceeds its local size limit.");
   var data=chatBigJson.Deserialize<List<ChatBigConversation>>(File.ReadAllText(info.FullName));
   if(data==null)return;
   foreach(var row in data.Where(r=>r!=null&&ChatBigId(r.id) && r.turns!=null).Take(100)){
    row.scope=ChatBigSafeScope(row.scope);
    row.title=(row.title??"Conversation").Substring(0,Math.Min(120,(row.title??"Conversation").Length));
    row.turns=row.turns.Where(t=>t!=null&&(t.role=="assistant"||t.role=="user")&&t.text!=null).Take(80).ToList();
    chatBigConversations.Add(row);
   }
  }catch(Exception){chatBigCanSave=false;Post(new {type="status",text="Local chat history could not be opened; the existing file was left untouched."});}
 }
 private void ChatBigSave(){
  if(!chatBigCanSave)return;
  string tmp=null;
  try{
   Directory.CreateDirectory(ChatBigFolder);
   var data=chatBigConversations.OrderByDescending(c=>c.when,StringComparer.Ordinal).ToList();
   string encoded=chatBigJson.Serialize(data);
   tmp=Path.Combine(ChatBigFolder,"history-"+Guid.NewGuid().ToString("N")+".tmp");
   File.WriteAllText(tmp,encoded,new UTF8Encoding(false));
   if(File.Exists(ChatBigStore))File.Replace(tmp,ChatBigStore,null);else File.Move(tmp,ChatBigStore);
  }catch(Exception){chatBigCanSave=false;Post(new {type="status",text="Local chat history could not be saved; this conversation remains open."});}
  finally{if(tmp!=null){try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}}
 }
 private void ChatBigPersist(string role,string text){
  if(String.IsNullOrWhiteSpace(text)||(role!="user"&&role!="assistant"))return;
  ChatBigInit(); if(!chatBigKeep)return;
  if(chatBigCurrent==null){
   if(role!="user")return;
   string title=text.Trim().Replace('\r',' ').Replace('\n',' ');
   if(title.Length>70)title=title.Substring(0,67)+"...";
   chatBigCurrent=new ChatBigConversation{id=Guid.NewGuid().ToString("N"),scope=chatBigScope,title=title,turns=new List<ChatBigTurn>()};
   chatBigConversations.Add(chatBigCurrent);
  }
  chatBigCurrent.when=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
  chatBigCurrent.turns.Add(new ChatBigTurn{role=role,text=text.Substring(0,Math.Min(3500,text.Length))});
  while(chatBigCurrent.turns.Count>80)chatBigCurrent.turns.RemoveAt(0);
  while(chatBigConversations.Count>100)chatBigConversations.Remove(chatBigConversations.OrderBy(c=>c.when,StringComparer.Ordinal).First());
  ChatBigSave();
 }
 private void ChatBigSearch(string query){
  ChatBigInit();
  query=(query??"").Trim(); if(query.Length>100)query=query.Substring(0,100);
  var list=chatBigConversations.Where(c=>query.Length==0||(c.title??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||ChatBigLabel(c.scope).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||c.turns.Any(t=>t.text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))
    .OrderByDescending(c=>c.when,StringComparer.Ordinal).Take(40)
    .Select(c=>new {id=c.id,title=c.title,project=ChatBigLabel(c.scope),when=c.when,active=chatBigCurrent!=null&&chatBigCurrent.id==c.id}).ToList();
  Post(new {type="chatBigResults",items=list,saving=chatBigKeep&&chatBigCanSave});
 }
 private void ChatBigSendWorkspace(){
  Post(new {type="chatBigWorkspace",scope=chatBigScope,attachments=chatBigAttachments.Select(x=>x.name).ToArray(),saving=chatBigKeep});
 }
 private void ChatBigReset(string scope){
  chatBigCurrent=null;chatBigScope=ChatBigSafeScope(scope);history.Clear();chatBigAttachments.Clear();
  Post(new {type="chatBigOpen",messages=new ChatBigTurn[0],scope=chatBigScope});
  ChatBigSendWorkspace();
 }
 private void ChatBigOpen(string id){
  ChatBigInit();
  var chat=chatBigConversations.FirstOrDefault(c=>c.id==id); if(chat==null)return;
  chatBigCurrent=chatBigKeep?chat:null;chatBigScope=ChatBigSafeScope(chat.scope);
  chatBigAttachments.Clear();history.Clear();
  string pending=null;
  foreach(var t in chat.turns){
   if(t.role=="user")pending=t.text;
   else if(pending!=null){history.Add(ChatProgram.Msg("user",pending));history.Add(ChatProgram.Msg("assistant",t.text));pending=null;}
  }
  if(history.Count>20)history.RemoveRange(0,history.Count-20);
  Post(new {type="chatBigOpen",messages=chat.turns,scope=chatBigScope});
  ChatBigSendWorkspace();
 }
 private bool ChatBigApproveAction(string action){
  if(captureDir!=null || (action!="backup"&&action!="report"&&action!="find"&&action!="handoff"))return true;
  string description=action=="backup"?"Read the configured project folders and write a verified backup and report locally.":action=="report"?"Read the locally saved workspace backup report.":action=="find"?"Search filenames in the configured workspace project folders.":"Read the configured workspace handoff and summarize it locally.";
  bool ok=MessageBox.Show(this,description+"\n\nAllow this action once?","Approve local project action",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
  if(ok && chatBigScope!="workspace"){
   chatBigCurrent=null;history.Clear();chatBigScope="workspace";
   Post(new {type="chatBigOpen",messages=new ChatBigTurn[0],scope=chatBigScope});
   ChatBigSendWorkspace();
  }
  if(!ok)Post(new {type="status",text="Project action not approved. No files were accessed."});
  return ok;
 }
 private static void ChatBigLocalFile(string path){
  if(String.IsNullOrEmpty(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||path.Substring(2).Contains(":")||Path.GetFullPath(path)!=path)
   throw new IOException("Choose a regular file on this PC.");
  var type=new DriveInfo(Path.GetPathRoot(path)).DriveType;
  if(type!=DriveType.Fixed&&type!=DriveType.Removable)throw new IOException("Network or virtual drive attachments are not supported.");
  const FileAttributes blocked=FileAttributes.ReparsePoint|FileAttributes.Offline;
  var item=new FileInfo(path);
  if(!item.Exists||(item.Attributes&blocked)!=0)throw new IOException("Linked or offline files are not supported.");
  for(DirectoryInfo dir=item.Directory;dir!=null;dir=dir.Parent)
   if((dir.Attributes&blocked)!=0)throw new IOException("Choose a file outside linked or offline folders.");
 }
 private static string ChatBigRead(ApprovedLocalFile lease){
  using(var memory=new MemoryStream(lease.ReadBytes(65536),false))
  using(var reader=new StreamReader(memory,new UTF8Encoding(false,true),true)){
   char[] buffer=new char[6001];int count=0,n;
   while(count<buffer.Length&&(n=reader.Read(buffer,count,buffer.Length-count))>0)count+=n;
   if(Array.IndexOf(buffer,'\0',0,count)>=0)throw new IOException("This file is not readable text.");
   int end=Math.Min(count,6000);if(end>0&&Char.IsHighSurrogate(buffer[end-1]))end--;
   return new String(buffer,0,end)+(count>6000?"\n[Excerpt truncated after 6,000 characters]":"");
  }
 }
 private void ChatBigPickerStatus(bool hub,string phase,string text){
  Post(new {type="documentPicker",hub=hub,phase=phase,text=text});
  if(!hub||phase=="attached")Post(new {type="status",text=text});
 }
 private void ChatBigScheduleChoose(bool hub){
  if(chatBigPicking)return;
  if(busy||trayHidden||chatBigAttachments.Count>=3){
   ChatBigPickerStatus(hub,"blocked",busy?"Wait for the current response to finish.":trayHidden?"Restore Ultimate AI before choosing a file.":"Remove an attachment before adding another. Up to three are supported.");
   return;
  }
  chatBigPicking=true;
  // WebView2 callbacks must return before showing modal Windows UI.
  try{
   ChatBigPickerStatus(hub,"choosing","Opening the Windows file chooser…");
   BeginInvoke(new Action(()=>ChatBigChoose(hub)));
  }catch(InvalidOperationException){
   chatBigPicking=false;
   ChatBigPickerStatus(hub,"error","The file chooser could not open. Try again.");
  }
 }
 private void ChatBigChoose(bool hub){
  try{
   if(IsDisposed||Disposing)return;
   using(var d=new OpenFileDialog{Filter="Local text, data and code|*.txt;*.md;*.csv;*.tsv;*.json;*.yml;*.yaml;*.log;*.ini;*.cs;*.js;*.css;*.py;*.xml",Title=hub?"Document Hub: choose a local text file":"Choose a file for "+ChatBigLabel(chatBigScope),CheckFileExists=true,CheckPathExists=true,Multiselect=false,RestoreDirectory=true}){
    if(d.ShowDialog(this)!=DialogResult.OK){ChatBigPickerStatus(hub,"cancelled","No file selected.");return;}
    string f=d.FileName;
    if(!new[]{".txt",".md",".csv",".tsv",".json",".yml",".yaml",".log",".ini",".cs",".js",".css",".py",".xml"}.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase))throw new IOException("Choose a supported local text, data or source file.");
    using(var lease=new ApprovedLocalFile(f,false,1,65536)){
    var scope=chatBigScope;
    string label=Path.GetFileName(f);
    string ask="Read \""+label+"\" and attach it to the next message in "+ChatBigLabel(chatBigScope)+"?\n\nThe local model will receive an excerpt when you click Send. The source file won't be edited. A reply that quotes it can be saved in local chat history.";
    if(!ApprovedLocalFile.Confirm(this,"Approve local attachment",ask,()=>!IsDisposed&&!Disposing&&!closingWorkflows&&!trayHidden&&!busy&&chatBigAttachments.Count<3&&scope==chatBigScope)){ChatBigPickerStatus(hub,"declined","Attachment not approved. Its contents were not read.");return;}
    if(IsDisposed||Disposing||closingWorkflows||trayHidden||busy||chatBigAttachments.Count>=3||scope!=chatBigScope){ChatBigPickerStatus(hub,"cancelled","The workspace or task changed. Choose the file again.");return;}
    chatBigAttachments.Add(new ChatBigAttachment{name=label,body=ChatBigRead(lease)});
    ChatBigSendWorkspace();
    ChatBigPickerStatus(hub,"attached","Attached to the next message only: "+label);
    }
   }
  }catch(DecoderFallbackException){ChatBigPickerStatus(hub,"error","This file could not be decoded as text. Save a UTF-8 copy and try again.");}
  catch(Exception e){ChatBigPickerStatus(hub,"error",e.Message);}
  finally{chatBigPicking=false;}
 } private string ChatBigTakeAttachments(){
  if(chatBigAttachments.Count==0)return null;
  var doc=new StringBuilder();int remaining=5600;
  foreach(var item in chatBigAttachments){
   doc.AppendLine("Approved local attachment: "+item.name);
   int length=Math.Min(item.body.Length,remaining/chatBigAttachments.Count);
   doc.AppendLine(item.body.Substring(0,length));
   if(length<item.body.Length)doc.AppendLine("[Excerpt truncated.]");
   doc.AppendLine("End attachment.");
  }
  chatBigAttachments.Clear();ChatBigSendWorkspace();
  return doc.ToString();
 }
 private Task<bool> ChatBigDispatch(Dictionary<string,object> m){
  string type=Field(m,"type");
  if(type=="chatBigReady"||type=="chatBigSearch"){ChatBigInit();if(type=="chatBigReady")ChatBigSendWorkspace();ChatBigSearch(Field(m,"query"));return Task.FromResult(true);}
  if(type=="chatBigOpen"){if(!busy&&!chatBigPicking)ChatBigOpen(Field(m,"id"));return Task.FromResult(true);}
  if(type=="new"||type=="chatBigScope"){if(!busy&&!chatBigPicking)ChatBigReset(type=="new"?chatBigScope:Field(m,"scope"));return Task.FromResult(true);}
  if(type=="document"||type=="documentHubChoose"){if(captureDir!=null)return Task.FromResult(false);ChatBigScheduleChoose(type=="documentHubChoose");return Task.FromResult(true);}
  if(type=="chatBigDrop"){
   int index;if(!busy&&!chatBigPicking&&Int32.TryParse(Field(m,"index"),out index)&&index>=0&&index<chatBigAttachments.Count)chatBigAttachments.RemoveAt(index);ChatBigSendWorkspace();
   return Task.FromResult(true);
  }
  if(type=="chatBigSaving"){
   if(busy||chatBigPicking)return Task.FromResult(true);
   ChatBigInit();bool desired=Field(m,"enabled")=="True";
   try{
    Directory.CreateDirectory(ChatBigFolder);string settings=Path.Combine(ChatBigFolder,"history-paused");
    if(desired){if(File.Exists(settings))File.Delete(settings);}else File.WriteAllText(settings,"paused");
    chatBigKeep=desired;if(!desired)chatBigCurrent=null;ChatBigSendWorkspace();ChatBigSearch("");
   }catch(Exception){Post(new {type="status",text="Could not change the local history setting."});ChatBigSendWorkspace();}
   return Task.FromResult(true);
  }
  return Task.FromResult(false);
 }
}
