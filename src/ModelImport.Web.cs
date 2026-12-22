using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 bool modelsImportBusy;
 void ModelsStatus(string text) {
  Post(new {type="modelsStatus",busy=modelsImportBusy,sd15=ModelImport.IsSd15Installed(imageRuntime),text=text??""});
 }
 async Task<bool> ModelsDispatch(Dictionary<string,object> msg) {
  if(ModelChecksumDispatch(msg))return true;
  switch(Field(msg,"type")){
   case "modelsStatusRequest":ModelsStatus("");return true;
   case "modelReadinessRequest":await SendModelReadiness();return true;
   case "modelsOpenFolder":
    if(modelsImportBusy)return true;
    try{
     var folder=ModelImport.EnsureModelsFolder(imageRuntime);
     using(var open=Process.Start(new ProcessStartInfo(folder){UseShellExecute=true,ErrorDialog=false})){ }
    }catch(Exception){ModelsStatus("The local image-model folder could not be opened.");}
    return true;
   case "modelsSelectCheckpoint":
    if(modelsImportBusy||imageJob!=null||studioDraining)return true;
    ChooseCheckpoint();
    return true;
   case "modelsImport":
    if(!String.Equals(Field(msg,"slot"),"sd15",StringComparison.Ordinal)||modelsImportBusy)return true;
    if(imageJob!=null||studioDraining){ModelsStatus("Finish the current Studio job before installing a model.");return true;}
    if(ModelImport.IsSd15Installed(imageRuntime)){ModelsStatus("Stable Diffusion 1.5 is already installed. No files were replaced.");return true;}
    modelsImportBusy=true;
    string status="";
    try {
     ModelsStatus("Choose a trusted local SD 1.5 checkpoint.");
     using(var choose=new OpenFileDialog{
      Title="Install Stable Diffusion 1.5 from your computer",Filter="Stable Diffusion safetensors (*.safetensors)|*.safetensors",
      CheckFileExists=true,CheckPathExists=true,Multiselect=false,RestoreDirectory=true,DereferenceLinks=false,ValidateNames=true
     }){
      if(choose.ShowDialog(this)!=DialogResult.OK){status="No model installed.";return true;}
      string chosen=choose.FileName;ModelsStatus("Checking and copying the model on this computer...");
      await Task.Run(()=>ModelImport.InstallSd15(chosen,imageRuntime));
      status="Stable Diffusion 1.5 installed. Select it in Image Studio.";
     }
    }catch(InvalidDataException ex){status=ex.Message;}
    catch(IOException){status="The model could not be copied. Check that the selected file is local, the folder is writable, there is free disk space, and the slot is empty.";}
    catch(UnauthorizedAccessException){status="Access was denied. No model was installed.";}
    catch(Exception){status="The model could not be installed.";}
    finally{modelsImportBusy=false;if(!IsDisposed&&!closingWorkflows){ModelsStatus(status);ImageModels();}}
    return true;
   default:return false;
  }
 }
}
