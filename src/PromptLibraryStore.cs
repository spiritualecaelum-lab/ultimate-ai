using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed class PromptLibraryEntry {
 public string id { get; set; }
 public string kind { get; set; }
 public string prompt { get; set; }
 public string negative { get; set; }
}
internal sealed class LocalPromptLibrary {
 internal const int Limit=80;
 const int MaxBytes=1800000;
 internal const string FileName="prompt-library.json";
 readonly string root;
 readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=10};
 internal LocalPromptLibrary(string appRoot){root=Path.GetFullPath(appRoot);}
 internal static bool Valid(PromptLibraryEntry x){return x!=null&&(x.kind=="image"||x.kind=="video")&&!String.IsNullOrWhiteSpace(x.prompt)&&x.prompt.Length<=1500&&(x.negative==null||x.negative.Length<=1500);}
 internal static bool Same(PromptLibraryEntry x,PromptLibraryEntry y){return x.kind==y.kind&&x.prompt==y.prompt&&(x.negative??"")== (y.negative??"");}
 internal static PromptLibraryEntry Fresh(string kind,string prompt,string negative){return new PromptLibraryEntry{id=Guid.NewGuid().ToString("N"),kind=kind,prompt=prompt,negative=negative??""};}
 void CheckRoot(){
  for(var d=new DirectoryInfo(root);d!=null;d=d.Parent)
   if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("The local Prompt Library folder is unavailable.");
 }
 bool Exists(string path){
  try{
   var a=File.GetAttributes(path);
   if((a&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.Device))!=0)throw new IOException("The Prompt Library data file is unsupported.");
   return true;
  }catch(FileNotFoundException){return false;}
 }
 internal List<PromptLibraryEntry> Load(){
  CheckRoot();
  var path=Path.Combine(root,FileName);
  if(!Exists(path))return new List<PromptLibraryEntry>();
  using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
  using(var r=new StreamReader(f,new UTF8Encoding(false,true))){
   if(f.Length<2||f.Length>MaxBytes)throw new IOException("Prompt Library data is invalid.");
   List<PromptLibraryEntry> rows;
   try{rows=json.Deserialize<List<PromptLibraryEntry>>(r.ReadToEnd());}
   catch(ArgumentException){throw new IOException("Prompt Library data is invalid.");}
   catch(InvalidOperationException){throw new IOException("Prompt Library data is invalid.");}
   Guid id;
   if(rows==null||rows.Count>Limit||rows.Any(x=>!Valid(x)||!Guid.TryParseExact(x.id,"N",out id))||
      rows.Select(x=>x.id).Distinct(StringComparer.Ordinal).Count()!=rows.Count||rows.Where((x,i)=>rows.Take(i).Any(y=>Same(x,y))).Any())
    throw new IOException("Prompt Library data is invalid.");
   return rows;
  }
 }
 internal bool Save(PromptLibraryEntry chosen){
  if(!Valid(chosen))throw new IOException("That prompt is no longer available.");
  var rows=Load();
  if(rows.Any(x=>Same(x,chosen)))return false;
  if(rows.Count>=Limit)throw new IOException("Prompt Library is full. Remove one of your saved prompts first.");
  rows.Insert(0,Fresh(chosen.kind,chosen.prompt,chosen.negative));
  Write(rows);return true;
 }
 internal bool Remove(string id){
  var rows=Load();if(rows.RemoveAll(e=>e.id==id)==0)return false;
  Write(rows);return true;
 }
 void Write(List<PromptLibraryEntry> items){
  CheckRoot();
  var dest=Path.Combine(root,FileName);
  var temp=Path.Combine(root,".prompts-"+Guid.NewGuid().ToString("N")+".tmp");
  bool created=false;
  try{
   var bytes=new UTF8Encoding(false,true).GetBytes(json.Serialize(items));
   if(bytes.Length>MaxBytes)throw new IOException("Prompt Library data is too large.");
   using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    created=true;f.Write(bytes,0,bytes.Length);f.Flush(true);
   }
   CheckRoot();
   if(Exists(dest))File.Replace(temp,dest,null);
   else File.Move(temp,dest);
   created=false;
  }finally{
   if(created){try{CheckRoot();if(Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
 }
}
