using System;
using UltimateAI.Benchmark;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

internal sealed partial class ReferenceWindow
{
 const int StudioMaxQueued=12;
 readonly List<StudioJob> studioJobs=new List<StudioJob>();
 readonly List<StudioEntry> studioHistory=new List<StudioEntry>();
 StudioJob studioCurrent;
 bool studioLoaded,studioDraining,studioBlocked,studioPaused;
 readonly ComputeQueueSeam computeQueue=new ComputeQueueSeam(new ComputeGate());
 string studioBlockedReason,studioLastFailure;
 string StudioLogFolder{get{return Path.Combine(imageRuntime,"local-studio-history");}}

 sealed class StudioJob
 {
  internal string Id,Name,Model,ModelRevision,Checkpoint,Prompt,Negative,Status="queued";
  internal ComputeQueueSeam.Run ComputeRun; internal readonly StudioNativeReceipt Receipt=new StudioNativeReceipt();
  internal int Frames,VideoResolution,VideoFps,Width,Height,Steps,Seed,Done,Total,Strength; internal StudioPhotoSource Source; internal string EditPrompt;
  internal bool Gaming,Cancelled,Preview;
 }
 public sealed class StudioEntry
 {
  public string file{get;set;}
  public string source{get;set;}
  public string editPrompt{get;set;}
  public int strength{get;set;}
  public string prompt{get;set;}
  public string negativePrompt{get;set;}
  public string model{get;set;}
  public string modelLabel{get;set;}
  public string revision{get;set;}
  public int width{get;set;}
  public int height{get;set;}
  public int steps{get;set;}
  public int seed{get;set;}
  public bool gaming{get;set;}
  public double seconds{get;set;}
  public string created{get;set;}
 }

