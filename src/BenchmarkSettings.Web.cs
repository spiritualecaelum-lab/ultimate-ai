using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using UltimateAI.Benchmark;

internal sealed partial class ReferenceWindow {
 readonly BenchmarkSettingsScope benchmarkSettings=new BenchmarkSettingsScope();
 BenchmarkEntryAdapter benchmarkEntry;
 bool BenchmarkSettingsVisible(){return !IsDisposed&&!Disposing&&!closingWorkflows&&!trayHidden&&Visible&&
  WindowState!=FormWindowState.Minimized&&!partnerSessionPolicy.Suspended;}
 void AttachBenchmarkSettingsLifecycle(){
  var profile=BenchmarkReleaseProfile.Current();
  benchmarkEntry=new BenchmarkEntryAdapter(benchmarkSettings,()=>partnerSessionPolicy.Generation,profile,CreateBenchmarkController);
  VisibleChanged+=(s,e)=>{if(!BenchmarkSettingsVisible())RevokeBenchmarkSettings();};
  SizeChanged+=(s,e)=>{if(!BenchmarkSettingsVisible())RevokeBenchmarkSettings();};
 }
 NativeBenchmarkController CreateBenchmarkController(PinnedBenchmarkPair pair,Func<bool> live){
  // This method is not called without native profile qualification and a
  // deliberate current-view Run. Neither filesystem root comes from WebView.
  var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  var root=Path.Combine(local,"Ultimate AI");
  return new NativeBenchmarkController(computeQueue,new WindowsBenchmarkConsent(this),
   new PinnedBenchmarkExecution(pair,Path.Combine(root,"AI"),root),pair.Qualified,live);
 }
 void RevokeBenchmarkSettings(){
  var entry=benchmarkEntry;
  if(entry!=null)entry.Revoke();else benchmarkSettings.Revoke();
 }
 async Task<bool> BenchmarkSettingsDispatch(Dictionary<string,object> msg){
  string type=Field(msg,"type");
  string request=Field(msg,"request");
  if(type=="benchmarkViewLeave"){
   if(benchmarkEntry!=null)benchmarkEntry.Leave(request);
   return true;
  }
  if(type!="benchmarkViewStatus"&&type!="benchmarkViewRun"&&type!="benchmarkViewStop")return false;
  var entry=benchmarkEntry;
  if(entry==null||!BenchmarkSettingsVisible()){RevokeBenchmarkSettings();return true;}
  int stamp=partnerSessionPolicy.Generation;
  if(type=="benchmarkViewStatus"){
   if(entry.Status(request)!=null&&BenchmarkSettingsVisible()&&partnerSessionPolicy.IsCurrent(stamp)&&entry.Current(request,stamp))
    Post(new {type="benchmarkViewStatus",request,state=entry.Available?"ready":"noVerifiedPair"});
   return true;
  }
  if(type=="benchmarkViewStop"){if(entry.Available)entry.Stop(request,stamp);return true;}
  if(!entry.Available||!entry.Current(request,stamp))return true;
  var finish=await entry.Run(request,stamp);
  if(!BenchmarkSettingsVisible()||!partnerSessionPolicy.IsCurrent(stamp)||!entry.Current(request,stamp))return true;
  var receipt=finish.Receipt;
  Post(new {type="benchmarkViewResult",request,state=finish.Stage.ToString(),runtime=receipt==null?null:BenchmarkReceipt.Runtime,
   rows=receipt==null?null:receipt.ReadRows().Select(r=>new {phase=r.Phase,rate=r.TokensPerSecond,individual=r.IndividualTokensPerSecond,
    input=r.InputTokens,output=r.GeneratedTokens}).ToArray()});
  return true;
 }
}
