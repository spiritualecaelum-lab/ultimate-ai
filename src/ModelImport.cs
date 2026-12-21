using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal static class ModelImport {
 internal const string Sd15File = "v1-5-pruned-emaonly.safetensors";
 internal const long MinimumModel = 256L * 1024 * 1024;
 internal const long MaximumModel = 8L * 1024 * 1024 * 1024;
 const long SpaceReserve = 128L * 1024 * 1024;
 const int MaximumHeader = 4 * 1024 * 1024;
 sealed class Tensor {
  internal long Begin, End;
  internal long[] Shape;
 }
 static readonly Dictionary<string,int> Widths = new Dictionary<string,int>(StringComparer.Ordinal) {
  {"BOOL",1},{"U8",1},{"I8",1},{"I16",2},{"U16",2},{"F16",2},{"BF16",2},
  {"I32",4},{"U32",4},{"F32",4},{"I64",8},{"U64",8},{"F64",8}
 };
 static InvalidDataException Bad() {
  return new InvalidDataException("This is not a supported single-file Stable Diffusion 1.x checkpoint. Select an SD 1.5 .safetensors file, not SDXL, a LoRA, or another architecture.");
 }
 static long Number(object x) {
  if(x is int)return (int)x;
  if(x is long)return (long)x;
  throw Bad();
 }
 static long[] Shape(object x) {
  var a=x as object[];
  if(a==null || a.Length>12)throw Bad();
  return a.Select(Number).ToArray();
 }
 static void ReadExactly(Stream stream,byte[] buf) {
  int n=0;
  while(n<buf.Length){int count=stream.Read(buf,n,buf.Length-n);if(count<=0)throw Bad();n+=count;}
 }
 internal static void ValidateSd15(Stream input) {
  if(input.Length<MinimumModel || input.Length>MaximumModel)throw new InvalidDataException("Choose a Stable Diffusion 1.x checkpoint between 256 MiB and 8 GiB.");
  input.Position=0;
  var prefix=new byte[8];ReadExactly(input,prefix);
  ulong n=0;for(int i=7;i>=0;i--)n=(n<<8)|prefix[i];
  if(n<2 || n>MaximumHeader || n>(ulong)(input.Length-8))throw Bad();
  var bytes=new byte[(int)n];ReadExactly(input,bytes);
  if(bytes[0]!=(byte)'{')throw Bad();
  Dictionary<string,object> json;
  try{json=new JavaScriptSerializer{MaxJsonLength=MaximumHeader,RecursionLimit=10}.DeserializeObject(new UTF8Encoding(false,true).GetString(bytes)) as Dictionary<string,object>;}
  catch(Exception e){if(e is ArgumentException || e is InvalidOperationException)throw Bad();throw;}
  if(json==null||json.Count<100||json.Count>12000)throw Bad();
  var tensors=new List<Tensor>();bool conv=false,attention=false,vae=false,clip=false;
  foreach(var entry in json) {
   if(entry.Key=="__metadata__")continue;
   var d=entry.Value as Dictionary<string,object>;object dtype,rawShape,offset;int width;
   if(d==null||!d.TryGetValue("dtype",out dtype)||!Widths.TryGetValue(dtype as string??"",out width)||!d.TryGetValue("shape",out rawShape)||!d.TryGetValue("data_offsets",out offset))throw Bad();
   var shape=Shape(rawShape);var offsets=Shape(offset);
   if(offsets.Length!=2||offsets[0]<0||offsets[1]<offsets[0])throw Bad();
   try{long len=width;foreach(long x in shape){if(x<0)throw Bad();len=checked(len*x);}if(len!=offsets[1]-offsets[0])throw Bad();}
   catch(OverflowException){throw Bad();}
   tensors.Add(new Tensor{Begin=offsets[0],End=offsets[1],Shape=shape});
   string key=entry.Key;
   if(key=="model.diffusion_model.input_blocks.0.0.weight" && shape.SequenceEqual(new long[]{320,4,3,3}))conv=true;
   if(key.StartsWith("model.diffusion_model.",StringComparison.Ordinal) && key.EndsWith(".attn2.to_k.weight",StringComparison.Ordinal) && shape.Length==2 && shape[1]==768)attention=true;
   if(key=="first_stage_model.encoder.conv_in.weight"&&shape.SequenceEqual(new long[]{128,3,3,3}))vae=true;
   if(key=="cond_stage_model.transformer.text_model.embeddings.token_embedding.weight"&&shape.Length==2&&shape[1]==768)clip=true;
  }
  long end=0;
  foreach(var span in tensors.OrderBy(t=>t.Begin).ThenBy(t=>t.End)){if(span.Begin!=end)throw Bad();end=span.End;}
  if(end!=input.Length-(long)n-8||!conv||!attention||!vae||!clip)throw Bad();
  input.Position=0;
 }
 static string FixedLocalPath(string value) {
  if(String.IsNullOrWhiteSpace(value))throw new IOException("Choose a file on a fixed local drive.");
  string p=Path.GetFullPath(value);string drive=Path.GetPathRoot(p);
  if(String.IsNullOrEmpty(drive)||drive.Length!=3||drive[1]!=':'||p.IndexOf(':',2)>=0||new DriveInfo(drive).DriveType!=DriveType.Fixed)
   throw new IOException("Choose a file on a fixed local drive.");
  return p;
 }
 static bool ExistsRegular(string value,bool directory) {
  try {
   var attr=File.GetAttributes(value);
   if((attr&(FileAttributes.ReparsePoint|FileAttributes.Device))!=0 || (((attr&FileAttributes.Directory)!=0)!=directory))
    throw new IOException("Linked or unsupported files and folders are not accepted.");
   return true;
  }catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
 }
 static void EnsureFolders(string value,bool create) {
  string p=FixedLocalPath(value),root=Path.GetPathRoot(p);
  foreach(string part in p.Substring(root.Length).Split(new[]{Path.DirectorySeparatorChar},StringSplitOptions.RemoveEmptyEntries)) {
   root=Path.Combine(root,part);
   if(!ExistsRegular(root,true)){
    if(!create)throw new IOException("The local folder does not exist.");
    Directory.CreateDirectory(root);
    if(!ExistsRegular(root,true))throw new IOException("The local folder is unavailable.");
   }
  }
 }
 internal static string EnsureModelsFolder(string folder) {
  var target=FixedLocalPath(folder);EnsureFolders(target,true);return target;
 }
 internal static bool IsSd15Installed(string folder) {
  try{
   var dir=FixedLocalPath(folder);EnsureFolders(dir,false);
   var path=Path.Combine(dir,Sd15File);
   return ExistsRegular(path,false)&&new FileInfo(path).Length>=MinimumModel&&new FileInfo(path).Length<=MaximumModel;
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(ArgumentException){return false;}
 }
 internal static void InstallSd15(string source,string folder) {
  var original=FixedLocalPath(source);var root=EnsureModelsFolder(folder);
  if(!Path.GetExtension(original).Equals(".safetensors",StringComparison.OrdinalIgnoreCase))throw Bad();
  EnsureFolders(Path.GetDirectoryName(original),false);
  if(!ExistsRegular(original,false))throw new IOException("The selected file is no longer available.");
  var target=Path.Combine(root,Sd15File);
  if(ExistsRegular(target,false))throw new IOException("Stable Diffusion 1.5 is already installed. No files were replaced.");
  string partial=Path.Combine(root,".model-"+Guid.NewGuid().ToString("N")+".partial");
  bool created=false;
  try{
   using(var input=new FileStream(original,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.SequentialScan)){
    ValidateSd15(input);
    if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace-input.Length<SpaceReserve)
      throw new IOException("There is not enough free disk space to copy the model.");
    EnsureFolders(root,false);
    using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,FileOptions.SequentialScan)){
     created=true;input.CopyTo(output);if(output.Length!=input.Length)throw new IOException("Copy verification failed.");
     output.Flush(true);
    }
   }
   EnsureFolders(root,false);
   if(!ExistsRegular(partial,false)||ExistsRegular(target,false))throw new IOException("The model folder changed. No files were replaced.");
   File.Move(partial,target);created=false;
  }finally {
   if(created){try{EnsureFolders(root,false);if(ExistsRegular(partial,false))File.Delete(partial);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
 }
}
