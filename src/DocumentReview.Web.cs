
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 LocalReviewController docReview;
 bool docReviewPicking,docReviewRunning;
 long docReviewRevision,docReviewEpoch;
 string docReviewPhase="idle",docReviewText="Choose up to three local text files. Nothing is saved to chat.";
 bool DocReviewVisible(){return !IsDisposed&&!Disposing&&!closingWorkflows&&!trayHidden&&Visible&&WindowState!=FormWindowState.Minimized;}
 bool DocReviewCompeting(){return busy||voiceActive||partnerLive||partnerText!=null||partnerFileWorking||chatBigPicking||codeFilePicking||
    studioCurrent!=null||studioDraining||imageJob!=null||generation!=null||modelReadinessBusy||backingUp;}
 LocalReviewController DocReviewController(){return docReview??(docReview=new LocalReviewController(AskDocumentReview));}
 async Task<string> AskDocumentReview(LocalReviewSession.Request request,CancellationToken cancel){
  var prompt=LocalReviewWire.Prompt(request);
  return await model.Ask(new[]{ChatProgram.Msg("user",prompt)},cancel,null,LocalReviewWire.Instructions);
 }
 void DocReviewMessage(string phase,string text,LocalReviewController.Result result=null){
  if(IsDisposed||closingWorkflows)return;
  var controller=DocReviewController();
  if(result!=null&&!controller.ResultStillCurrent(result))return;
  docReviewPhase=phase;docReviewText=text;
  var evidence=result==null?null:result.Evidence;
  var data=controller.Documents().Select(x=>new{id=x.Id,label=x.Label}).ToArray();
  var sources=evidence==null?null:evidence.Sources.Select(x=>new{id=x.Id,label=x.Label,excerpt=x.Excerpt,partialLine=x.PartialLine}).ToArray();
  Post(new {type="docReview",revision=++docReviewRevision,phase,available=DocReviewVisible()&&!docReviewRunning&&!docReviewPicking&&!DocReviewCompeting(),documents=data,text,
    answer=evidence==null?null:evidence.Text,sources});
 }
 void ClearDocumentReview(bool closing=false){
  if(docReview==null)return;
  if(closing){docReview.Dispose();return;}
  docReviewEpoch++;docReview.Clear();DocReviewMessage("cancelled","Review cleared.");
 }
 Task<bool> DocumentReviewDispatch(Dictionary<string,object> m){
  var type=Field(m,"type");
  if(type=="docReviewState"){DocReviewMessage(docReviewPhase,docReviewText);return Task.FromResult(true);}
  if(type=="docReviewClear"){ClearDocumentReview();return Task.FromResult(true);}
  if(type=="docReviewRemove"){
   if(docReview!=null&&DocReviewVisible()&&!docReviewPicking&&!docReviewRunning&&docReview.Remove(Field(m,"id")))
    DocReviewMessage("ready","Document removed.");
   return Task.FromResult(true);
  }
  if(type!="docReviewChoose"&&type!="docReviewRun")return Task.FromResult(false);
  if(!DocReviewVisible()||DocReviewCompeting()||docReviewPicking||docReviewRunning){
   DocReviewMessage("blocked","Finish the current task and restore the app before using Document Review.");return Task.FromResult(true);
  }
  if(type=="docReviewChoose"){
   docReviewPicking=true;chatBigPicking=true;
   DocReviewMessage("choosing","Choose a file using the Windows picker.");
   var revision=docReviewEpoch;
   try{BeginInvoke(new Action(()=>ChooseDocumentReview(revision)));}
   catch(InvalidOperationException){docReviewPicking=false;chatBigPicking=false;DocReviewMessage("error","The file chooser could not open.");}
   return Task.FromResult(true);
  }
  return RunDocumentReview();
 }
 void ChooseDocumentReview(long revision){
  string id=null;string error=null;
  try{
   if(DocReviewVisible()&&docReviewEpoch==revision)
    id=DocReviewController().ChooseNative(this,()=>DocReviewVisible()&&docReviewEpoch==revision&&!busy&&!voiceActive&&!partnerLive&&!closingWorkflows);
  }catch(Exception){error="The document could not be approved and opened as bounded local text.";}
  finally{docReviewPicking=false;chatBigPicking=false;}
  if(DocReviewVisible()&&docReviewEpoch==revision)
   DocReviewMessage(error!=null?"error":id==null?"cancelled":"ready",error??(id==null?"No new document was read.":"Document approved for this review."));
 }
 async Task<bool> RunDocumentReview(){
  var controller=DocReviewController();
  if(controller.Documents().Length==0){DocReviewMessage("blocked","Approve at least one local text file first.");return true;}
  docReviewRunning=true;State(true);
  DocReviewMessage("reviewing","Reviewing approved excerpts with the local model.");
  LocalReviewController.Result result=null;string phase="error",text="The local model did not return a verifiable cited review. Check the selected local model or try a shorter file.";
  try{result=await controller.Review();phase="done";text="Review complete. References point to the supplied excerpts, not proof of the model’s claims.";}
  catch(OperationCanceledException){phase="cancelled";text="Review cancelled.";}
  catch(Exception){}
  finally{docReviewRunning=false;if(!closingWorkflows&&!IsDisposed){State(false);DrainStudio();}}
  if(DocReviewVisible())DocReviewMessage(phase,text,result);
  return true;
 }
}
