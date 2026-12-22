"use strict";
(() => {
 const panel=document.getElementById("voice"), bridge=window.chrome?.webview;
 if(!panel)return;
 const engine=panel.querySelector("#voice-engine-state"), privacy=panel.querySelector("#voice-privacy-state");
 const check=panel.querySelector("#voice-check"), start=panel.querySelector("#voice-start");
 let pending=null, timeout=0, listening=false, state="unchecked", wasOpen=false;
 const labels={unchecked:"Speech engine not checked",checking:"Checking Windows speech support…",ready:"English (US) recognizer available. It loads only when dictation starts.",missing:"English (US) recognizer not found. Typing still works.",busy:"Another local operation is active. Check again when it finishes.",unknown:"Windows speech support could not be verified.",disconnected:"Local app connection unavailable."};
 const explain=()=>{engine.textContent=labels[state];check.disabled=state==="checking"||!bridge;start.disabled=!bridge||(!listening&&state!=="ready");start.textContent=listening?"Stop dictation":"Start dictation";};
 const stopWaiting=()=>{clearTimeout(timeout);timeout=0;pending=null;};
 const open=()=>!panel.hidden&&!document.hidden;
 const refresh=()=>{
  stopWaiting();
  if(!open())return;
  if(!bridge){state="disconnected";explain();return;}
  const bytes=new Uint8Array(8);window.crypto.getRandomValues(bytes);
  const request=Array.from(bytes,b=>b.toString(16).padStart(2,"0")).join("");
  state="checking";pending=request;explain();
  bridge.postMessage({type:"voiceReadinessRequest",request});
  timeout=setTimeout(()=>{if(pending!==request||!open())return;stopWaiting();state="unknown";explain();},2600);
 };
 const viewChanged=()=>{
  const now=open();if(now===wasOpen)return;wasOpen=now;
  if(now)refresh();else{stopWaiting();state="unchecked";explain();}
 };
 new MutationObserver(viewChanged).observe(panel,{attributes:true,attributeFilter:["hidden"]});
 document.addEventListener("visibilitychange",viewChanged);
 check.addEventListener("click",refresh);
 start.addEventListener("click",()=>{if(open()&&!start.disabled)bridge.postMessage({type:"voice"});});
 if(bridge)bridge.addEventListener("message",e=>{
  const d=e.data;if(!d||typeof d!=="object")return;
  if(d.type==="voiceStatus"&&typeof d.active==="boolean"){
   listening=d.active;privacy.textContent=listening?"Windows reports dictation is listening.":"The readiness check does not use a microphone.";explain();
  }
  if(d.type==="voiceReadiness"&&open()&&pending!==null&&d.request===pending&&
    ["ready","missing","busy","unknown"].includes(d.state)){
   stopWaiting();state=d.state;explain();
  }
 });
 explain();viewChanged();
})();
