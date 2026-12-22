using System;
using System.Reflection;
using System.Text.RegularExpressions;

[assembly: AssemblyInformationalVersion("2.0.0-rc.1")]

internal static class BuildVersionInfo {
 static readonly Regex Canonical=new Regex(@"\A(?:0|[1-9][0-9]{0,3})(?:\.(?:0|[1-9][0-9]{0,3})){2}(?:-(?:alpha|beta|rc)\.(?:0|[1-9][0-9]{0,3}))?\z",RegexOptions.CultureInvariant);
 internal static string Read(Assembly assembly){
  var tags=assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute),false);
  if(tags.Length!=1)return null;
  return Validate(((AssemblyInformationalVersionAttribute)tags[0]).InformationalVersion);
 }
 internal static string Validate(string value){return value!=null&&value.Length<=24&&Canonical.IsMatch(value)?value:null;}
}

internal sealed partial class ReferenceWindow {
 void PostBuildVersion(){
  string version=BuildVersionInfo.Read(typeof(ReferenceWindow).Assembly);
  if(version!=null)Post(new {type="buildVersion",version});
 }
}
