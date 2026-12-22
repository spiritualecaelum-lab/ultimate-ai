"use strict";
(() => {
 const chooser=document.getElementById("code-file-choose"), stop=document.getElementById("code-file-stop");
 const status=document.getElementById("code-file-status"), result=document.getElementById("code-file-result");
 let phase="ready";
 function locks(){
  chooser.disabled=!bridge||busy||phase==="choosing"||phase==="reviewing";
  stop.hidden=phase!=="reviewing";
 }
 if(!bridge){status.textContent="Open Ultimate AI on Windows to review a local file.";locks();return;}
 chooser.addEventListener("click",()=>{
  if(chooser.disabled)return;
  phase="choosing";status.textContent="Opening the Windows file chooser…";locks();post("codeFileChoose");
 });
 stop.addEventListener("click",()=>{if(phase==="reviewing")post("codeFileCancel");});
 bridge.addEventListener("message",e=>{
  const d=e.data;if(!d||typeof d!=="object")return;
  if(d.type==="busy"){locks();return;}
  if(d.type!=="codeFileState")return;
  phase=String(d.phase||"ready");status.textContent=String(d.text||"");
  if(phase==="reviewing"){result.textContent="";result.hidden=true;}
  if(phase==="done"){
   result.textContent=typeof d.result==="string"?d.result:"";
   result.hidden=!result.textContent;
  }
  locks();
 });
 locks();
})();