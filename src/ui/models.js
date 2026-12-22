
"use strict";
(() => {
  const b=id=>document.getElementById(id);
  const settings=b("settings"), bridge=window.chrome?.webview, title=b("local-models-title");
  if(!settings||!title||!b("models-install-sd15")||!bridge)return;
  const tell=(type,data={})=>bridge.postMessage({type,...data});
  const el=(tag,text="",className="")=>{const n=document.createElement(tag);if(text)n.textContent=text;if(className)n.className=className;return n;};
  const known={ready:"Files ready to try",missing:"Model files missing",needsRuntime:"Runtime missing",unsupported:"Unsupported here",unknown:"Not verified"};
  const families=["Chat","Image","Video"], basis={sd15:{name:"Stable Diffusion 1.5",native:"Stable Diffusion 1.5",steps:12},zimage:{name:"Z-Image-Turbo (built-in)",native:"Z-Image-Turbo",steps:9}};
  const sample="A small blue ceramic teacup on a light wood table, beside an orange, soft morning window light, simple still life.";
  const seed=42, idPattern=/^[a-f0-9]{32}$/i;
  const card=title.closest("article"), catalog=b("models-readiness"), entry=b("models-first-image"), run=b("model-test-run");
  const hint=b("models-first-image-hint"), status=b("model-test-status"), test=b("models-image-test"), plan=b("model-test-plan");
  const imports=b("models-install-sd15"), custom=b("models-checkpoint"), folder=b("models-folder"), guide=b("models-setup");
  const report=b("models-readiness-status"), filterGroup=el("div","","models-journey-filters");
  const search=el("input"), family=el("select"), availability=el("select"), sampleChoice=el("select");
  const metrics=el("p","","models-journey-count"), legend=el("p","File checks are not a hardware test. Only a completed test image confirms this recipe rendered.","models-journey-fit");
  let items=[],received=false,imageModel=null,queue=null,importing=false,importPending=false,customPending=false,sd15=false,busy=false;
  let latestHistory=[],latestGallery=[],attempt=null,recipe="",outputs=[],failure="",timer=0,localChoice="";
  const str=(s,max=250)=>typeof s==="string"?s.trim().slice(0,max):"";
  const safe=(s,max)=>{const v=str(s,max);return /(?:[a-z]:[\\/]|\\\\[^\\]|\/(?:home|Users|mnt|tmp)\b)/i.test(v)?"Details are available locally in the model folder.":v;};
  const size=n=>Number.isSafeInteger(n)&&n>0?(n>=1073741824?(n/1073741824).toFixed(1)+" GiB":Math.max(1,Math.round(n/1048576))+" MiB"):"Not measured";
  const modelState=id=>items.find(x=>x.id===id&&x.family==="Image")?.status;
  const validRecipe=id=>Object.hasOwn(basis,id)&&modelState(id)==="ready";
  const queued=()=>!!queue&&(!!queue.active||queue.waiting.length>0);
  const queueReason=()=>{
    if(!queue)return "Checking the shared render queue.";
    if(queue.blocked)return queue.reason||"The render queue is blocked. Check Studio before trying again.";
    if(queue.paused)return "Studio is paused. Resume it in Image Studio before running a test.";
    if(queued()||busy)return "Wait for the current local task and render queue to finish.";
    if(importing||importPending||customPending)return "Wait for the local file action to finish.";
    return "";
  };
  function field(label,control){
    const wrapper=el("label",label);wrapper.append(control);return wrapper;
  }
  search.type="search";search.placeholder="Search local models";search.maxLength=80;
  family.append(new Option("All families",""),...families.map(f=>new Option(f,f)));
  availability.append(new Option("All readiness states",""),new Option("Files ready to try","ready"),new Option("Needs attention","attention"));
  filterGroup.append(field("Search",search),field("Family",family),field("Readiness",availability));
  title.textContent="Models on this PC";
  card.classList.add("models-journey");
  const intro=title.nextElementSibling;
  if(intro)intro.textContent="Already have a model? Start with the Local model setup guide below. Supported image checkpoints can be added here; Chat and Video use the model slots listed in the guide. Nothing here downloads models.";
  const setup=el("section","","models-journey-setup");
  const introGuide=el("button","See local setup requirements","secondary");introGuide.type="button";
  introGuide.onclick=()=>{if(!guide)return;guide.open=true;guide.querySelector("summary")?.focus();};
  const stateHint=b("models-sd15").parentElement;
  const actionRow=imports.parentElement;
  imports.textContent="Import local SD 1.5 checkpoint";
  guide?.querySelectorAll('strong').forEach(x=>{if(x.textContent==='Install SD 1.5 model')x.textContent=imports.textContent;});
  custom.textContent="Choose existing SD / SDXL file";
  folder.textContent="Open local model folder";
  b("models-refresh").textContent="Refresh local readiness";
  const actions=el("div","","models-journey-actions");
  card.insertBefore(setup,report);setup.append(el("h4","1. Add local files"),stateHint,actionRow,b("models-status"));
  setup.append(el("p","SD 1.5 import validates and copies one compatible checkpoint without replacing an installed model. Choosing an SD / SDXL file references it in place. Chat and Video use the supported local slots; there is no general importer for them."),introGuide);
  const tester=entry.closest(".model-test-entry");
  tester.insertBefore(el("h4","3. Run a small image test"),tester.firstChild);
  tester.insertBefore(actions,entry);actions.append(field("Test model",sampleChoice));
  tester.insertBefore(entry,actions.nextSibling);actions.append(entry);
  catalog.before(el("h4","2. Check readiness and fit"),filterGroup,metrics,legend);
  test.classList.add("models-journey-test");
  const outputHint=el("p","These two images use the same local recipe, prompt and seed. Inspect them side by side for basic repeatability, not benchmark performance or model ranking.","models-journey-fit");
  outputHint.hidden=true;b("model-test-images").after(outputHint);
  function refresh(clearStatus=false){
    if(clearStatus){report.textContent="Checking local model files and runtimes.";tell("modelsStatusRequest");}
    tell("modelReadinessRequest");tell("studioReady");
  }
  function filters(){
    const term=search.value.trim().toLowerCase();
    const rows=items.filter(x=>(!family.value||x.family===family.value)&&(!availability.value||(availability.value==="ready"?x.status==="ready":x.status!=="ready"))&&(!term||[x.name,x.id,x.family,known[x.status]].join(" ").toLowerCase().includes(term)));
    const open=new Set([...catalog.querySelectorAll("details[open]")].map(x=>x.dataset.model));
    const focus=catalog.contains(document.activeElement)?document.activeElement.closest("details")?.dataset.model:"";
    catalog.replaceChildren();
    metrics.textContent=!received?"Waiting for local readiness.":!items.length?"No local model status was returned.":rows.length+" of "+items.length+" model entries · "+items.filter(x=>x.status==="ready").length+" with files ready to try.";
    if(!rows.length&&items.length)catalog.append(el("p","No entries match. Change the search or filters to see more."));
    for(const f of families){
      const group=rows.filter(x=>x.family===f);if(!group.length)continue;
      const section=el("section","","model-family"), list=el("ul");
      section.append(el("h4",f+" · "+group.length),list);
      for(const row of group){
        const li=el("li"), chip=el("span",known[row.status],"model-chip");
        chip.dataset.state=row.status;
        li.append(el("strong",row.name),el("br"),chip);
        if(row.detail)li.append(el("p",row.detail));
        const more=el("details");more.dataset.model=row.id;more.open=open.has(row.id);
        more.append(el("summary","Fit, files and integrity"),el("p","Local size: "+size(row.bytes)),el("p","Fit guidance: "+(row.estimate||"Not verified")),
          el("p","Provenance: "+(row.provenance||"Not verified")),el("p","Integrity: "+(row.checksum||"Not verified")));
        li.append(more);list.append(li);
      }
      catalog.append(section);
    }
    if(focus)[...catalog.querySelectorAll("details")].find(x=>x.dataset.model===focus)?.querySelector("summary")?.focus({preventScroll:true});
  }
  function chooseRows(){
    const ready=Object.keys(basis).filter(validRecipe);
    if(!ready.includes(localChoice))localChoice=ready[0]||"";
    sampleChoice.replaceChildren(...(ready.length?ready.map(id=>new Option(basis[id].name,id)):[new Option("No supported test model ready","")]));
    sampleChoice.value=localChoice;sampleChoice.disabled=ready.length<2||!!attempt;
  }
  function buttons(){
    const reason=queueReason();
    imports.disabled=importing||importPending||sd15||queued();
    custom.disabled=importing||importPending||customPending||queued();
    folder.disabled=importing||importPending;
    entry.disabled=!!attempt||!validRecipe(localChoice)||!!reason;
    entry.textContent=outputs.length&&recipe===localChoice?"Open test results":"Run a small image test";
    if(outputs.length&&recipe===localChoice)entry.disabled=false;
    hint.textContent=!validRecipe(localChoice)
      ?"Add a model supported by the image test, then refresh. Check the setup guide for compatible files. A file check does not start GPU work."
      :"One click selects "+basis[localChoice].name+" and queues a 512 × 512 sample (seed 42). It saves a new image. "+(reason||"Nothing runs until you click.");
    run.disabled=!!attempt||!validRecipe(recipe)||!!reason||outputs.length>=2;
    run.textContent=!outputs.length?"Generate test image":outputs.length===1?"Repeat same test":"Two test outputs ready";
    sampleChoice.disabled=sampleChoice.options.length<2||!!attempt;
    if(!attempt&&recipe&&!test.hidden){
      status.textContent=outputs.length===2?"Two outputs ready. Review the baseline and repeat below.":reason||failure||(outputs.length?"First test saved. Repeat only if you want a side-by-side check.":"Ready to run the test.");
    }
  }
  function matchingModel(key){
    return imageModel?.key===key&&(key==="sd15"?imageModel.hasSd15===true:imageModel.hasZImage===true&&imageModel.activeZCheckpoint==="built-in");
  }
  function showPlan(){
    plan.textContent=basis[recipe].name+" · 512 × 512 · "+basis[recipe].steps+" steps · seed 42. A fixed teacup scene, saved locally. This uses the shared Studio queue and does not change your prompt draft.";
  }
  function showOutputs(){
    const box=b("model-test-images");
    box.replaceChildren();
    for(const [i,result] of outputs.entries()){
      const figure=el("figure"), img=el("img");
      img.src=result.url;img.alt="Generated blue teacup test image "+(i+1);img.loading="lazy";
      figure.append(img,el("figcaption",i===0?"Baseline · first output":"Repeat · same settings"));box.append(figure);
    }
    box.hidden=!outputs.length;outputHint.hidden=outputs.length!==2;
  }
  function renderGallery(xs){
    return (Array.isArray(xs)?xs.slice(0,12):[]).filter(x=>{
      try{
        const u=new URL(x.url);
        return u.origin==="https://images.ultimate.local"&&!u.search&&!u.hash&&/^\/ua-[A-Za-z0-9._-]+\.png$/i.test(u.pathname)&&x.name===decodeURIComponent(u.pathname.slice(1));
      }catch{return false;}
    });
  }
  function fail(message){clearTimeout(timer);timer=0;attempt=null;failure=message;buttons();}
  function submit(){
    if(!attempt||!matchingModel(attempt.key))return;
    if(queueReason()||!validRecipe(attempt.key)){fail(queueReason()||"The model is no longer ready. Return to Models and refresh.");return;}
    clearTimeout(timer);
    attempt.phase="submitted";
    status.textContent="Sending this test to the shared Studio queue.";
    tell("studioSubmit",{prompt:sample,negativePrompt:"",width:512,height:512,steps:basis[attempt.key].steps,seed});
    timer=setTimeout(()=>{if(attempt?.phase==='submitted'){attempt.recheck=true;status.textContent='Checking whether Studio accepted the test.';tell('studioReady');}},4500);
  }
  function navigateTest(){
    if(test.hidden)test.hidden=false;
    view("image");b("model-test-title").focus();
  }
  function start(key){
    if(!validRecipe(key)||queueReason()||attempt)return;
    if(recipe!==key){recipe=key;outputs=[];showOutputs();}
    if(outputs.length>=2){navigateTest();return;}
    failure="";
    attempt={key,id:null,phase:"selecting",before:new Set([...latestHistory.map(h=>h?.file),...latestGallery.map(g=>g.name)])};
    showPlan();navigateTest();buttons();
    if(matchingModel(key))submit();
    else{
      status.textContent="Selecting the supported built-in test checkpoint.";
      tell("imageModel",{key});
      timer=setTimeout(()=>{if(attempt?.phase==="selecting")fail("The checkpoint selection was not confirmed. No test was submitted.");},4000);
    }
  }
  function settle(){
    if(!attempt?.id||!queue)return;
    if(queue.active?.id===attempt.id||queue.waiting.some(x=>x?.id===attempt.id))return;
    // Existing native image filenames include the first 8 hex characters of
    // the active job ID. Never attribute a same-prompt output from another job.
    const suffix="-"+attempt.id.slice(0,8).toLowerCase()+".png";
    const h=latestHistory.find(x=>typeof x?.file==="string"&&x.file.toLowerCase().endsWith(suffix)&&x.prompt===sample&&x.model===basis[attempt.key].native&&!attempt.before.has(x.file));
    const image=h&&latestGallery.find(g=>g.name===h.file);
    if(image){
      clearTimeout(timer);timer=0;outputs.push(image);attempt=null;showOutputs();buttons();return;
    }
    if(!timer)timer=setTimeout(()=>{if(attempt?.id)fail("No newly saved image could be verified for this test. Check Studio before retrying.");},1000);
  }
  search.addEventListener("input",filters);family.onchange=filters;availability.onchange=filters;
  sampleChoice.onchange=()=>{localChoice=sampleChoice.value;buttons();};
  imports.onclick=()=>{if(imports.disabled)return;importPending=true;buttons();tell("modelsImport",{slot:"sd15"});};
  custom.onclick=()=>{if(custom.disabled)return;customPending=true;buttons();tell("modelsSelectCheckpoint");
    // Its existing picker reports a selected checkpoint but has no cancel reply.
    // Ask for metadata again when the native modal returns and Settings regains focus.
  };
  folder.onclick=()=>tell("modelsOpenFolder");
  b("models-refresh").onclick=()=>{customPending=false;refresh(true);buttons();};
  entry.onclick=()=>{if(entry.disabled)return;if(outputs.length&&recipe===localChoice){navigateTest();return;}start(localChoice);};
  run.onclick=()=>{if(!run.disabled)start(recipe);};
  b("model-test-back").onclick=()=>{view("settings");title.focus();};
  window.addEventListener("focus",()=>{if(customPending&&!settings.hidden){customPending=false;tell("modelReadinessRequest");buttons();}});
  bridge.addEventListener("message",e=>{
    const d=e.data;
    if(d?.type==="modelReadiness"){
      const seen=new Set();
      items=(Array.isArray(d.items)?d.items.slice(0,24):[]).filter(x=>x&&families.includes(x.family)&&/^[a-z0-9-]{1,36}$/.test(x.id)&&Object.hasOwn(known,x.status)&&str(x.name)&&!seen.has(x.id)&&seen.add(x.id)).map(x=>({
        id:x.id,name:safe(x.name,100),family:x.family,status:x.status,detail:safe(x.detail),estimate:safe(x.estimate),provenance:safe(x.provenance),checksum:safe(x.checksum),bytes:x.knownBytes
      }));
      received=true;report.textContent=items.length?"Local model and runtime file checks finished. No model was loaded.":"No local model status was returned. Refresh to try again.";
      filters();chooseRows();buttons();
    }else if(d?.type==="modelsStatus"&&typeof d.sd15==="boolean"&&typeof d.busy==="boolean"){
      const relevant=d.busy||importing||d.sd15!==sd15||!!str(d.text);
      const finished=(importing||importPending&&relevant)&&!d.busy;
      importing=d.busy;if(relevant)importPending=false;sd15=d.sd15;b("models-sd15").textContent=sd15?"SD 1.5 slot installed":"SD 1.5 slot not installed";
      b("models-status").textContent=safe(d.text);if(finished)tell("modelReadinessRequest");buttons();
    }else if(d?.type==="busy"){busy=d.active===true;buttons();}
    else if(d?.type==="imageModels"){
      imageModel=d;if(customPending){customPending=false;tell("modelReadinessRequest");}
      if(attempt?.phase==="selecting"&&matchingModel(attempt.key))submit();buttons();
    }else if(d?.type==="gallery"){
      latestGallery=renderGallery(d.items);settle();
    }else if(d?.type==="studioState"){
      queue={waiting:Array.isArray(d.queue)?d.queue:[],active:d.active,blocked:d.blocked===true,paused:d.paused===true,reason:safe(d.blockedReason)};
      latestHistory=Array.isArray(d.history)?d.history.slice(0,30):[];
      if(attempt?.phase==="submitted"){
        const matches=[d.active,...queue.waiting].filter(j=>j?.kind==="image"&&idPattern.test(j.id)&&j.prompt===sample&&j.model===basis[attempt.key].native&&j.width===512&&j.height===512&&j.steps===basis[attempt.key].steps);
        if(matches.length>1){fail("More than one render matched this test. Check Studio; no result was attributed.");return;}
        if(matches.length===1){clearTimeout(timer);timer=0;attempt.id=matches[0].id;attempt.phase="queued";status.textContent="Test in the Studio queue. Use Stop active when it is running.";}
        else if(attempt.recheck&&!queue.active&&!queue.waiting.length){fail('No test job could be verified. No result or automatic retry was recorded.');return;}
      }
      settle();buttons();
    }else if(d?.type==="studioNote"&&d.scope==="submission"&&attempt?.phase==="submitted"){
      fail(safe(d.text)||"The shared queue did not accept the test.");
    }
  });
  new MutationObserver(()=>{if(!settings.hidden)refresh(true);}).observe(settings,{attributes:true,attributeFilter:["hidden"]});
  if(!settings.hidden)refresh(true);
  filters();chooseRows();buttons();
})();


