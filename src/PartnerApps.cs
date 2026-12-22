using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class ReferenceWindow {
 const string PartnerAppList="Chrome, Edge, Steam, Discord, Roblox, Notepad, Calculator";
 string partnerAppQaTarget;
 static bool TryParsePartnerApp(string text,out string app){
  app=null;
  var m=Regex.Match(text??"", @"\A\s*(?:please\s+|can you\s+|could you\s+)?(?:open|launch|start)\s+(?:(?:the\s+)?(?<kind>app|game)\s+)?(?<name>[^\r\n]+?)\s*[.!]?\s*\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(!m.Success)return false;
  string name=m.Groups["name"].Value.ToLowerInvariant();
  string kind=m.Groups["kind"].Value.ToLowerInvariant();
  switch(name){
   case "chrome":case "google chrome": app="Chrome";break;
   case "edge":case "microsoft edge": app="Edge";break;
   case "steam": if(kind.Length>0||Regex.IsMatch(text,@"\b(?:launch|start)\s+steam\b",RegexOptions.IgnoreCase))app="Steam";break;
   case "discord": app="Discord";break;
   case "roblox":case "roblox player": app="Roblox";break;
   case "notepad":app="Notepad";break;
   case "calculator":app="Calculator";break;
  }
  if(kind=="game"&&app!="Roblox")app=null;
  return app!=null||kind.Length>0;
 }
 static string FindKnownPartnerApp(string name){
  var pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
  var x86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
  var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  switch(name){
   case "Chrome":return FirstPartnerExe(Path.Combine(pf,@"Google\Chrome\Application\chrome.exe"),Path.Combine(x86,@"Google\Chrome\Application\chrome.exe"));
   case "Edge":return FirstPartnerExe(Path.Combine(x86,@"Microsoft\Edge\Application\msedge.exe"),Path.Combine(pf,@"Microsoft\Edge\Application\msedge.exe"));
   case "Steam":return FirstPartnerExe(Path.Combine(x86,@"Steam\steam.exe"),Path.Combine(pf,@"Steam\steam.exe"));
   case "Discord":return FirstPartnerExe(Path.Combine(local,@"Discord\Discord.exe"));
   case "Notepad":return FirstPartnerExe(Path.Combine(Environment.SystemDirectory,"notepad.exe"));
   case "Calculator":return FirstPartnerExe(Path.Combine(Environment.SystemDirectory,"calc.exe"));
   case "Roblox":return FindPartnerRobloxShortcutTarget(local);
   default:return null;
  }
 }
 static string FirstPartnerExe(params string[] candidates){
  return candidates.FirstOrDefault(x=>Path.IsPathRooted(x)&&File.Exists(x)&&(File.GetAttributes(x)&FileAttributes.ReparsePoint)==0);
 }
 static bool IsPartnerRobloxTarget(string target,string local){
  if(String.IsNullOrEmpty(target)||!Path.IsPathRooted(target)||!Path.IsPathRooted(local))return false;
  string root=Path.GetFullPath(Path.Combine(local,@"Roblox\Versions"))+Path.DirectorySeparatorChar;
  string full=Path.GetFullPath(target);
  return full.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(full.Substring(root.Length),@"\Aversion-[a-f0-9]{16}\\RobloxPlayerBeta\.exe\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 }
 static string FindPartnerRobloxShortcutTarget(string local){
  var programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
  var common=Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
  foreach(string basePath in new[]{programs,common}){
   if(!Path.IsPathRooted(basePath)||!Directory.Exists(basePath))continue;
   foreach(string relative in new[]{@"Roblox\Roblox Player.lnk",@"Roblox\Roblox.lnk","Roblox Player.lnk","Roblox.lnk"}){
    string lnk=Path.Combine(basePath,relative);
    if(!File.Exists(lnk)||(File.GetAttributes(lnk)&FileAttributes.ReparsePoint)!=0)continue;
    object shell=null,shortcut=null;
    try{
     shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
     const System.Reflection.BindingFlags invoke=System.Reflection.BindingFlags.InvokeMethod;
     const System.Reflection.BindingFlags read=System.Reflection.BindingFlags.GetProperty;
     shortcut=shell.GetType().InvokeMember("CreateShortcut",invoke,null,shell,new object[]{lnk});
     string target=(string)shortcut.GetType().InvokeMember("TargetPath",read,null,shortcut,null);
     string args=(string)shortcut.GetType().InvokeMember("Arguments",read,null,shortcut,null);
     if(!String.IsNullOrWhiteSpace(args)||!IsPartnerRobloxTarget(target,local)||FirstPartnerExe(target)==null)continue;
     string version=Path.GetDirectoryName(target);
     if((File.GetAttributes(version)&FileAttributes.ReparsePoint)==0&&
        (File.GetAttributes(Path.GetDirectoryName(version))&FileAttributes.ReparsePoint)==0&&
        (File.GetAttributes(Path.Combine(local,"Roblox"))&FileAttributes.ReparsePoint)==0)return target;
    }finally{
     if(shortcut!=null)System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
     if(shell!=null)System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
    }
   }
  }
  return null;
 }
 bool TryPartnerOpenApp(string text){
  string app;
  if(!TryParsePartnerApp(text,out app))return false;
  if(app==null){PublishPartnerAnswer("Supported launch commands: "+PartnerAppList+".",false);return true;}
  try{
   if(captureDir!=null){partnerAppQaTarget=app;}
   else{
    string target=FindKnownPartnerApp(app);
    if(target==null){PublishPartnerAnswer("I did not find a supported "+app+" installation.",false);return true;}
    using(var launch=Process.Start(new ProcessStartInfo(target){UseShellExecute=true,ErrorDialog=false,WorkingDirectory=Path.GetDirectoryName(target)})){}
   }
   ResetPartnerSearchContext();
   PublishPartnerRoutineSuccess("Launch requested for "+app+".");
  }catch{PublishPartnerAnswer("Windows could not launch "+app+".",false);}
  return true;
 }
}
