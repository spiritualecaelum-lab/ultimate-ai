"use strict";
const $=id=>document.getElementById(id);
const bridge=window.chrome&&window.chrome.webview;
const post=(type,data={})=>bridge&&bridge.postMessage({type,...data});
const views={chat:"Conversation",image:"Image Studio",video:"Video Studio",code:"Code Assistant",partner:"Ultimate AI Partner",docs:"Document Hub",prompts:"Prompt Library",voice:"Voice Mode",settings:"Settings"};
let last="", streaming=null, busy=false, activeView="chat", fullscreen=false;
const workspaces={
 chat:["CREATE","Draft, reason, and explore with a local text model."],
 image:["CREATE","Generate or edit a still, then inspect the result in your gallery."],
 video:["CREATE","Generate a short clip while keeping image and video jobs in one queue."],
 code:["WORK","Review and explain code without executing it."],
 partner:["WORK","Ask about the screen or start an approved action when you need one."],
 docs:["WORK","Review an approved selection of local text files."],
 prompts:["WORK","Find and reuse prompts you saved on this computer."],
 voice:["WORK","Check offline speech support before starting dictation."],
 settings:["MANAGE","Check model files, controls, and local setup."]
};
function view(name){
 if(!Object.hasOwn(views,name))return;
 activeView=name;document.body.dataset.workspace=name;
 Object.keys(views).forEach(k=>$(k).hidden=k!==name);
 $("view-title").textContent=views[name];
 $("workbench-path").textContent="LOCAL WORKBENCH / "+workspaces[name][0];
 $("workbench-deck").textContent=workspaces[name][1];
 document.querySelectorAll(".nav-btn[data-view]").forEach(b=>{
  const on=b.dataset.view===name;b.classList.toggle("active",on);
  if(on)b.setAttribute("aria-current","page");else b.removeAttribute("aria-current");
 });
}
function status(text){$("status").lastElementChild.textContent=String(text||"");}
function displayModel(key){let q=key==="qwen";$("model").value=q?"qwen":"dolphin";$("compose").placeholder="Message the selected local model...";status((q?"Qwen4 Desktop":"Dolphin Gaming")+" selected. Offline mode. Loads when you send a message.");}
function scrollLog(){$("chat-scroll").scrollTop=$("chat-scroll").scrollHeight;}
function message(role,text){if(!["assistant","user","system"].includes(role))return null;const el=document.createElement("article");el.className="card message "+role;const label=document.createElement("div");label.className="eyebrow";label.textContent=role==="assistant"?"ULTIMATE AI":role==="user"?"YOU":"STATUS";const body=document.createElement("div");body.textContent=text;el.append(label,body);$("messages").append(el);scrollLog();return body;}
function setCopy(){ $("copy").setAttribute("aria-disabled",String(!last)); }
function imagePreset(prompt){view("image");$("image-prompt").value=prompt;$("image-prompt").focus();}
document.querySelectorAll("[data-view]").forEach(b=>b.addEventListener("click",()=>{
 view(b.dataset.view);
 if(b.classList.contains("workbench-tile"))$("view-title").focus();
 if(b.id==="workbench-queue"){
  const title=document.querySelector("#image-form .studio-tools h4");
  if(title){title.tabIndex=-1;title.focus();}else $("view-title").focus();
 }
}));
document.querySelectorAll("[data-window]").forEach(b=>b.addEventListener("click",()=>post("window",{action:b.dataset.window})));
const dragRegion=$("drag");let pendingDrag=null;
dragRegion.addEventListener("pointerdown",e=>{if(e.button===0)pendingDrag={x:e.screenX,y:e.screenY};});
dragRegion.addEventListener("pointermove",e=>{
  if(!pendingDrag||e.buttons!==1){pendingDrag=null;return;}
  if(Math.abs(e.screenX-pendingDrag.x)+Math.abs(e.screenY-pendingDrag.y)<5)return;
  pendingDrag=null;post("window",{action:"drag"});
});
for(const event of ["pointerup","pointercancel","pointerleave"])dragRegion.addEventListener(event,()=>{pendingDrag=null;});
 $("drag").addEventListener("dblclick",()=>post("window",{action:"maximize"}));