/* Explicit, local-only model integrity check. Do not retain or transmit the user's reference. */
(() => {
  const b=id=>document.getElementById(id);
  const channel=window.chrome?.webview, pane=b("model-checksum"), settings=b("settings");
  if(!pane||!settings||!channel)return;
  const tell=(type,data={})=>channel.postMessage({type,...data});
  const reference=b("model-checksum-reference"), start=b("model-checksum-start"), cancel=b("model-checksum-cancel");
  const status=b("model-checksum-status"), result=b("model-checksum-result");
  const nonce=/^[a-f0-9]{32}$/, expected=/^[a-fA-F0-9]{64}$/, hex=/^[0-9A-F]{64}$/;
  const phases={
    idle:"Choose one supported local model file to compute a checksum.",
    choosing:"Waiting for file selection and approval.",
    hashing:"Computing SHA-256 locally…",
    done:"Checksum computed locally.",
    cancelled:"Checksum cancelled.",
    error:"No checksum was computed.",
    waiting:"Waiting for the current app task to finish.",
    inactive:"Restore the app to check a model file.",
    blocked:"The local checksum check is unavailable."
  };
  let revision=-1, available=false, job=null, displaying=false, retry=0;
  function scheduleSync(){
    if(!displaying||retry)return;
    retry=setTimeout(()=>{retry=0;if(displaying)tell("modelChecksumState");},400);
  }
  const visible=()=>pane.open&&!settings.hidden;
  function show(message){status.textContent=message;}
  function resultClear(){
    result.hidden=true;result.removeAttribute("data-verdict");
    b("model-checksum-verdict").textContent="";
    b("model-checksum-digest").textContent="";
  }
  function buttons(){
    const valid=!reference.value.trim()||expected.test(reference.value.trim());
    reference.setAttribute("aria-invalid",String(!valid));
    reference.disabled=!!job;
    start.disabled=!displaying||!available||!!job||!valid;
    cancel.disabled=!displaying||!job||job.cancelling;
  }
  function cancelJob(){
    if(!job)return;
    job.cancelling=true;
    job.reference="";
    if(job.id&&!job.cancelSent){job.cancelSent=true;tell("modelChecksumCancel",{id:job.id});}
    if(displaying)show("Waiting for the local check to stop…");
    buttons();
  }
  function updateOpen(){
    const now=visible();
    if(now===displaying)return;
    displaying=now;
    resultClear();
    if(!now){
      clearTimeout(retry);retry=0;available=false;reference.value="";
      if(job){job.hidden=true;cancelJob();}
    }else{
      show(job?"Waiting for the previous check to stop…":"Checking local checksum availability…");
      tell("modelChecksumState");
    }
    buttons();
  }
  reference.addEventListener("input",()=>{
    if(!reference.value.trim()||expected.test(reference.value.trim())){
      if(reference.getAttribute("aria-invalid")==="true")show(available?phases.idle:phases.blocked);
    }else show("Expected SHA-256 must contain exactly 64 hexadecimal characters.");
    buttons();
  });
  start.onclick=()=>{
    if(start.disabled)return;
    const sequence=Array.from(crypto.getRandomValues(new Uint8Array(16)),n=>n.toString(16).padStart(2,"0")).join("");
    job={request:sequence,id:null,reference:reference.value.trim().toUpperCase(),cancelling:false,hidden:false,cancelSent:false};
    resultClear();show("Opening the local file picker…");buttons();
    tell("modelChecksumChoose",{request:sequence});
  };
  cancel.onclick=cancelJob;
  channel.addEventListener("message",e=>{
    const d=e.data;
    if(d?.type!=="modelChecksumStatus"||!Number.isSafeInteger(d.revision)||d.revision<0||d.revision<=revision||
      typeof d.available!=="boolean"||!Object.hasOwn(phases,d.state))return;
    if(!visible()&&displaying)updateOpen();
    const message=typeof d.message==="string"?d.message.trim().slice(0,250):"";
    if(d.request===null&&d.id===null){
      if(!["idle","waiting","inactive","blocked"].includes(d.state))return;
      revision=d.revision;available=d.available;
      if(d.state==="waiting"||d.state==="inactive")scheduleSync();
      if(displaying&&!job)show(message||phases[d.state]);
      buttons();return;
    }
    if(!job||d.request!==job.request||(d.id!==null&&!nonce.test(d.id))||job.id&&d.id!==job.id)return;
    revision=d.revision;
    if(d.id)job.id=d.id;
    if(d.state==="choosing"||d.state==="hashing"){
      if(job.cancelling)cancelJob();
      else if(displaying&&!job.hidden)show(message||phases[d.state]);
      buttons();return;
    }
    if(!["done","blocked","waiting","inactive","error","cancelled"].includes(d.state))return;
    const previous=job;
    job=null;available=d.available;
    if(!available&&d.state!=="blocked")scheduleSync();
    if(displaying&&!previous.hidden){
      if(d.state==="done"&&previous.cancelling){show(phases.cancelled);}
      else if(d.state==="done"&&previous.id&&hex.test(d.digest)){
        const verdict=!previous.reference?"unknown":d.digest===previous.reference?"match":"mismatch";
        result.dataset.verdict=verdict;
        result.hidden=false;
        b("model-checksum-digest").textContent=d.digest;
        b("model-checksum-verdict").textContent=verdict==="match"?"Matches your reference. This does not verify the publisher.":
          verdict==="mismatch"?"Does not match your reference.":"Computed checksum only. No reference provided.";
        show(phases.done);
      }else if(d.state==="done"){show("No valid checksum was returned.");}
      else show(message||phases[d.state]);
    }else if(displaying){show(available?phases.idle:phases.blocked);}
    buttons();
  });
  pane.addEventListener("toggle",updateOpen);
  new MutationObserver(()=>{
    if(settings.hidden){pane.open=false;updateOpen();}
  }).observe(settings,{attributes:true,attributeFilter:["hidden"]});
  pane.dataset.checksumReady="true";
  updateOpen();
})();
