using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal sealed class ModelReadinessRow {
 public string id {get;set;}
 public string family {get;set;}
 public string name {get;set;}
 public string status {get;set;}
 public string detail {get;set;}
 public long? knownBytes {get;set;}
 public string estimate {get;set;}
 public string provenance {get;set;}
 public string checksum {get;set;}
}
internal enum ReadinessFileState { Present, Missing, Unsupported, Unknown }
internal struct ReadinessFile {
 internal ReadinessFileState State;
 internal long Bytes;
 internal ReadinessFile(ReadinessFileState state,long bytes=0){State=state;Bytes=bytes;}
}
internal static class ModelReadiness {
 const string Local="Local files. Publisher and download origin are not inferred.";
 const string NoHash="Not checked by readiness. No model contents were read.";
 const string ImageFit="Vulkan GPU. The app sets an image-engine budget of 6 GiB in Gaming mode or 12 GiB otherwise; this is a configured budget, not a measured peak or requirement.";
 const string VideoFit="GPU workload. Memory depends on hardware, recipe and export settings; this is not a measured fit check. Gaming mode does not start video jobs.";
 const string ChatFit="The current recipe runs in CPU mode. System RAM, rather than GPU VRAM, limits model fit.";
 const string VideoHash="The video worker checks its configured manifest hashes at render time; this status did not verify them.";
 static string At(string root,string relative){return Path.Combine(root,relative);}
 static string[] Paths(string root,params string[] files){return files.Select(f=>At(root,f)).ToArray();}

 // Metadata only: do not open, hash, load, or download a model in response to a status request.
 internal static ReadinessFile ProbeLocal(string path){
  try{
   var full=Path.GetFullPath(path);var root=Path.GetPathRoot(full);
   if(root==null||root.Length!=3||root[1]!=':'||full.IndexOf(':',2)>=0||new DriveInfo(root).DriveType!=DriveType.Fixed)
    return new ReadinessFile(ReadinessFileState.Unsupported);
   const FileAttributes blocked=FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device;
   for(var d=new DirectoryInfo(Path.GetDirectoryName(full));d!=null;d=d.Parent)
    if((File.GetAttributes(d.FullName)&(blocked|FileAttributes.Directory))!=FileAttributes.Directory)return new ReadinessFile(ReadinessFileState.Unsupported);
   var attributes=File.GetAttributes(full);
   var info=new FileInfo(full);
   if((attributes&(blocked|FileAttributes.Directory))!=0||info.Length<=0)return new ReadinessFile(ReadinessFileState.Unsupported);
   return new ReadinessFile(ReadinessFileState.Present,info.Length);
  }catch(FileNotFoundException){return new ReadinessFile(ReadinessFileState.Missing);}
  catch(DirectoryNotFoundException){return new ReadinessFile(ReadinessFileState.Missing);}
  catch(ArgumentException){return new ReadinessFile(ReadinessFileState.Unsupported);}
  catch(NotSupportedException){return new ReadinessFile(ReadinessFileState.Unsupported);}
  catch(UnauthorizedAccessException){return new ReadinessFile(ReadinessFileState.Unknown);}
  catch(IOException){return new ReadinessFile(ReadinessFileState.Unknown);}
  catch(System.Security.SecurityException){return new ReadinessFile(ReadinessFileState.Unknown);}
 }
 static ReadinessFile Bounded(ReadinessFile f,long min,long max) {
  return f.State==ReadinessFileState.Present&&(f.Bytes<min||f.Bytes>max)?new ReadinessFile(ReadinessFileState.Unsupported,f.Bytes):f;
 }
 static ModelReadinessRow Row(string id,string family,string name,ReadinessFile[] models,ReadinessFile[] runtime,string missing,string estimate,string source=Local,string checksum=NoHash,bool typeUnknown=false){
  long total=0;bool sizes=false,overflow=false;
  foreach(var file in models)if(file.Bytes>0){
   if(file.Bytes>Int64.MaxValue-total){overflow=true;break;}total+=file.Bytes;sizes=true;
  }
  var all=models.Concat(runtime).ToArray();
  string status,detail;
  if(all.Any(x=>x.State==ReadinessFileState.Unsupported)){status="unsupported";detail="A local file does not match this recipe or is not supported at its current location.";}
  else if(all.Any(x=>x.State==ReadinessFileState.Unknown)){status="unknown";detail="Some required files could not be inspected locally.";}
  else if(models.Any(x=>x.State==ReadinessFileState.Missing)){status="missing";detail=missing;}
  else if(runtime.Any(x=>x.State==ReadinessFileState.Missing)){status="needsRuntime";detail="Model files are present, but part of the required local runtime is missing.";}
  else if(typeUnknown){status="unknown";detail="A checkpoint is selected. Its architecture and runtime compatibility are not confirmed by metadata alone.";}
  else{status="ready";detail="Expected local files are present. This does not verify that the model loads or fits this PC.";}
  return new ModelReadinessRow{id=id,family=family,name=name,status=status,detail=detail,knownBytes=sizes&&!overflow?(long?)total:null,estimate=estimate,provenance=source,checksum=checksum};
 }

