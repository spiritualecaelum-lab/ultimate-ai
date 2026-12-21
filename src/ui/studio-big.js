"use strict";
(() => {
  const by = id => document.getElementById(id);
  const channel = window.chrome && window.chrome.webview;
  const tell = (type, fields={}) => channel && channel.postMessage({type,...fields});
  const form = by("image-form"), thumbs = by("gallery"), area = by("image");
  if (!form || !thumbs || !area) return;
  const control = document.createElement("section");
  control.className = "studio-tools";
  control.innerHTML = '<label>Preset<select id="studio-preset"></select></label><div class="studio-history"><label>Local prompt history<select id="studio-history"><option value="">No prompts saved yet</option></select></label><button type="button" class="secondary" id="studio-load">Load</button></div><div class="studio-progress"><progress id="studio-meter" aria-label="Sampling progress" max="1" hidden></progress><span id="studio-progress-text"></span></div><div id="studio-queue" aria-label="Image queue"></div>';
  form.insertBefore(control,by("image-status").previousElementSibling);
  const extras = document.createElement("div");
  extras.className = "studio-details";
  extras.innerHTML = '<div class="tool-buttons"><button id="studio-pin" type="button" class="secondary">Pin for comparison</button><button id="studio-show-compare" type="button" class="secondary" disabled>Compare (0/3)</button><button id="studio-edit" type="button" class="secondary" disabled>Edit this photo</button><button id="studio-reuse" type="button" class="secondary" disabled>Reuse settings</button></div><details id="studio-info"><summary>Image settings and benchmark</summary><p id="studio-meta">Choose an image to inspect its settings.</p><p id="studio-range"></p></details>';
  thumbs.after(extras);
  const compare = document.createElement("dialog");
  compare.id="studio-compare"; compare.setAttribute("aria-label","Compare generated images");
  compare.innerHTML='<header><div><h3>Image comparison</h3><span>Scroll to zoom, drag to pan, or use the buttons on each image.</span></div><button id="studio-close-compare" type="button" class="secondary">Close</button></header><div id="studio-compare-grid"></div>';
  document.body.append(compare);
  let entries=[],selected="",loadedMeta=null,history=[],pins=new Set(),pendingReuse=null,lastModel=null, active=null;

  const nameFromModel = () => by("image-model").value;
  const photoEdit=document.createElement("dialog");
  photoEdit.id="studio-photo-edit";photoEdit.setAttribute("aria-label","Edit this photo");
  photoEdit.innerHTML='<header><div><h3>Edit this photo</h3><span>Changes are saved as a new image. Your original stays untouched.</span></div><button id="studio-close-edit" type="button" class="secondary">Close</button></header><form id="studio-edit-form"><div class="studio-edit-photo"><img id="studio-edit-original" alt="Original photo"><p id="studio-edit-info" role="status"></p></div><label>Describe the result you want<textarea id="studio-edit-prompt" maxlength="1500" rows="3" placeholder="Keep the pose and face; change the background to a candlelit hall."></textarea></label><p class="studio-edit-help" id="studio-edit-prompt-hint"></p><label>Change strength <output id="studio-edit-value">45%</output><input id="studio-edit-strength" aria-label="Change strength" type="range" min="10" max="90" value="45"></label><p class="studio-edit-help">Lower values preserve more of the original. Higher values allow bigger changes.</p><div class="tool-buttons"><button id="studio-submit-edit" class="primary" type="submit" disabled>Generate edited copy</button></div></form>';
  document.body.append(photoEdit);
  let editFile="",editAllowed=false;
  const syncPhotoEdit=()=>{
    const available=!!selected&&nameFromModel()!=="custom";
    by("studio-edit").disabled=!available;
    by("studio-edit").title=!selected?"Select a generated photo first":!available?"Select Z-Image or Stable Diffusion 1.5 to edit":"Edit the selected photo and save a separate copy";
  };
  by("studio-edit").addEventListener("click",()=>{
    const source=entries.find(x=>x.name===selected);if(!source||nameFromModel()==="custom")return;
    editFile=source.name;editAllowed=false;
    by("studio-edit-original").src=source.url;by("studio-edit-prompt").value="";
    by("studio-edit-strength").value="45";by("studio-edit-value").textContent="45%";
    by("studio-edit-info").textContent="Validating the original photo…";
    by("studio-edit-prompt-hint").textContent="";
    by("studio-submit-edit").disabled=true;
    photoEdit.showModal();tell("studioPhotoInfo",{file:editFile});
  });
  by("studio-close-edit").addEventListener("click",()=>photoEdit.close());
  photoEdit.addEventListener("close",()=>{editFile="";editAllowed=false;});
  by("studio-edit-strength").addEventListener("input",e=>by("studio-edit-value").textContent=e.currentTarget.value+"%");
  by("studio-edit-form").addEventListener("submit",e=>{
    e.preventDefault();if(!editAllowed||!editFile)return;
    const steps=Number(by("steps").value),rawSeed=by("seed").value,seed=rawSeed===""?-1:Number(rawSeed);
    if(!Number.isInteger(steps)||steps<4||steps>40||!Number.isInteger(seed)||seed< -1||seed>2147483647){
      by("studio-edit-info").textContent="Close this panel and check Steps (4–40) and Seed in Image Studio.";return;
    }
    tell("studioEdit",{source:editFile,prompt:by("studio-edit-prompt").value.trim(),negativePrompt:by("negative").disabled?"":by("negative").value.trim(),steps,seed,strength:Number(by("studio-edit-strength").value)});
    photoEdit.close();
  });
  const options = {
    zimage: [["Fast preview","512x512",6],["Portrait · recommended","768x1024",9],["Landscape · recommended","1024x768",9],["Square · recommended","1024x1024",9]],
    sd15: [["Fast preview","512x512",12],["Square · native","512x512",20],["Portrait","512x768",24],["Landscape","768x512",24]],
    custom: [["Fast preview","512x512",12],["Balanced","768x768",20],["Detail","1024x1024",28]]
  };
  const checkpointButton=by("checkpoint"), checkpointMenu=document.createElement("section");
  checkpointMenu.className="studio-checkpoint-menu";checkpointMenu.hidden=true;
  checkpointMenu.innerHTML='<button id="studio-checkpoint-standard" type="button" class="secondary">Use built-in Z-Image checkpoint</button><button id="studio-checkpoint-v2" type="button" class="secondary">Use Ultimate v2.0 (BF16)</button><button id="studio-checkpoint-browse" type="button" class="secondary">Browse local SD/SDXL checkpoint</button><output id="studio-checkpoint-current"></output>';
  checkpointButton.closest('.checkpoint-row').after(checkpointMenu);
  checkpointButton.setAttribute('aria-expanded','false');
  const menuOpen=(open)=>{checkpointMenu.hidden=!open;checkpointButton.setAttribute('aria-expanded',String(open));};
  checkpointButton.addEventListener('click',e=>{e.stopImmediatePropagation();menuOpen(checkpointMenu.hidden);},true);
  by("studio-checkpoint-v2").addEventListener('click',()=>{tell("studioUseV2");menuOpen(false);});
  by("studio-checkpoint-standard").addEventListener('click',()=>{tell("studioUseBuiltin");menuOpen(false);});
  by("studio-checkpoint-browse").addEventListener('click',()=>{menuOpen(false);tell("studioBrowse");});
  function presetMenu(key) {
    const s=by("studio-preset");
    s.replaceChildren(new Option("Custom settings",""));
    (options[key] || []).forEach(([name],i)=>s.add(new Option(name,String(i))));
  }
  presetMenu(nameFromModel());
  by("studio-preset").addEventListener("change",e=>{
    if(e.currentTarget.value==="")return;
    const preset=(options[nameFromModel()]||[])[Number(e.currentTarget.value)];if(!preset)return;
    by("size").value=preset[1];by("steps").value=preset[2];
  });
  [by("size"),by("steps")].forEach(e=>e.addEventListener("input",()=>by("studio-preset").value=""));
  by("generate").textContent="Generate image";
  by("cancel").textContent="Stop active";
  form.addEventListener("submit",e=>{
    e.preventDefault();e.stopImmediatePropagation();
    const [width,height]=by("size").value.split("x").map(Number),prompt=by("image-prompt").value.trim();
    if(!prompt||!channel)return;
    tell("studioSubmit",{prompt,negativePrompt:by("negative").disabled?"":by("negative").value.trim(),width,height,steps:Number(by("steps").value),seed:by("seed").value===""?-1:Number(by("seed").value)});
  },true);
  by("cancel").addEventListener("click",e=>{e.stopImmediatePropagation();tell("studioCancelActive");},true);

  function validItems(xs) {
    return (Array.isArray(xs)?xs:[]).filter(x=>{
      try{const u=new URL(x.url);return u.origin==="https://images.ultimate.local"&&!u.search&&!u.hash&&/^\/ua-[A-Za-z0-9._-]+\.png$/i.test(u.pathname)&&x.name===decodeURIComponent(u.pathname.slice(1));}catch{return false;}
    });
  }
  function applySelection(file) {
    selected=file||"";loadedMeta=null;by("studio-reuse").disabled=true;syncPhotoEdit();
    by("studio-meta").textContent=selected?"Reading local metadata…":"Choose an image to inspect its settings.";
    by("studio-range").textContent="";
    showCompareButtons();
    if(selected)tell("studioMetadata",{file:selected});
  }
  thumbs.addEventListener("click",e=>{
    const button=e.target.closest("button"); if(!button||!thumbs.contains(button))return;
    const n=button.getAttribute("aria-label");
    if(entries.some(x=>x.name===n))applySelection(n);
  });
  function showCompareButtons() {
    by("studio-pin").disabled=!selected||(!pins.has(selected)&&pins.size>=3);
    by("studio-pin").textContent=pins.has(selected)?"Unpin from comparison":"Pin for comparison";
    by("studio-show-compare").disabled=pins.size<2;
    by("studio-show-compare").textContent="Compare ("+pins.size+"/3)";
  }
  showCompareButtons();
  by("studio-pin").addEventListener("click",()=>{
    if(!selected)return;
    if(pins.has(selected))pins.delete(selected);else if(pins.size<3)pins.add(selected);
    showCompareButtons();
  });
  by("studio-show-compare").addEventListener("click",()=>{
    const grid=by("studio-compare-grid");
    grid.replaceChildren();
    for(const n of pins){const e=entries.find(x=>x.name===n);if(e)grid.append(comparePane(e));}
    if(grid.children.length<2)return;
    grid.style.setProperty("--studio-cols",String(grid.children.length));
    compare.showModal();
  });
  by("studio-close-compare").addEventListener("click",()=>compare.close());
  function comparePane(e) {
    const card=document.createElement("article");
    const viewport=document.createElement("div");
    viewport.className="studio-zoom";viewport.tabIndex=0;
    viewport.setAttribute("aria-label","Zoomable preview. Use plus, minus or zero.");
    const image=document.createElement("img");image.src=e.url;image.alt=e.name;image.draggable=false;
    viewport.append(image);
    const tools=document.createElement("div");tools.className="studio-zoom-tools";
    const title=document.createElement("span");title.textContent=history.find(x=>x.file===e.name)?.model || e.name;title.title=e.name;
    let scale=1,tx=0,ty=0,start=null;
    const paint=()=>{image.style.transform="translate("+tx+"px,"+ty+"px) scale("+scale+")";};
    function zoom(factor,x=0,y=0) {
      const n=Math.max(1,Math.min(8,scale*factor));const r=n/scale;
      tx=n===1?0:x-(x-tx)*r;ty=n===1?0:y-(y-ty)*r;scale=n;paint();
    }
    function reset(){scale=1;tx=0;ty=0;paint();}
    function button(mark,label,action) {
      const b=document.createElement("button");b.type="button";b.className="secondary";b.textContent=mark;b.setAttribute("aria-label",label);b.addEventListener("click",action);return b;
    }
    viewport.addEventListener("wheel",ev=>{ev.preventDefault();const r=viewport.getBoundingClientRect();zoom(ev.deltaY<0?1.25:0.8,ev.clientX-r.left-r.width/2,ev.clientY-r.top-r.height/2);},{passive:false});
    viewport.addEventListener("pointerdown",ev=>{if(scale<=1||ev.button!==0)return;start=[ev.clientX,ev.clientY,tx,ty];viewport.setPointerCapture(ev.pointerId);});
    viewport.addEventListener("pointermove",ev=>{if(!start)return;tx=start[2]+ev.clientX-start[0];ty=start[3]+ev.clientY-start[1];paint();});
    ["pointerup","pointercancel","lostpointercapture"].forEach(x=>viewport.addEventListener(x,()=>start=null));
    viewport.addEventListener("dblclick",reset);
    viewport.addEventListener("keydown",ev=>{
      if(!["+","=","-","0"].includes(ev.key))return;ev.preventDefault();
      if(ev.key==="0")reset();else zoom(ev.key==="-"?.8:1.25);
    });
    tools.append(title,button("−","Zoom out",()=>zoom(.8)),button("+","Zoom in",()=>zoom(1.25)),button("Fit","Reset zoom",reset));
    card.append(viewport,tools);return card;
  }
  function progress(j) {
    const meter=by("studio-meter"),s=by("studio-progress-text");active=j||null;
    by("cancel").disabled=!j||j.status==="stopping";
    by("generate").textContent=j?"Add to queue":"Generate image";
    meter.hidden=!j||j.status!=="sampling";
    if(!j){s.textContent="";return;}
    s.textContent={
      loading:"Loading model and encoding prompt…",
      sampling:"Sampling "+j.done+" / "+j.steps+" steps",
      saving:"Decoding and saving final image…",
      stopping:"Stopping the active render…"
    }[j.status]||"Rendering locally…";
    if(!meter.hidden){meter.max=j.steps;meter.value=j.done;}
  }
  function refreshHistory() {
    const select=by("studio-history");const value=select.value;
    select.replaceChildren(new Option(history.length?"Select a previous prompt":"No prompts saved yet",""));
    for(const h of history)select.add(new Option(h.prompt.slice(0,72)+(h.prompt.length>72?"…":""),h.file));
    if(history.some(h=>h.file===value))select.value=value;
    by("studio-load").disabled=!select.value;
  }
  by("studio-history").addEventListener("change",e=>by("studio-load").disabled=!e.currentTarget.value);
  by("studio-load").addEventListener("click",()=>{
    const h=history.find(x=>x.file===by("studio-history").value);if(!h)return;
    by("image-prompt").value=h.prompt;by("image-prompt").focus();
  });
  by("studio-reuse").addEventListener("click",()=>{
    const m=loadedMeta;if(!m)return;
    if(m.model==="z-v2" || m.model==="zimage"){
      pendingReuse=m;tell("imageModel",{key:"zimage",variant:m.model==="z-v2"?"ultimate-v2":""});return;
    }
    if(m.model!==nameFromModel()){
      if(m.model==="custom"){by("image-status").textContent="Choose the original custom checkpoint, then click Reuse settings again.";return;}
      const option=[...by("image-model").options].find(o=>o.value===m.model&&!o.disabled);
      if(!option){by("image-status").textContent="The model for this render is not installed.";return;}
      pendingReuse=m;tell("imageModel",{key:m.model});return;
    }
    if(m.model==="custom"&&by("custom-model").textContent!==m.modelLabel){by("image-status").textContent="Choose the original custom checkpoint before reusing its settings.";return;}
    reuse(m);
  });
  function reuse(m) {
    const size=by("size"),key=m.width+"x"+m.height;
    if(![...size.options].some(o=>o.value===key))size.add(new Option(m.width+" × "+m.height,key));
    size.value=key;by("steps").value=m.steps;by("seed").value=m.seed;
    by("image-prompt").value=m.prompt;by("negative").value=m.negativePrompt||"";
    by("studio-preset").value="";by("image-prompt").focus();
  }
  if(channel)channel.addEventListener("message",ev=>{
    const d=ev.data;if(!d||typeof d!=="object")return;
    if(d.type==="studioState"){
      history=Array.isArray(d.history)?d.history:[];refreshHistory();
      progress(d.active);
      const q=by("studio-queue");q.replaceChildren();
      for(const j of d.queue||[]){
        const node=document.createElement("div");node.className="studio-job";
        const title=document.createElement("span");title.textContent=(j.edit?"Edit · ":"")+j.model+" · "+j.prompt.slice(0,42);
        title.title=j.prompt;
        const b=document.createElement("button");b.type="button";b.className="secondary";b.textContent="Remove";
        b.addEventListener("click",()=>tell("studioRemove",{id:j.id}));
        node.append(title,b);q.append(node);
      }
    } else if(d.type==="studioPhotoInfo"&&d.file===editFile&&photoEdit.open){
      editAllowed=!d.error;by("studio-submit-edit").disabled=!editAllowed;
      const model=by("image-model").selectedOptions[0]?.textContent||"Selected model";
      by("studio-edit-info").textContent=d.error||(d.width+" × "+d.height+" · "+model);
      by("studio-edit-prompt-hint").textContent=d.error?"":d.hasOriginalPrompt?"Optional. Leave blank to reuse the original prompt.":"Optional. Leave blank to preserve the subject and composition.";
    } else if(d.type==="studioProgress"){
      if(d.data&&(!active||active.id===d.data.id))progress(d.data);
    } else if(d.type==="studioNote"){
      by("image-status").textContent=String(d.text||"");
    } else if(d.type==="imageModels"){syncPhotoEdit();
      by("studio-checkpoint-v2").hidden=d.key!=="zimage"||!d.hasZImageV2;
      by("studio-checkpoint-standard").hidden=d.key!=="zimage"||d.activeZCheckpoint!=="ultimate-v2";
      by("studio-checkpoint-current").textContent=d.key==="zimage"?(d.activeZCheckpoint==="ultimate-v2"?"Active: Ultimate v2.0 (BF16)":"Active: built-in Z-Image checkpoint"):"";
      checkpointButton.textContent=d.key==="zimage"&&d.activeZCheckpoint==="ultimate-v2"?"Checkpoint: Ultimate v2.0":"Choose checkpoint";
      if(lastModel!==d.key){presetMenu(d.key);lastModel=d.key;}
      if(pendingReuse&&(pendingReuse.model===d.key||pendingReuse.model==="z-v2"&&d.key==="zimage"&&d.activeZCheckpoint==="ultimate-v2")){const m=pendingReuse;pendingReuse=null;reuse(m);}
    } else if(d.type==="gallery"){
      entries=validItems(d.items);
      pins=new Set([...pins].filter(n=>entries.some(x=>x.name===n)));
      applySelection(entries[0]?.name);
    } else if(d.type==="studioMetadata"&&d.file===selected){
      loadedMeta=d.data||null;
      by("studio-reuse").disabled=!loadedMeta;
      if(!loadedMeta){by("studio-meta").textContent="No settings were recorded for this image.";by("studio-range").textContent="";return;}
      const m=loadedMeta,s=x=>Number(x).toFixed(1)+" s";
      by("studio-meta").textContent=m.modelLabel+" · "+m.width+" × "+m.height+" · "+m.steps+" steps · seed "+m.seed+" · "+s(m.seconds)+(m.gaming?" · Gaming mode":"")+(m.source?"\nEdited from "+m.source+" · "+m.strength+"% strength"+(m.editPrompt?"\nEdit prompt: "+m.editPrompt:""):"")+"\nPrompt: "+m.prompt+(m.negativePrompt?"\nNegative prompt: "+m.negativePrompt:"");
      by("studio-range").textContent=d.count>=3
        ?"Comparable local runs: "+s(d.low)+"–"+s(d.high)+" (median "+s(d.median)+", "+d.count+" runs). Includes model startup and saving; other apps and cache state can affect time."
        :"Not enough comparable local runs for a benchmark range ("+d.count+"/3). Match model/checkpoint, dimensions, steps, edit strength, and performance mode.";
    }
  });
  tell("studioReady");
})();
