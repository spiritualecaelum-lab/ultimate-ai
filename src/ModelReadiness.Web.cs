using System;
using System.IO;
using System.Threading.Tasks;

internal sealed partial class ReferenceWindow {
 bool modelReadinessBusy;
 async Task SendModelReadiness(){
  if(modelReadinessBusy||IsDisposed||closingWorkflows)return;
  modelReadinessBusy=true;
  try {
   // A selected custom file is native state only. The IPC request cannot supply a path.
   string selected=selectedCheckpoint;
   var items=await Task.Run(()=>ModelReadiness.Inventory(imageRuntime,Path.Combine(ChatProgram.Root,"AI"),ChatProgram.Home,
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\powershell.exe"),selected,ModelReadiness.ProbeLocal));
   if(!IsDisposed&&!closingWorkflows)Post(new {type="modelReadiness",items});
  }finally{modelReadinessBusy=false;}
 }
}
