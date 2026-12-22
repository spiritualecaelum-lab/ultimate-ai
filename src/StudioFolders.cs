using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class StudioFolders {
 internal const string VideoHost="videos.ultimate.local";
 internal const string VideoOrigin="https://"+VideoHost+"/";
 internal static readonly string VideoOutput=VideoPath();
 static string VideoPath(){
  var known=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos,Environment.SpecialFolderOption.DoNotVerify);
  if(String.IsNullOrEmpty(known))known=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos");
  return Path.Combine(known,"Ultimate AI");
 }
 internal static string FolderFor(string command,string images,string videos){
  if(command=="folder")return images;
  if(command=="videoFolder")return videos;
  throw new ArgumentException("Unsupported media folder command.");
 }
 internal static string ExportPath(string videoOutput,string id){
  if(!Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z"))throw new ArgumentException("Invalid video job ID.");
  return Path.Combine(videoOutput,"ua-video-"+id+".mp4");
 }
 internal sealed class Clip{
  public string name,url; public bool legacy;
  internal DateTime modified;
 }
 static IEnumerable<Clip> From(string folder,string origin,bool legacy){
  try{
   var d=new DirectoryInfo(folder);
   if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)return Enumerable.Empty<Clip>();
   return d.EnumerateFiles("ua-video-*.mp4")
    .Where(f=>Regex.IsMatch(f.Name,@"\Aua-video-[a-f0-9]{32}\.mp4\z")&&(f.Attributes&FileAttributes.ReparsePoint)==0)
    .Select(f=>new Clip{name=f.Name,url=origin+Uri.EscapeDataString(f.Name),legacy=legacy,modified=f.LastWriteTimeUtc}).ToArray();
  }catch(IOException){return Enumerable.Empty<Clip>();}
   catch(UnauthorizedAccessException){return Enumerable.Empty<Clip>();}
 }
 internal static Clip[] ListVideos(string pictures,string videos,string imageOrigin){
  var current=From(videos,VideoOrigin,false);
  var older=String.Equals(pictures,videos,StringComparison.OrdinalIgnoreCase)?Enumerable.Empty<Clip>():From(pictures,imageOrigin,true);
  return current.Concat(older).GroupBy(c=>c.name,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())
   .OrderByDescending(c=>c.modified).Take(12).ToArray();
 }
}
