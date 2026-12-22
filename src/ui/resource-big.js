(()=>{
 const root=document.querySelector('#settings .workspace-card');
 const box=document.createElement('section');box.className='resource-big';
 box.innerHTML='<h3>Performance</h3><p>Models load on demand. Text models unload after 90 seconds idle, or 20 seconds in Gaming mode.</p><div class="resource-cards"><div><strong>GPU memory</strong><output id="wf-gpu">-</output></div><div><strong>System RAM</strong><output id="wf-ram">-</output></div></div><p id="wf-active" aria-live="polite"></p><label><input id="wf-gaming" type="checkbox"> Gaming mode</label><p class="resource-hint">Limits local text and new image jobs to two CPU threads, caps the image-engine budget at 6 GiB and disables new video jobs. It does not cap other apps.</p><div class="tool-buttons"><button type="button" class="secondary" id="wf-free">Free GPU</button><button type="button" class="secondary" id="wf-resume" disabled>Resume Studio queue</button><button type="button" class="secondary" id="wf-clear" disabled>Clear waiting jobs&hellip;</button><button type="button" class="secondary" id="wf-refresh">Refresh usage</button></div><p class="resource-hint">Free GPU stops the active image, edit, preview or video render and pauses the Studio queue. Waiting jobs stay in order. Clear waiting jobs asks for confirmation. Chat, code review, Partner and other apps are left alone.</p><p id="wf-queue" aria-live="polite"></p><p id="wf-state" role="status"></p>';
 root.after(box);
 const game=document.querySelector('#wf-gaming'),state=document.querySelector('#wf-state');
 game.addEventListener('change',()=>post('workflowGaming',{enabled:game.checked}));
 document.querySelector('#wf-free').addEventListener('click',()=>post('workflowFreeGpu'));
 const resume=document.querySelector('#wf-resume'),clear=document.querySelector('#wf-clear');
 resume.addEventListener('click',()=>post('workflowResumeStudio'));
 clear.addEventListener('click',()=>post('workflowClearWaiting'));
 const refresh=()=>post('workflowUsage');
 document.querySelector('#wf-refresh').addEventListener('click',refresh);
 document.querySelector('[data-view="settings"]').addEventListener('click',refresh);
 setInterval(()=>{if(!document.hidden&&!document.querySelector('#settings').hidden)refresh();},6000);
 bridge?.addEventListener('message',e=>{
  const d=e.data||{};
  if(d.type==='workflowPrefs')game.checked=!!d.gaming;
  if(d.type==='workflowResourceStatus')state.textContent=d.text;
  if(d.type==='studioState'){
   const count=Array.isArray(d.queue)?d.queue.length:0;
   resume.disabled=d.paused!==true||d.blocked===true||!!d.active;
   clear.disabled=d.paused!==true||count===0;
   document.querySelector('#wf-queue').textContent=(d.blocked?(d.blockedReason||'Previous worker exit was not confirmed.')+' ':d.paused?'Studio queue paused. ':!d.active&&count>0?'Waiting for local compute. ':'')+count+' waiting.'+(d.lastFailure&&!d.blocked?' Last render failure: '+d.lastFailure:'');
  }
  if(d.type==='workflowUsage'){
   document.querySelector('#wf-gpu').textContent=d.gpu;
   document.querySelector('#wf-ram').textContent=d.ram;
   document.querySelector('#wf-active').textContent=(d.rendering?'Studio render active':'Studio render idle')+' | '+(d.chat?'Chat reply in progress':'No chat reply running');
  }
 });
})();
/* Private, snapshot-scoped Document Hub. No file or prompt data is sent from the WebView. */
(() => {
  const b=id=>document.getElementById(id);
  const review=b("doc-review-title"), hub=b("docs");
  const channel=window.chrome?.webview;
  if(!review||!hub||!channel)return;
  const tell=(type,data={})=>channel.postMessage({type,...data});
  const phaseNames={
    idle:"Choose up to three plain-text files.",
    choosing:"Waiting for file selection and approval.",
    ready:"Files approved. Select Review files to start.",
    reviewing:"Reviewing the approved text.",
    done:"Review complete. Verified source lines are listed when available.",
    cancelled:"Review cancelled.",
    error:"The review did not finish.",
    blocked:"Temporary document review is unavailable."
  };
  const docId=/^D[1-9][0-9]{0,3}$/;
  const sourceId=/^(D[1-9][0-9]{0,3}):L([1-9][0-9]{0,5})$/;
  const clean=(v,n)=>typeof v==="string"?v.trim().slice(0,n):"";
  const isPendingPhase=p=>p==="choosing"||p==="reviewing";
  let revision=-1, awaitingReset=false, commandPending=false, tabWasVisible=!hub.hidden, sourceKey="", approvedForRun=null;
  let model={phase:"idle",available:false,documents:[],text:"Checking whether document review is available."};
  function caption(id){
    const value=sourceId.exec(id);
    return value?value[1]+" · line "+value[2]:"";
  }
  function selectSource(key){
    const row=(model.sources||[]).find(x=>x.id===key);
    sourceKey=row?.id||"";
    for(const button of b("doc-review-source-list").children)button.setAttribute("aria-pressed",String(button.dataset.source===sourceKey));
    const box=b("doc-review-source-detail");
    box.hidden=!row;
    b("doc-review-source-heading").textContent=row?row.label+" · "+caption(row.id)+(row.partialLine?" · partial line":""):"";
    b("doc-review-source-text").textContent=row?.excerpt||"";
  }
  function render(){
    const busy=commandPending||isPendingPhase(model.phase)||awaitingReset;
    const files=b("doc-review-files");
    const focusID=files.contains(document.activeElement)?document.activeElement.dataset.remove:"";
    files.replaceChildren();
    for(const doc of model.documents){
      const li=document.createElement("li"), label=document.createElement("span"), remove=document.createElement("button");
      label.textContent=doc.label+" · "+doc.id;
      remove.type="button";remove.className="secondary";remove.textContent="Remove";remove.disabled=busy||!model.available;
      remove.dataset.remove=doc.id;remove.setAttribute("aria-label","Remove "+doc.label);
      remove.addEventListener("click",()=>{
        if(remove.disabled||!model.documents.some(x=>x.id===doc.id))return;
        commandPending=true;
        model={...model,answer:"",sources:[],text:"Removing approved file…"};sourceKey="";
        render();tell("docReviewRemove",{id:doc.id});
      });
      li.append(label,remove);files.append(li);
    }
    b("doc-review-count").textContent=model.documents.length+" / 3";
    const discard=b("doc-review-clear");
    discard.textContent=(model.phase==="reviewing"||(commandPending&&approvedForRun))?"Cancel and discard":"Clear review";
    const refresh=b("doc-review-refresh");
    refresh.hidden=busy||model.available||!!model.answer;
    refresh.disabled=refresh.hidden;
    b("doc-review-empty").hidden=model.documents.length>0;
    b("doc-review-add").disabled=busy||!model.available||model.documents.length>=3;
    b("doc-review-run").disabled=busy||!model.available||!model.documents.length;
    b("doc-review-clear").disabled=awaitingReset||(!model.documents.length&&!model.answer&&!isPendingPhase(model.phase)&&!commandPending);
    const status=b("doc-review-status");
    status.textContent=model.text||phaseNames[model.phase];
    b("doc-review-no-citations").hidden=!model.answer||!!model.sources?.length;
    b("doc-review-output").hidden=!model.answer;
    b("doc-review-answer").textContent=model.answer||"";
    b("doc-review-citations").hidden=!model.sources?.length;
    const sourceList=b("doc-review-source-list");
    sourceList.replaceChildren();
    for(const row of model.sources||[]){
      const button=document.createElement("button");
      button.type="button";button.className="secondary";button.dataset.source=row.id;
      const file=document.createElement("strong"), line=document.createElement("span");
      file.textContent=row.label;
      line.textContent=caption(row.id)+(row.partialLine?" · partial line":"");
      button.append(file,line);
      button.setAttribute("aria-label",row.label+", "+line.textContent);
      button.setAttribute("aria-controls","doc-review-source-detail");
      button.addEventListener("click",()=>selectSource(row.id));
      sourceList.append(button);
    }
    selectSource(sourceKey);
    if(focusID){
      const next=[...files.querySelectorAll("button")].find(x=>x.dataset.remove===focusID&&!x.disabled)||
        [b("doc-review-add"),b("doc-review-clear"),b("doc-review-run")].find(x=>!x.disabled);
      (next||status).focus({preventScroll:true});
    }
  }
  function renderFromAction(control){
    const hadFocus=document.activeElement===control;
    render();
    if(hadFocus&&(control.disabled||control.hidden))b("doc-review-status").focus({preventScroll:true});
  }
  function clear(){
    awaitingReset=true;commandPending=false;sourceKey="";approvedForRun=null;
    model={phase:"idle",available:false,documents:[],text:"Clearing this review."};
    renderFromAction(b("doc-review-clear"));tell("docReviewClear");
  }
  function choose(){
    if(b("doc-review-add").disabled)return;
    const hadAnswer=!!model.answer;
    commandPending=true;
    model={...model,text:"Opening the local file picker…"};
    if(hadAnswer){model.answer="";model.sources=[];sourceKey="";}
    renderFromAction(b("doc-review-add"));tell("docReviewChoose");
  }
  function run(){
    if(b("doc-review-run").disabled)return;
    commandPending=true;sourceKey="";approvedForRun=model.documents.slice();
    model={...model,answer:"",sources:[],text:"Starting local review…"};
    renderFromAction(b("doc-review-run"));tell("docReviewRun");
  }
  b("doc-review-add").onclick=choose;
  b("doc-review-run").onclick=run;
  b("doc-review-clear").onclick=clear;
  b("doc-review-refresh").onclick=()=>{
    if(b("doc-review-refresh").disabled||b("doc-review-refresh").hidden)return;
    commandPending=true;
    model={...model,text:"Checking whether document review is available."};
    renderFromAction(b("doc-review-refresh"));tell("docReviewState");
  };
  channel.addEventListener("message",e=>{
    const d=e.data;
    if(d?.type!=="docReview"||!Number.isSafeInteger(d.revision)||d.revision<0||d.revision<=revision||
      typeof d.available!=="boolean"||!Object.hasOwn(phaseNames,d.phase))return;
    revision=d.revision;
    const docRows=Array.isArray(d.documents)?d.documents:[];
    if(awaitingReset){
      // A late completed review is not an acknowledgement of Clear.
      if(docRows.length||d.answer||!["idle","cancelled","error","blocked"].includes(d.phase))return;
      awaitingReset=false;
    }
    if(hub.hidden)return;
    const documents=[], seenDocs=new Set();
    for(const row of docRows.slice(0,3)){
      const label=clean(row?.label,120);
      if(!docId.test(row?.id)||!label||/[/\\:\u0000-\u001f]/.test(label)||seenDocs.has(row.id))continue;
      documents.push({id:row.id,label});seenDocs.add(row.id);
    }
    const answer=d.phase==="done"&&approvedForRun?clean(d.answer,9000):"";
    const sources=[], seen=new Set();
    if(answer&&Array.isArray(d.sources)){
      for(const row of d.sources.slice(0,24)){
        const key=sourceId.exec(row?.id), doc=key&&approvedForRun.find(x=>x.id===key[1]), excerpt=clean(row?.excerpt,1000);
        if(!doc||doc.label!==clean(row.label,120)||!excerpt||seen.has(row.id))continue;
        sources.push({id:row.id,label:doc.label,excerpt,partialLine:row.partialLine===true});seen.add(row.id);
      }
    }
    commandPending=false;
    if(["done","cancelled","error","blocked"].includes(d.phase))approvedForRun=null;
    model={phase:d.phase,available:d.available,documents,text:clean(d.text,400),answer,sources};
    render();
  });
  const visibility=records=>{
    const visible=!hub.hidden;
    const transitionedAway=records.some(r=>r.oldValue===null)&&(tabWasVisible||records.length>1);
    const changed=visible!==tabWasVisible;
    tabWasVisible=visible;
    if(transitionedAway)clear();
    if(visible&&(changed||transitionedAway))tell("docReviewState");
  };
  new MutationObserver(visibility).observe(hub,{attributes:true,attributeOldValue:true,attributeFilter:["hidden"]});
  hub.dataset.docReviewReady="true";
  if(tabWasVisible)tell("docReviewState");
})();