 void LoadStudioHistory()
 {
  if(studioLoaded)return;
  studioLoaded=true;
  try{
   if(!Directory.Exists(StudioLogFolder)||(File.GetAttributes(StudioLogFolder)&FileAttributes.ReparsePoint)!=0)return;
   foreach(var f in new DirectoryInfo(StudioLogFolder).EnumerateFiles("ua-*.json").OrderByDescending(x=>x.LastWriteTimeUtc).Take(120)){
    try{
     if(f.Length>10000||(f.Attributes&FileAttributes.ReparsePoint)!=0)continue;
     var entry=ChatProgram.Json.Deserialize<StudioEntry>(File.ReadAllText(f.FullName));
     if(entry!=null&&StudioImageName(entry.file)&&Path.GetFileNameWithoutExtension(entry.file)==Path.GetFileNameWithoutExtension(f.Name)&&
        !String.IsNullOrEmpty(entry.prompt)&&entry.prompt.Length<=1500&&entry.seconds>0&&entry.seconds<86400)studioHistory.Add(entry);
    }catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static bool StudioImageName(string f){return !String.IsNullOrEmpty(f)&&Regex.IsMatch(f,@"\Aua-[a-zA-Z0-9._-]{1,140}\.png\z");}
 static StudioPhotoSource ReadStudioPhoto(string folder,string file)
 {
  if(!StudioImageName(file))throw new IOException("Choose a generated image in the local gallery.");
  var directory=new DirectoryInfo(folder);
  for(var d=directory;d!=null;d=d.Parent)
   if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked or missing image locations are not supported.");
  var path=Path.GetFullPath(Path.Combine(directory.FullName,file));
  if(!String.Equals(Path.GetDirectoryName(path),directory.FullName,StringComparison.OrdinalIgnoreCase))throw new IOException("Photo is outside the local gallery.");
  var info=new FileInfo(path);
  if(!info.Exists||info.Length<33||info.Length>32*1024*1024||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("The original photo must be a regular PNG in the gallery, under 32 MB.");
  using(var r=new BinaryReader(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))){
   var b=r.ReadBytes(24);
   if(b.Length!=24||BitConverter.ToString(b,0,16)!="89-50-4E-47-0D-0A-1A-0A-00-00-00-0D-49-48-44-52")throw new IOException("The source is not a valid PNG.");
   var width=(b[16]<<24)|(b[17]<<16)|(b[18]<<8)|b[19];
   var height=(b[20]<<24)|(b[21]<<16)|(b[22]<<8)|b[23];
   if(width<256||width>1024||height<256||height>1024||width%64!=0||height%64!=0)throw new IOException("The photo must be 256–1024 pixels per side, in multiples of 64.");
   return new StudioPhotoSource{Path=path,Name=file,Width=width,Height=height,Bytes=info.Length,Modified=info.LastWriteTimeUtc};
  }
 }
 sealed class StudioPhotoSource {
  internal string Path,Name;
  internal int Width,Height;
  internal long Bytes;
  internal DateTime Modified;
 }
 void SendStudioPhotoInfo(string f){
  try{
   var photo=ReadStudioPhoto(imageOutput,f);LoadStudioHistory();
   var meta=studioHistory.FirstOrDefault(e=>e.file==f);
   Post(new{type="studioPhotoInfo",file=f,width=photo.Width,height=photo.Height,hasOriginalPrompt=meta!=null});
  }catch(IOException e){Post(new{type="studioPhotoInfo",file=f,error=e.Message});}
   catch(UnauthorizedAccessException){Post(new{type="studioPhotoInfo",file=f,error="The photo could not be opened."});}
 }
 void StudioState(){
  LoadStudioHistory();
  Post(new {type="studioState",active=(studioCurrent==null?null:StudioJobState(studioCurrent)),queue=studioJobs.Select(StudioJobState).ToArray(),limit=StudioMaxQueued,paused=studioPaused,blocked=studioBlocked,blockedReason=studioBlockedReason,lastFailure=studioLastFailure,
    history=studioHistory.Take(30).Select(e=>new {file=e.file,prompt=e.prompt,model=e.modelLabel}).ToArray()});
 }
 static object StudioJobState(StudioJob j){return new {id=j.Id,status=j.Status,prompt=j.Prompt,model=j.Name,width=j.Width,height=j.Height,steps=j.Total>0?j.Total:j.Steps,done=j.Done,edit=j.Model!="wan"&&j.Source!=null,kind=StudioKind(j)};}
 static string StudioKind(StudioJob j){return j.Model=="wan"?(j.Source==null?"textToVideo":"imageToVideo"):j.Preview?"preview":(j.Source==null?"image":"edit");}
 static string StudioKindLabel(StudioJob j){switch(StudioKind(j)){case "textToVideo":return "text-to-video";case "imageToVideo":return "image-to-video";case "preview":return "image preview";case "edit":return "photo edit";default:return "image";}}
 void StudioNote(string s,bool active){Post(new {type="studioNote",text=s,active=active,scope="job"});}
 void StudioSubmission(string s,bool preview=false){Post(new {type="studioNote",text=s,active=studioCurrent!=null,scope="submission"});if(preview)Post(new {type="imageStatus",text=s,active=false});}
 bool StudioDispatch(Dictionary<string,object> m)
 {
  switch(Field(m,"type")){
   case "studioVideo": QueueVideo(m);return true; case "studioSubmit": QueueStudio(m);return true;
   case "studioEdit": QueueStudio(m,true);return true;
   case "studioPhotoInfo": SendStudioPhotoInfo(Field(m,"file"));return true;
   case "studioRemove": RemoveWaitingStudio(Field(m,"id"));return true;
   case "studioCancelActive": CancelActiveStudio(Field(m,"id"));return true;
   case "studioMetadata": SendStudioMetadata(Field(m,"file"));return true;
   case "studioReady": StudioState();return true;
   // Snapshot model selection per job: changing the selector cannot change an active render.
   case "imageModel":
    var key=Field(m,"key");
    if((key=="sd15"&&HasSd15())||(key=="zimage"&&HasZImage())){imageModel=key;selectedCheckpoint=null;zUsingV2=key=="zimage"&&Field(m,"variant")=="ultimate-v2"&&HasZImageV2();}
    ImageModels();return true;
   case "studioUseV2":
    if(imageModel=="zimage"&&HasZImageV2())zUsingV2=true;
    ImageModels();return true;
   case "studioUseBuiltin": zUsingV2=false;ImageModels();return true;
   case "studioBrowse":
   case "checkpoint": ChooseCheckpoint();return true;
   default:return false;
  }
 }
 void SendStudioMetadata(string f)
 {
  LoadStudioHistory();
  var m=StudioImageName(f)?studioHistory.FirstOrDefault(e=>e.file==f):null;
  if(m==null){Post(new {type="studioMetadata",file=f});return;}
  var comparable=studioHistory.Where(x=>x.model==m.model&&x.revision==m.revision&&x.width==m.width&&x.height==m.height&&x.steps==m.steps&&x.gaming==m.gaming&&x.strength==m.strength).Take(15).Select(x=>x.seconds).OrderBy(x=>x).ToArray();
  var n=comparable.Length;
  Post(new {type="studioMetadata",file=f,data=new{m.file,m.prompt,m.negativePrompt,m.model,m.modelLabel,m.width,m.height,m.steps,m.seed,m.gaming,m.seconds,m.created,m.source,m.editPrompt,m.strength},
   count=n,low=n<3?0:comparable[0],high=n<3?0:comparable[n-1],median=n<3?0:(comparable[(n-1)/2]+comparable[n/2])/2});
 }
 void QueueStudio(Dictionary<string,object> m,bool editing=false,bool preview=false)
 {
  if(studioBlocked||closingWorkflows){StudioSubmission(studioBlockedReason??"Ultimate AI is closing. The queue cannot accept new jobs.",preview);return;} if(studioJobs.Count>=StudioMaxQueued){StudioSubmission("Queue is full. Remove a job or wait for a slot.",preview);return;}
  var p=Field(m,"prompt").Trim();
  var n=Field(m,"negativePrompt").Trim();
  int w,h,steps,seed;
  w=0;h=0; if((!editing&&p.Length<1)||p.Length>1500||n.Length>1500||(!editing&&(!Int32.TryParse(Field(m,"width",preview?"512":""),out w)||!Int32.TryParse(Field(m,"height",preview?"512":""),out h)))||
    !Int32.TryParse(Field(m,"steps",preview?"20":""),out steps)||!Int32.TryParse(Field(m,"seed",preview?"-1":""),out seed)||(!editing&&(w<256||w>1024||h<256||h>1024||w%64!=0||h%64!=0))||steps<4||steps>40||seed < -1){
   StudioSubmission("Check the prompt, size, steps and seed.",preview);return;
  }
  var modelKey=imageModel=="zimage"&&zUsingV2?"z-v2":imageModel;
  if(editing&&modelKey=="custom"){StudioSubmission("Photo edits require Z-Image or Stable Diffusion 1.5. Custom checkpoints have not been verified for editing.",preview);return;}
  StudioPhotoSource photo=null;
  var editPrompt="";
  var strength=0;
  if(editing){
   var f=Field(m,"source");
   editPrompt=p;
   if(p.Length>1500||n.Length>1500||!Int32.TryParse(Field(m,"strength"),out strength)||strength<10||strength>90){
    StudioSubmission("Use up to 1,500 prompt characters and a change strength of 10–90%.",preview);return;
   }
   try{photo=ReadStudioPhoto(imageOutput,f);}
   catch(IOException e){StudioSubmission(e.Message,preview);return;}
   catch(UnauthorizedAccessException){StudioSubmission("The photo could not be opened.",preview);return;}
   w=photo.Width;h=photo.Height;
   if(p.Length==0){
    LoadStudioHistory();
    var prior=studioHistory.FirstOrDefault(x=>x.file==f);
    p=prior!=null?prior.prompt:"Preserve the original subject and composition, with natural details and lighting.";
   }
  }
  var custom=selectedCheckpoint;
  string checkpoint=null,name,revision;
  if(modelKey=="zimage"&&HasZImage()){name="Z-Image-Turbo";revision="turbo-q6-k-v1";n="";}
  else if(modelKey=="z-v2"&&HasZImageV2()){name="Z-Image Ultimate v2.0 (BF16)";revision="ultimate-unlock-v2-55367b7b2f4a";n="";}
  else if(modelKey=="sd15"&&HasSd15()){name="Stable Diffusion 1.5";revision="sd15-pruned-ema-v1";checkpoint=Path.Combine(imageRuntime,"v1-5-pruned-emaonly.safetensors");}
  else if(modelKey=="custom"&&!String.IsNullOrEmpty(custom)&&File.Exists(custom)){
   var info=new FileInfo(custom);
   name=Path.GetFileNameWithoutExtension(custom);revision=info.FullName+":"+info.Length+":"+info.LastWriteTimeUtc.Ticks;checkpoint=custom;
  }
  else{StudioSubmission("Choose an installed image model.",preview);return;}
  var job=new StudioJob{Id=Guid.NewGuid().ToString("N"),Model=modelKey,ModelRevision=revision,Name=name,Checkpoint=checkpoint,
   Width=w,Height=h,Steps=steps,Seed=seed>=0?seed:new Random(Guid.NewGuid().GetHashCode()).Next(Int32.MaxValue),Prompt=p,Negative=n,Gaming=gamingMode,Source=photo,Strength=strength,EditPrompt=editPrompt,Preview=preview};
  EnqueueStudio(job);
 }
 void EnqueueStudio(StudioJob j){
  if(!computeQueue.QueueStudio(j.Id)){StudioSubmission("The Studio queue cannot reserve another job.",j.Preview);return;}
  studioJobs.Add(j);StudioState();
  if(j.Preview)Post(new {type="imageStatus",text=studioPaused?"Image queued. Resume the Studio queue to start it.":"Image added to the shared render queue.",active=true,id=j.Id});
  if(!studioDraining&&!studioPaused)DrainStudio();
 }
 void CancelActiveStudio(string id){
  var active=studioCurrent;
  if(String.IsNullOrEmpty(id)||active==null||active.Id!=id||active.Cancelled)return;
  computeQueue.Stop(active.ComputeRun);
  active.Cancelled=true;active.Status="stopping";
  if(active.Model=="wan")StopVideo();else if(imageJob!=null)imageJob.Stop();
  StudioState();
 }
 void RemoveWaitingStudio(string id){
  if(String.IsNullOrEmpty(id))return;
  var queued=studioJobs.FirstOrDefault(x=>x.Id==id);
  if(queued==null)return;
  if(!computeQueue.RemoveStudio(queued.Id)){BlockUnverifiedStudio();StudioState();return;}
  studioJobs.Remove(queued);
  if(queued.Preview)Post(new {type="imageStatus",text="Queued image removed.",active=false,id=queued.Id});
  StudioState();
 }
 void StopStudioJobs()
 {
  foreach(var j in studioJobs.Where(x=>x.Preview))Post(new {type="imageStatus",text="Queued image removed.",active=false,id=j.Id});
  foreach(var waiting in studioJobs)if(!computeQueue.RemoveStudio(waiting.Id))BlockUnverifiedStudio();
  studioJobs.Clear();
  if(studioCurrent!=null){computeQueue.Stop(studioCurrent.ComputeRun);studioCurrent.Cancelled=true;studioCurrent.Status="stopping";}
  StopVideo();if(imageJob!=null)imageJob.Stop();
  StudioState();
 }
 async void DrainStudio()
 {
  if(studioDraining||studioPaused||studioBlocked||closingWorkflows)return;
  studioDraining=true;
  try{
   while(!closingWorkflows&&!IsDisposed&&!studioPaused&&!studioBlocked&&studioJobs.Count>0){
    if(busy||textModeChanging)return;
    if(model.WorkerReserved){
     if(!await UnloadTextWorker()){
      WorkflowResourceStatus("blocked","Local compute is still reserved by the text worker. Studio order has been preserved.");
      return;
     }
    }
    if(closingWorkflows||IsDisposed||studioPaused||studioBlocked||busy||studioJobs.Count==0)return;
    var j=studioJobs[0];
    j.ComputeRun=computeQueue.TryStartStudioHead(j.Id);
    if(j.ComputeRun==null)return;
    studioJobs.RemoveAt(0);studioCurrent=j;j.Status="loading";
    string failure=null;
    try{
     StudioNote("Starting local render.",true);StudioState();
     if(j.Preview)Post(new {type="imageStatus",text="Rendering on your PC. This uses the GPU.",active=true,id=j.Id});
     if(VideoActive)await RunVideo(j);else await RunStudioJob(j);
    }
    catch(StudioQuiescenceException e){studioBlocked=true;studioBlockedReason=e.Message;failure=e.Message;StudioNote(failure,false);}
    catch(Exception e){failure=j.Cancelled?"Render stopped.":"Render failed: "+e.Message;if(!j.Cancelled)studioLastFailure=StudioKindLabel(j)+": "+failure;StudioNote(failure,false);}
    finally{
     if(!computeQueue.FinishStudio(j.ComputeRun,j.Receipt.Proof))BlockUnverifiedStudio();
     studioCurrent=null;
     if(j.Preview)Post(new {type="imageStatus",text=failure??(j.Cancelled?"Render stopped.":"Saved "+j.Width+" × "+j.Height+" to Pictures / Ultimate AI."),active=false,id=j.Id});
     CompleteWorkflowGpuRelease(j);StudioState();
    }
   }
  }finally{studioDraining=false;}
 }
 void BlockUnverifiedStudio(){
  studioBlocked=true;studioBlockedReason=new StudioQuiescenceException().Message;
 }
 void StudioProgress(StudioJob j,string line)
 {
  if(j.Cancelled||studioCurrent!=j)return;
  // Loader progress also contains N/N, but its units are GB/s rather than iteration time.
  var step=Regex.Match(line,@"\|\s*(\d+)/(\d+)\s*-\s*[0-9.]+\s*(?:s/it|it/s|ms/it)");
  if(step.Success){
   int done=Int32.Parse(step.Groups[1].Value,CultureInfo.InvariantCulture), max=Int32.Parse(step.Groups[2].Value,CultureInfo.InvariantCulture);
   if(max>0&&max<=j.Steps&&(max==j.Steps||j.Source!=null)&&done>j.Done&&done<=max){j.Total=max;j.Done=done;j.Status="sampling";Post(new{type="studioProgress",data=StudioJobState(j)});}
  }
  else if(line.IndexOf("sample completed",StringComparison.OrdinalIgnoreCase)>=0||line.IndexOf("vae_decode completed",StringComparison.OrdinalIgnoreCase)>=0){
   j.Done=j.Total>0?j.Total:j.Steps;j.Status="saving";Post(new{type="studioProgress",data=StudioJobState(j)});
  }
 }
 async Task RunStudioJob(StudioJob j)
 {
  Directory.CreateDirectory(imageRuntime); Directory.CreateDirectory(imageOutput);
  var file="ua-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+"-"+j.Id.Substring(0,8)+".png";
  var output=Path.Combine(imageOutput,file);var spec=Path.Combine(imageRuntime,"job-"+j.Id+".json");
  try{
   if(j.Source!=null){
    var current=ReadStudioPhoto(imageOutput,j.Source.Name);
    if(current.Bytes!=j.Source.Bytes||current.Modified!=j.Source.Modified||current.Width!=j.Width||current.Height!=j.Height)throw new IOException("The source photo changed while the edit waited in the queue.");
   }
   File.WriteAllText(spec,ChatProgram.Json.Serialize(new {prompt=j.Prompt,negativePrompt=j.Negative,width=j.Width,height=j.Height,
     steps=j.Steps,seed=j.Seed,output=output,checkpoint=j.Checkpoint,model=(j.Model=="zimage"||j.Model=="z-v2")?"zimage":"sd",zVariant=(j.Model=="z-v2"?"ultimate-v2":null),gamingMode=j.Gaming,initImage=j.Source==null?null:j.Source.Path,initSize=j.Source==null?0:j.Source.Bytes,initModified=j.Source==null?null:j.Source.Modified.Ticks.ToString(CultureInfo.InvariantCulture),editStrength=j.Strength}));
   if(j.Cancelled)return;
   imageJob=new LocalImageRun(j.Receipt);
   var sw=Stopwatch.StartNew();
   await imageJob.Run(spec,line=>StudioProgress(j,line));
   sw.Stop();
   if(j.Cancelled||imageJob.Stopped){StudioNote("Render stopped.",false);return;}
   using(var b=new Bitmap(output)){if(b.Width!=j.Width||b.Height!=j.Height)throw new IOException("Image size did not match the request.");}
   var e=new StudioEntry{file=file,source=j.Source==null?null:j.Source.Name,editPrompt=j.EditPrompt,strength=j.Strength,prompt=j.Prompt,negativePrompt=j.Negative,model=j.Model,modelLabel=j.Name,revision=j.ModelRevision,
    width=j.Width,height=j.Height,steps=j.Steps,seed=j.Seed,gaming=j.Gaming,seconds=sw.Elapsed.TotalSeconds,created=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
   lastImageFile=output;lastImageSeconds=e.seconds;
   LoadStudioHistory();studioHistory.Insert(0,e);if(studioHistory.Count>120)studioHistory.RemoveAt(120);
   var recorded=false;
   try{
    Directory.CreateDirectory(StudioLogFolder);
    if((File.GetAttributes(StudioLogFolder)&FileAttributes.ReparsePoint)!=0)throw new IOException("A linked metadata folder is not supported.");
    var meta=Path.Combine(StudioLogFolder,Path.GetFileNameWithoutExtension(file)+".json");
    var tmp=meta+"."+j.Id+".tmp";
    try{File.WriteAllText(tmp,ChatProgram.Json.Serialize(e));File.Move(tmp,meta);recorded=true;}
    finally{if(File.Exists(tmp))File.Delete(tmp);}
   }catch(IOException){}catch(UnauthorizedAccessException){}
   Gallery();
   StudioNote((j.Source==null?"Saved ":"Saved edited copy, original unchanged. ")+j.Width+" × "+j.Height+" in "+e.seconds.ToString("0.0",CultureInfo.InvariantCulture)+" seconds."+
    (recorded?"":" Image saved, but metadata could not be written."),false);
  }finally{
   if(imageJob!=null){imageJob.Dispose();imageJob=null;}
   try{if(File.Exists(spec))File.Delete(spec);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
}

internal static class StudioLog
{
 internal static async Task<string> Read(StreamReader stream,Action<string> progress)
 {
  var tail=new StringBuilder();string line;
  while((line=await stream.ReadLineAsync())!=null){
   if(progress!=null){try{progress(line);}catch(InvalidOperationException){}}
   if(line.Length>4096)line=line.Substring(line.Length-4096);
   tail.AppendLine(line);
   if(tail.Length>12000)tail.Remove(0,tail.Length-8500);
  }
  return tail.ToString();
 }
}
