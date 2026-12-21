(() => {
 "use strict";
 const get = id=>document.getElementById(id);
 const bridge=window.chrome?.webview;
 const send=(type,fields={})=>bridge?.postMessage({type,...fields});
 const status=get("models-status"), install=get("models-import-sd15");
 if(!status||!install||!bridge)return;
 document.querySelectorAll('[data-view="settings"]').forEach(button=>button.addEventListener("click",()=>send("modelsStatusRequest")));
 install.addEventListener("click",()=>send("modelsImport",{slot:"sd15"}));
 get("models-open-folder").addEventListener("click",()=>send("modelsOpenFolder"));
 get("models-use-checkpoint").addEventListener("click",()=>send("modelsSelectCheckpoint"));
 bridge.addEventListener("message",({data})=>{
  if(data?.type!=="modelsStatus")return;
  install.disabled=data.busy===true||data.sd15===true;
  get("models-open-folder").disabled=data.busy===true;
  get("models-use-checkpoint").disabled=data.busy===true;
  get("models-sd15-state").textContent=data.sd15===true?"Installed":"Not installed";
  status.textContent=typeof data.text==="string"?data.text:"";
 });
})();
