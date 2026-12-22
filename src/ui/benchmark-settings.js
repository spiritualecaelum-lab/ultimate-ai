"use strict";
(() => {
 const panel=document.getElementById("settings"),status=document.getElementById("benchmark-settings-status");
 const controls=document.getElementById("benchmark-settings-controls"),run=document.getElementById("benchmark-settings-run");
 const stop=document.getElementById("benchmark-settings-stop"),rows=document.getElementById("benchmark-settings-results");
 const channel=window.chrome?.webview;
 if(!channel||!panel||!status||!controls||!run||!stop||!rows)return;
 let active=null, ready=false, running=false, used=false, retryNotice=null;
 const notReady="Compare is not enabled in this build. It requires a model pair and CPU runtime verified for this release.";
 const visible=()=>!panel.hidden&&!document.hidden;
 const send=type=>{if(active)channel.postMessage({type,request:active});};
 const update=()=>{
  controls.hidden=!ready;run.disabled=!ready||running||used;stop.disabled=!ready||!running;
 };
 const clear=()=>{
  active=null;ready=false;running=false;used=false;retryNotice=null;status.textContent=notReady;
  rows.replaceChildren();rows.hidden=true;update();
 };
 const refresh=()=>{
  if(!visible()){send("benchmarkViewLeave");clear();return;}
  if(active)return;
  active=Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,"0")).join("");
  send("benchmarkViewStatus");
 };
 run.addEventListener("click",()=>{
  if(!visible()||!active||!ready||used||running)return;
  used=true;running=true;retryNotice=null;status.textContent="Confirm the files in the native Windows dialogs.";update();send("benchmarkViewRun");
 });
 stop.addEventListener("click",()=>{
  if(!visible()||!active||!running)return;
  stop.disabled=true;status.textContent="Stopping the benchmark and checking worker exit.";send("benchmarkViewStop");
 });
 const phases=["ACold","AWarm","BCold","BWarm"];
 const labels=["Model A, first request","Model A, reused process","Model B, first request","Model B, reused process"];
 const safe=(n,cap)=>typeof n==="number"&&Number.isFinite(n)&&n>=0&&n<=cap?n:null;
 const display=(v,suffix="")=>v==null?"not verified":String(Math.round(v*100)/100)+suffix;
 const draw=d=>{
  if(d.runtime!=="b13559"||!Array.isArray(d.rows)||d.rows.length!==4||!d.rows.every((r,i)=>r?.phase===phases[i]))return false;
  rows.replaceChildren();
  d.rows.forEach((value,i)=>{
   const item=document.createElement("li"), rate=safe(value.rate,100000),individual=safe(value.individual,100000);
   const input=Number.isInteger(value.input)?safe(value.input,128):null;
   const output=Number.isInteger(value.output)?safe(value.output,16):null;
   item.textContent=labels[i]+": input "+display(input)+" tokens, generated "+display(output)+" tokens. "+
    "Comparable rate: "+display(rate," tokens/s")+"; individual rate: "+display(individual," tokens/s")+".";
   rows.appendChild(item);
  });
  rows.hidden=false;return true;
 };
 channel.addEventListener("message",e=>{
  const d=e.data;
  if(!active||!visible()||!d||d.request!==active)return;
  if(d.type==="benchmarkViewStatus"){
   if(d.state!=="ready"&&d.state!=="noVerifiedPair")return;
   ready=d.state==="ready";
   status.textContent=ready?(retryNotice||"This build supports one tested model pair. Choose the exact files and approve them to verify availability and run."):notReady;update();return;
  }
  if(d.type!=="benchmarkViewResult"||!running)return;
  running=false;
  const messages={Denied:"No benchmark ran. File access was not approved.",Busy:"The benchmark could not claim the shared queue.",
   Ineligible:"These files do not match the model pair supported by this benchmark. They may still work in another workspace.",Revoked:"Benchmark stopped; no results were kept.",
   Failed:"Benchmark did not return a verified result.",Quarantined:"Worker exit could not be verified. No result or restart is allowed."};
  status.textContent=d.state==="Verified"&&draw(d)?"Verified sequence finished using local CPU runtime b13559.":
   Object.hasOwn(messages,d.state)?messages[d.state]:"No verified benchmark report is available.";
  if(d.state==="Denied"||d.state==="Busy"||d.state==="Ineligible"){retryNotice=status.textContent;send("benchmarkViewLeave");active=null;ready=false;used=false;refresh();}
  update();
 });
 new MutationObserver(refresh).observe(panel,{attributes:true,attributeFilter:["hidden"]});
 document.addEventListener("visibilitychange",refresh);
 window.addEventListener("pagehide",()=>{send("benchmarkViewLeave");clear();});
 clear();refresh();
})();