$("new").addEventListener("click",()=>{if(busy)return;post("new");$("messages").replaceChildren();streaming=null;last="";setCopy();$("compose").value="";view("chat");$("compose").focus();});
$("model").addEventListener("change",()=>{const key=$("model").value;displayModel(key);post("model",{key});});
$("copy").addEventListener("click",()=>{if(last)post("clipboard",{text:last});});
let chatStopId=null;
$("stop").addEventListener("click",()=>{if(chatStopId)post("chatStop",{id:chatStopId});});
$("chat-form").addEventListener("submit",e=>{e.preventDefault();const text=$("compose").value.trim();if(!text||busy||!bridge)return;post("request",{text});$("compose").value="";});
$("compose").addEventListener("keydown",e=>{if(e.key==="Enter"&&!e.shiftKey&&!e.isComposing){e.preventDefault();$("chat-form").requestSubmit();}});
$("attach").addEventListener("click",()=>post("document"));
$("document").addEventListener("click",()=>{if(bridge)post("documentHubChoose");});
["voice-compose","settings-voice"].forEach(id=>$(id).addEventListener("click",()=>{view("chat");post("voice");}));
["folder","settings-folder"].forEach(id=>$(id).addEventListener("click",()=>post("folder")));
$("settings-video-folder").addEventListener("click",()=>post("videoFolder"));
$("toggle-fullscreen").addEventListener("click",()=>post("window",{action:"fullscreen"}));
window.addEventListener("keydown",e=>{
  if(e.key==="F11"&&!e.repeat){e.preventDefault();post("window",{action:"fullscreen"});}
  else if(e.key==="Escape"&&fullscreen){e.preventDefault();post("window",{action:"exitFullscreen"});}
});
let activeImageModel="";
$("image-model").addEventListener("change",()=>post("imageModel",{key:$("image-model").value}));
$("checkpoint").addEventListener("click",()=>post("checkpoint"));
$("cancel").addEventListener("click",()=>post("cancelImage"));
document.querySelectorAll("[data-preset]").forEach(b=>b.addEventListener("click",()=>imagePreset(b.dataset.preset)));
document.querySelectorAll("[data-draft]").forEach(b=>b.addEventListener("click",()=>{view("chat");$("compose").value=b.dataset.draft;$("compose").focus();}));
if(bridge)bridge.addEventListener("message",e=>{const d=e.data;if(!d||typeof d!=="object")return;const str=typeof d.text==="string"?d.text:"";switch(d.type){
case "message":if(d.role==="assistant"&&!str&&!streaming){streaming=message("assistant","");break;}if(d.role==="assistant"&&streaming){if(str)streaming.textContent=str;last=streaming.textContent;streaming=null;setCopy();scrollLog();}else{message(d.role,str);if(d.role==="assistant"){last=str;setCopy();}}break;
case "delta":if(!streaming)streaming=message("assistant","");streaming.textContent+=str;last=streaming.textContent;setCopy();scrollLog();break;
case "busy":busy=Boolean(d.active);$("send").disabled=busy;$("new").disabled=busy;$("model").disabled=busy;for(const id of ["attach","document","voice-compose","settings-voice"]){const c=$(id);if(c){c.disabled=busy;if(busy)c.setAttribute("data-busy-reason","Wait for the current text request to finish.");else c.removeAttribute("data-busy-reason");}}if(!busy){streaming=null;}break;
case "chatStopState":chatStopId=d.canStop===true&&typeof d.id==="string"&&d.id.length>0?d.id:null;$("stop").disabled=!chatStopId;break;
case "status":status(str);break;
case "studioState":{
 const q=$("workbench-queue"), count=Array.isArray(d.queue)?Math.min(d.queue.length,99):0;
 const name=d.blocked===true?"Queue blocked":d.paused===true?(count?"Paused · "+count+" waiting":"Queue paused"):d.active?(count?"Rendering · "+count+" waiting":"Rendering"):
  count===0?"Render queue":count===1?"1 waiting":count+" waiting";
 q.querySelector("span").textContent=name;
 q.dataset.state=d.blocked===true?"blocked":d.paused===true?"paused":d.active?"running":"idle";
 q.setAttribute("aria-label",name+". Open shared render queue.");
 break;
}
case "imageStatus":$("image-status").textContent=str;break;
case "imageModels":{
 const select=$("image-model"),custom=$("custom-model");
 select.querySelector('option[value="zimage"]').disabled=!d.hasZImage; select.querySelector('option[value="sd15"]').disabled=!d.hasSd15;
 custom.hidden=d.key!=="custom"; custom.textContent=d.checkpoint||"Custom checkpoint";
 select.value=d.key;

 const z=d.key==="zimage";
 if(d.key!==activeImageModel){$("steps").value=z?"9":"20";activeImageModel=d.key;}
 $("negative").disabled=z;$("negative").placeholder=z?"Not supported by the selected model":"Optional: what to avoid";
 break;
}
case "fullscreen":fullscreen=Boolean(d.active);document.documentElement.classList.toggle("fullscreen",fullscreen);$("toggle-fullscreen").setAttribute("aria-pressed",String(fullscreen));$("toggle-fullscreen").textContent=fullscreen?"Exit fullscreen (Esc)":"Fullscreen (F11)";break;
case "model":displayModel(d.key);break;
case "buildVersion":{
 const badge=$("build-version"), version=d.version;
 if(!badge)break;
 // Accept only the public display form. Versions are assigned by the build, never by the WebView.
 const valid=typeof version==="string"&&version.length<=24&&/^(?:0|[1-9]\d{0,3})(?:\.(?:0|[1-9]\d{0,3})){2}(?:-(?:alpha|beta|rc)\.(?:0|[1-9]\d{0,3}))?$/.test(version)&&!/[\r\n]/.test(version);
 badge.textContent=valid?"Version "+version:"";
 badge.hidden=!valid;
 break;
}
case "dictation":view("chat");if(str){$("compose").value=($("compose").value+( $("compose").value?" ":"")+str).slice(0,3500);$("compose").focus();}break;
case "voiceStatus":status(str);$("voice-compose").classList.toggle("listening",Boolean(d.active));break;
}});
post("ready");
requestAnimationFrame(() => requestAnimationFrame(() => post("visualReady")));
