using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

internal sealed partial class ReferenceWindow {
 readonly List<PromptLibraryEntry> recentVideoPrompts=new List<PromptLibraryEntry>();
 Dictionary<string,PromptLibraryEntry> offeredPrompts=new Dictionary<string,PromptLibraryEntry>(StringComparer.Ordinal);
 const int RecentPromptLimit=30;
 void RememberCompletedVideoPrompt(string prompt,string negative){
  var row=LocalPromptLibrary.Fresh("video",prompt,negative);
  if(!LocalPromptLibrary.Valid(row))return;
  recentVideoPrompts.RemoveAll(x=>LocalPromptLibrary.Same(x,row));
  recentVideoPrompts.Insert(0,row);
  if(recentVideoPrompts.Count>RecentPromptLimit)recentVideoPrompts.RemoveAt(RecentPromptLimit);
 }
 bool PromptLibraryDispatch(Dictionary<string,object> msg){
  var type=Field(msg,"type");
  if(type!="promptLibraryReady"&&type!="promptLibrarySave"&&type!="promptLibraryRemove")return false;
  try{
   var library=new LocalPromptLibrary(ChatProgram.Root);string note="";
   if(type=="promptLibrarySave"){
    PromptLibraryEntry chosen;
    if(!offeredPrompts.TryGetValue(Field(msg,"id"),out chosen)){PromptLibraryState(library,"That recent entry is no longer available.");return true;}
    note=library.Save(chosen)?"Saved to your Prompt Library.":"That prompt is already saved.";
   }else if(type=="promptLibraryRemove")
    note=library.Remove(Field(msg,"id"))?"Removed from your Prompt Library.":"That saved entry is no longer available.";
   PromptLibraryState(library,note);
  }catch(IOException ex){Post(new {type="promptLibraryError",text=ex.Message.StartsWith("Prompt Library is full",StringComparison.Ordinal)?"Prompt Library is full. Remove one saved prompt first.":"The local Prompt Library could not be opened or updated."});}
   catch(UnauthorizedAccessException){Post(new {type="promptLibraryError",text="The local Prompt Library could not be opened or updated."});}
   catch(ArgumentException){Post(new {type="promptLibraryError",text="The local Prompt Library could not be opened or updated."});}
  return true;
 }
 void PromptLibraryState(LocalPromptLibrary library,string text){
  var saved=library.Load();
  LoadStudioHistory();
  var recentImage=new List<PromptLibraryEntry>();
  foreach(var item in studioHistory.Take(120)){
   var row=LocalPromptLibrary.Fresh("image",item.prompt,item.negativePrompt);
   if(!LocalPromptLibrary.Valid(row)||recentImage.Any(x=>LocalPromptLibrary.Same(row,x)))continue;
   recentImage.Add(row);
   if(recentImage.Count>=RecentPromptLimit)break;
  }
  var recent=recentImage.Concat(recentVideoPrompts).ToArray();
  offeredPrompts=recent.ToDictionary(x=>x.id,StringComparer.Ordinal);
  Post(new {type="promptLibraryState",text,saved,
   recent=recent.Select(x=>new{x.id,x.kind,x.prompt,x.negative,saved=saved.Any(y=>LocalPromptLibrary.Same(x,y))}).ToArray()});
 }
}
