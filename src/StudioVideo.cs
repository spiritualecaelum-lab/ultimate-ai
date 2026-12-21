using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

internal sealed partial class ReferenceWindow
{
 Process videoWorker;
 bool VideoActive { get { return studioCurrent!=null && studioCurrent.Model=="wan"; } }
 string VideoRuntimePath(params string[] rest){return new[]{"VideoRuntime"}.Concat(rest).Aggregate(ChatProgram.Home,(a,b)=>Path.Combine(a,b));}
 bool HasVideoMode(string mode){
  if(mode=="base")return true;
  string folder=VideoRuntimePath("ComfyUI","models","loras");
  if(mode=="turbo")return File.Exists(Path.Combine(folder,"Wan22_TI2V_5B_Turbo_lora_rank_64_fp16.safetensors"));
  if(mode!="adapter")return false;
  try{
   string file=VideoRuntimePath("video-adapter.json");
   var info=new FileInfo(file);
   if(!info.Exists||info.Length>4096||(info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
   var spec=ChatProgram.Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
   if(spec==null||spec.Count!=2||!spec.ContainsKey("filename")||!spec.ContainsKey("sha256"))return false;
   string name=spec["filename"] as string, hash=spec["sha256"] as string;
   if(name==null||hash==null||!Regex.IsMatch(name,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,100}\.safetensors\z")||!Regex.IsMatch(hash,@"\A[a-f0-9]{64}\z"))return false;
   var model=new FileInfo(Path.Combine(folder,name));
   return model.Exists&&(model.Attributes&FileAttributes.ReparsePoint)==0;
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(InvalidOperationException){return false;}catch(ArgumentException){return false;}
 }
 void VideoGallery(){
  var clips=new DirectoryInfo(imageOutput).EnumerateFiles("ua-video-*.mp4")
   .Where(f=>Regex.IsMatch(f.Name,@"\Aua-video-[a-f0-9]{32}\.mp4\z")&&(f.Attributes&FileAttributes.ReparsePoint)==0)
   .OrderByDescending(f=>f.LastWriteTimeUtc).Take(12).Select(f=>f.Name).ToArray();
  Post(new {type="studioVideos",clips,adapter=HasVideoMode("adapter"),turbo=HasVideoMode("turbo")});
 }
 internal static bool TryVideoExportOptions(Dictionary<string,object> m,out int resolution,out int fps){
  resolution=480;fps=24;
  object value;
  if(m.TryGetValue("resolution",out value)){
   if(!(value is int))return false;
   resolution=(int)value;
  }
  if(m.TryGetValue("fps",out value)){
   if(!(value is int))return false;
   fps=(int)value;
  }
  return (resolution==480||resolution==720)&&(fps==24||fps==30||fps==60);
 }
 void QueueVideo(Dictionary<string,object> m){
  string mode=Field(m,"mode"),p=Field(m,"prompt").Trim();
  int seed,frames,resolution,fps;
  string negative=Field(m,"negative").Trim();
  if(gamingMode){StudioNote("Video is unavailable in Gaming mode.",false);return;}
  if(studioJobs.Count>=StudioMaxQueued){StudioNote("Queue is full.",true);return;}
  if(!TryVideoExportOptions(m,out resolution,out fps)||!HasVideoMode(mode)||p.Length<1||p.Length>1500||
     !Int32.TryParse(Field(m,"frames"),out frames)||(frames!=49&&frames!=81)||negative.Length>1500||
     !Int32.TryParse(Field(m,"seed"),out seed)||seed<0){
   StudioNote("Check the prompt, LoRA, resolution, frame rate and seed.",VideoActive);return;
  }
  try{
   object rawSource;
   bool supplied=m.TryGetValue("source",out rawSource)&&rawSource!=null;
   string source=rawSource as string;
   if(supplied&&String.IsNullOrWhiteSpace(source)){StudioNote("Choose a valid source image.",VideoActive);return;}
   var photo=supplied?ReadStudioPhoto(imageOutput,source):null;
   int w=photo==null||photo.Width>photo.Height?832:480;
   int h=photo!=null&&photo.Height>photo.Width?832:480;
   if(resolution==720){w=w*3/2;h=h*3/2;}
   studioJobs.Add(new StudioJob{Id=Guid.NewGuid().ToString("N"),Model="wan",ModelRevision=mode,
    Name="Wan 2.2 · "+mode,Prompt=p,Negative=mode=="turbo"?"":negative,Frames=frames,Source=photo,Seed=seed,Steps=mode=="turbo"?4:20,
    Width=w,Height=h,VideoResolution=resolution,VideoFps=fps});
   StudioState();
   if(!studioDraining)DrainStudio();
  }catch(IOException e){StudioNote(e.Message,VideoActive);}
   catch(UnauthorizedAccessException){StudioNote("Cannot read the selected photo.",VideoActive);}
 }
 void StopVideo(){
  try{if(videoWorker!=null&&!videoWorker.HasExited)videoWorker.Kill();}
  catch(InvalidOperationException){}
  catch(System.ComponentModel.Win32Exception){StudioNote("Could not stop the video process. Waiting for exit.",true);}
 }
 async Task RunVideo(StudioJob j){
  if(gamingMode||busy||partnerText!=null||imageJob!=null||voiceActive)
   throw new IOException("Finish the current task and leave Gaming mode before rendering video.");
  string python=Path.Combine(ChatProgram.Home,"VideoRuntime","python_embeded","python.exe");
  if(!File.Exists(python))throw new IOException("Wan runtime is not installed. No files were downloaded.");
  var current=j.Source==null?null:ReadStudioPhoto(imageOutput,j.Source.Name);
  if(current!=null&&(current.Bytes!=j.Source.Bytes||current.Modified!=j.Source.Modified))
   throw new IOException("The source changed while queued.");
  var target=Path.Combine(imageOutput,"ua-video-"+j.Id+".mp4");
  var temp=target+".partial";
  var info=new ProcessStartInfo(python,"-I -B -u wan.py"){
   WorkingDirectory=ChatProgram.Home,UseShellExecute=false,CreateNoWindow=true,
   RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
  UnloadTextWorker();
  State(true);
  var watch=Stopwatch.StartNew();
  try{
   using(var locked=current==null?null:File.Open(current.Path,FileMode.Open,FileAccess.Read,FileShare.Read))
   using(var child=Process.Start(info)){
    videoWorker=child;
    string phase="starting Wan",peak="";
    try{
     var errors=StudioLog.Read(child.StandardError,null);
     var output=StudioLog.Read(child.StandardOutput,line=>{
      if(j.Cancelled||!line.StartsWith("WAN "))return;
      var msg=line.Substring(4);
      int value;
      if(msg.StartsWith("verify "))phase="checking "+Path.GetFileName(msg.Substring(7));
      else if(msg=="loading")phase="loading ComfyUI and models";
      else if(msg=="saving"){phase="encoding MP4";j.Status="saving";}
      else if(msg.StartsWith("peak ")&&Int32.TryParse(msg.Substring(5),out value))peak=" · peak PyTorch allocation "+value+" MiB";
      else if(msg.StartsWith("step ")&&Int32.TryParse(msg.Substring(5),out value)&&value>0&&value<=j.Steps){
       phase="sampling";j.Status="sampling";j.Done=value;
      }else return;
      StudioNote("Wan 2.2 · "+phase,true);
      Post(new{type="studioProgress",data=StudioJobState(j)});
     });
     var data=Encoding.UTF8.GetBytes(ChatProgram.Json.Serialize(new{mode=j.ModelRevision,prompt=j.Prompt,negative=j.Negative,frames=j.Frames,seed=j.Seed,source=current==null?null:current.Path,output=temp,resolution=j.VideoResolution,fps=j.VideoFps})+"\n");
     child.StandardInput.BaseStream.Write(data,0,data.Length);
     child.StandardInput.BaseStream.Close();
     await Task.WhenAll(errors,output,Task.Run(()=>child.WaitForExit()));
     if(j.Cancelled){StudioNote("Video stopped.",false);return;}
     if(child.ExitCode!=0)throw new IOException("Wan failed while "+phase+". Check installation, hashes and memory.");
     using(var f=new BinaryReader(File.OpenRead(temp))){
      if(f.BaseStream.Length<32||Encoding.ASCII.GetString(f.ReadBytes(8),4,4)!="ftyp")
       throw new IOException("Invalid MP4 output.");
     }
     File.Move(temp,target);
     VideoGallery();
     StudioNote("Saved MP4 · "+j.ModelRevision+" · seed "+j.Seed+" · "+watch.Elapsed.TotalSeconds.ToString("0.0")+" s"+peak,false);
    }finally{
     StopVideo();
     if(!child.HasExited)child.WaitForExit();
     videoWorker=null;
    }
   }
  }finally{
   State(false);
   try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
}
