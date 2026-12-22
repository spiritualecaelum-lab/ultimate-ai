using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 bool codeFilePicking;
 CancellationTokenSource codeFileReview;
 bool CodeFileDispatch(Dictionary<string,object> msg){
  switch(Field(msg,"type")){
   case "codeFileCancel":
    if(codeFileReview!=null){codeFileReview.Cancel();CodeFileState("reviewing","Stopping the review…");}
    return true;
   case "codeFileChoose":
    ScheduleCodeFile();
    return true;
   default:return false;
  }
 }
 void CodeFileState(string phase,string text,string result=null){
  Post(new {type="codeFileState",phase=phase,text=text,result=result});
 }
 void ScheduleCodeFile(){
  if(codeFilePicking||codeFileReview!=null)return;
  if(busy||trayHidden||chatBigPicking||closingWorkflows||studioDraining){
   CodeFileState("blocked","Finish the current task before uploading a code file.");return;
  }
  codeFilePicking=true;
  try{
   CodeFileState("choosing","Opening the Windows file chooser…");
   // Return from WebMessageReceived before entering the native modal loop.
   BeginInvoke(new Action(async()=>await PickAndReviewCodeFile()));
  }catch(InvalidOperationException){
   codeFilePicking=false;CodeFileState("error","The file chooser could not open. Try again.");
  }
 }
 async Task PickAndReviewCodeFile(){
  string path;CancellationTokenSource current=null;
  try{
   if(IsDisposed||Disposing||closingWorkflows)return;
   using(var picker=new OpenFileDialog{Title="Upload a code file for private local review",Filter=CodeFileReview.Filter,RestoreDirectory=true,
      CheckFileExists=true,CheckPathExists=true,Multiselect=false}){
    if(picker.ShowDialog(this)!=DialogResult.OK){CodeFileState("cancelled","No file selected.");return;}
    path=picker.FileName;
   }
   if(busy||studioDraining||closingWorkflows){CodeFileState("blocked","Wait for the current task to finish, then choose the file again.");return;}
   bool excerpted;
   var source=CodeFileReview.ReadSource(path,out excerpted);
   current=new CancellationTokenSource();codeFileReview=current;generation=current;
   State(true);
   CodeFileState("reviewing",excerpted?"Reviewing the first 4,800 characters locally…":"Reviewing the code locally…");
   var answer=await model.Ask(new[]{ChatProgram.Msg("user",source)},current.Token,null,CodeFileReview.Instructions);
   CodeFileState("done",excerpted?"Local review complete (excerpt only).":"Local review complete.",CodeFileReview.Present(answer));
  }catch(CodeFileReview.Rejected e){CodeFileState("error",e.Message);}
  catch(OperationCanceledException){CodeFileState("cancelled","Review stopped.");}
  catch(UnauthorizedAccessException){CodeFileState("error","The selected file could not be opened.");}
  catch(IOException){CodeFileState("error",current==null?"The selected file could not be read as a regular local file.":"The local model did not finish reviewing the file. Try again.");}
  catch(Exception){CodeFileState("error","The local review did not finish. Check the selected model and try again.");}
  finally{
   codeFilePicking=false;
   if(current!=null){codeFileReview=null;generation=null;current.Dispose();if(!IsDisposed&&!closingWorkflows)State(false);}
  }
 }
}
