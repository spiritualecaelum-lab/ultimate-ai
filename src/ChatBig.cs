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
 private string ChatBigFolder {get{return Path.Combine(ChatProgram.Root,"Conversations");}}
 private string ChatBigStore {get{return Path.Combine(ChatBigFolder,"history.json");}}
 private static bool ChatBigId(string value){Guid id;return Guid.TryParseExact(value,"N",out id);}
 private static string ChatBigLabel(string key){return key=="project"?"Project":"General";}
 private static string ChatBigSafeScope(string value){return value=="project"?"project":"general";}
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
  if((action!="backup"&&action!="report"&&action!="find"&&action!="handoff"))return true;
  string description=action=="backup"?"Read the configured project folders and write a verified backup and report locally.":action=="report"?"Read the locally saved project backup report.":action=="find"?"Search filenames in the configured project folders.":"Read the configured project handoff and summarize it locally.";
  bool ok=MessageBox.Show(this,description+"\n\nAllow this action once?","Approve local project action",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
  if(ok && chatBigScope!="project"){
   chatBigCurrent=null;history.Clear();chatBigScope="project";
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
 private static string ChatBigRead(string filename,long size,DateTime modified){
  ChatBigLocalFile(filename);
  using(var stream=new FileStream(filename,FileMode.Open,FileAccess.Read,FileShare.Read)){
   if(stream.Length!=size||File.GetLastWriteTimeUtc(filename)!=modified)throw new IOException("The file changed after it was selected. Choose it again.");
   using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true)){
    char[] buffer=new char[6001];int count=0,n;
    while(count<buffer.Length&&(n=reader.Read(buffer,count,buffer.Length-count))>0)count+=n;
    if(Array.IndexOf(buffer,'\0',0,count)>=0)throw new IOException("This file is not readable text.");
    return new String(buffer,0,Math.Min(count,6000))+(count>6000?"\n[Excerpt truncated after 6,000 characters]":"");
   }
  }
 }
 private void ChatBigChoose(){
  if(chatBigPicking||busy||chatBigAttachments.Count>=3)return;
  chatBigPicking=true;
  try{
   using(var d=new OpenFileDialog{Filter="Local text, data and code|*.txt;*.md;*.csv;*.tsv;*.json;*.yml;*.yaml;*.log;*.ini;*.cs;*.js;*.css;*.py;*.xml",Title="Choose a file for "+ChatBigLabel(chatBigScope),CheckFileExists=true,Multiselect=false,RestoreDirectory=true}){
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    string f=d.FileName;
    if(!new[]{".txt",".md",".csv",".tsv",".json",".yml",".yaml",".log",".ini",".cs",".js",".css",".py",".xml"}.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase))throw new IOException("Choose a supported local text, data or source file.");
    ChatBigLocalFile(f);var info=new FileInfo(f);var size=info.Length;var modified=info.LastWriteTimeUtc;
    if(size<1||size>65536)throw new IOException("Choose a non-empty local text file under 64 KB.");
    string label=Path.GetFileName(f);
    string ask="Read \""+label+"\" and attach it to the next message in "+ChatBigLabel(chatBigScope)+"?\n\nThe local model will receive an excerpt when you click Send. The source file won't be edited. A reply that quotes it can be saved in local chat history.";
    if(MessageBox.Show(this,ask,"Approve local attachment",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){Post(new {type="status",text="Attachment not approved. Its contents were not read."});return;}
    chatBigAttachments.Add(new ChatBigAttachment{name=label,body=ChatBigRead(f,size,modified)});
    ChatBigSendWorkspace();
    Post(new {type="status",text="Attached to next message only: "+label});
   }
  }catch(Exception e){Post(new {type="status",text=e.Message});}
  finally{chatBigPicking=false;}
 }
 private string ChatBigTakeAttachments(){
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
  if(type=="document"){ChatBigChoose();return Task.FromResult(true);}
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
