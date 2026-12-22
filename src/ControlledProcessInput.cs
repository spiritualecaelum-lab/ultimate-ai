using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace UltimateAI.Benchmark.Dormant {
 internal static class ControlledProcessInput {
  internal static string CommandLine(string image,IEnumerable<string> args){
   if(String.IsNullOrEmpty(image)||args==null)throw new ArgumentException();
   return String.Join(" ",new[]{Quote(image)}.Concat(args.Select(Quote)));
  }
  internal static string Quote(string arg){
   if(arg==null||arg.IndexOf('\0')>=0)throw new ArgumentException("Invalid launcher argument.");
   var b=new StringBuilder();b.Append('"');int slash=0;
   foreach(char c in arg){
    if(c=='\\'){slash++;continue;}
    if(c=='"'){b.Append('\\',slash*2+1);b.Append('"');}
    else{b.Append('\\',slash);b.Append(c);}
    slash=0;
   }
   b.Append('\\',slash*2);b.Append('"');return b.ToString();
  }
  internal static string EnvironmentBlock(string scratch,string windows,string system){
   if(!NormalLocalPath(scratch)||!NormalLocalPath(windows)||!NormalLocalPath(system))throw new ArgumentException();
   var e=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   e["Path"]=system;e["SystemRoot"]=windows;e["windir"]=windows;
   foreach(var key in new[]{"APPDATA","LOCALAPPDATA","PROGRAMDATA","USERPROFILE","HOME","TEMP","TMP"})e[key]=scratch;
   var b=new StringBuilder();
   foreach(var x in e)b.Append(x.Key).Append('=').Append(x.Value).Append('\0');
   return b.Append('\0').ToString();
  }
  internal static bool NormalLocalPath(string p){
   return !String.IsNullOrWhiteSpace(p)&&p.Length<1024&&p.Length>=3&&p[1]==':'&&p[2]=='\\'&&p.IndexOf(':',2)<0&&
     p.IndexOf('\0')<0&&p.IndexOf('=')<0&&p.IndexOf('"')<0&&String.Equals(Path.GetFullPath(p),p,StringComparison.OrdinalIgnoreCase);
  }
  internal static bool Beneath(string root,string full){
   return NormalLocalPath(root)&&NormalLocalPath(full)&&full.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
  }
 }
}