 internal static ModelReadinessRow[] Inventory(string imageRoot,string chatRoot,string home,string powershell,string selected,Func<string,ReadinessFile> inspect){
  if(inspect==null)throw new ArgumentNullException("inspect");
  var cache=new Dictionary<string,ReadinessFile>(StringComparer.OrdinalIgnoreCase);
  Func<string,ReadinessFile> probe=p=>{ReadinessFile f;if(!cache.TryGetValue(p,out f)){f=inspect(p);cache.Add(p,f);}return f;};
  var ir=Paths(imageRoot,@"vulkan-f5917dd\sd-cli.exe").Concat(Paths(home,@"ImageStudio.Big.ps1")).Concat(new[]{powershell}).Select(probe).ToArray();
  var cr=Paths(chatRoot,@"llama-b13559\llama-server.exe").Select(probe).ToArray();
  var vr=Paths(home,@"VideoRuntime\python_embeded\python.exe",@"VideoRuntime\ComfyUI\nodes.py",@"VideoRuntime\ComfyUI\comfy\options.py","wan.py","wan.json").Select(probe).ToArray();
  var zbase=Paths(imageRoot,@"z-image-turbo\z_image_turbo-Q6_K.gguf",@"z-image-turbo\Qwen3-4B-Instruct-2507-Q4_K_M.gguf",@"z-image-turbo\ae.safetensors").Select(probe).ToArray();
  var vbase=Paths(home,@"VideoRuntime\ComfyUI\models\diffusion_models\wan2.2_ti2v_5B_fp16.safetensors",
    @"VideoRuntime\ComfyUI\models\text_encoders\umt5_xxl_fp8_e4m3fn_scaled.safetensors",
    @"VideoRuntime\ComfyUI\models\vae\wan2.2_vae.safetensors").Select(probe).ToArray();
  var v2=Bounded(probe(At(imageRoot,@"z-image-turbo\z_image_turbo_ultimate_unlock_v2.0_bf16.safetensors")),12309876360L,12309876360L);
  var v2marker=probe(At(imageRoot,@"z-image-turbo\ultimate-unlock-v2.0-download.json"));
  var v2files=zbase.Concat(new[]{v2}).ToArray();
  var v2check=v2marker.State==ReadinessFileState.Present?"A local setup marker exists; no checksum was reverified.":NoHash;
  if(v2marker.State!=ReadinessFileState.Present)v2files=v2files.Concat(new[]{new ReadinessFile(v2marker.State)}).ToArray();
  var custom=String.IsNullOrEmpty(selected)?new ReadinessFile(ReadinessFileState.Missing):
   !".safetensors".Equals(Path.GetExtension(selected),StringComparison.OrdinalIgnoreCase)?new ReadinessFile(ReadinessFileState.Unsupported):
   Bounded(probe(selected),100L*1024*1024,Int64.MaxValue);
  return new[]{
   Row("sd15","Image","Stable Diffusion 1.5",new[]{Bounded(probe(At(imageRoot,ModelImport.Sd15File)),ModelImport.MinimumModel,ModelImport.MaximumModel)},ir,
    "The SD 1.5 slot is empty. Use Install SD 1.5 model for a supported checkpoint.",ImageFit),
   Row("zimage","Image","Z-Image-Turbo",zbase,ir,"The matching Z-Image model, text encoder or decoder is missing.",ImageFit),
   Row("zimage-v2","Image","Z-Image-Turbo Ultimate v2.0",v2files,ir,"This optional variant requires the base Z-Image files, its matching checkpoint, and a local setup marker.",ImageFit,Local,v2check),
   Row("custom-image","Image","Custom image checkpoint",new[]{custom},ir,"No custom checkpoint selected. Use Choose custom checkpoint for a compatible SD 1.5 or SDXL file.",ImageFit,Local,NoHash,true),
   Row("dolphin","Chat","Dolphin 8B",Paths(chatRoot,"Dolphin3.0-Llama3.1-8B-Q4_K_M.gguf").Select(probe).ToArray(),cr,"The supported Dolphin GGUF is missing.",ChatFit),
   Row("qwen","Chat","Qwen Desktop",Paths(chatRoot,@"Qwen4-desktop-test\Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00001-of-00002.gguf",@"Qwen4-desktop-test\Qwen4-35B-A3B-Uncensored-AD-IQ2_XXS-00002-of-00002.gguf").Select(probe).ToArray(),cr,
    "One or both expected Qwen GGUF shards are missing.",ChatFit+" The app requires at least 15 GiB of free system RAM when opening this slot."),
   Row("wan-base","Video","Wan 2.2 5B Base",vbase,vr,"The Wan diffusion model, text encoder or VAE is missing.",VideoFit,Local,VideoHash),
   Row("wan-turbo","Video","Wan Turbo LoRA",vbase.Concat(Paths(home,@"VideoRuntime\ComfyUI\models\loras\Wan22_TI2V_5B_Turbo_lora_rank_64_fp16.safetensors").Select(probe)).ToArray(),
    vr,"Optional Turbo adapter or required Wan base files are missing.",VideoFit,Local,VideoHash),
  };
 }
}
