"use strict";
(() => {
  const panel=document.getElementById("partner");
  if(!panel || !bridge)return;
  panel.innerHTML=`
    <div class="partner-hero card"><span class="partner-mark" aria-hidden="true"></span>
      <div>
        <div class="eyebrow">LIVE SCREEN / ON THIS PC</div>
        <h3>Ultimate AI Partner</h3>
        <p>Start a live session, then switch apps and send a message. Partner follows the display containing your active window.</p>
      </div>
      <button id="partner-stop" type="button" class="secondary partner-stop" title="Stop guidance or a pending mouse action. An approved backup continues.">Stop</button>
    </div>
    <div class="partner-live-card card"><div><h4>Live screen</h4><p>Start lets Partner read the full active display until you stop. Screen images stay in memory and on this PC.</p><p id="partner-live-state" role="status">Off · not reading your screen.</p></div><button type="button" class="primary" id="partner-live-start">Start</button></div><div class="partner-card card" aria-labelledby="partner-window-title">
      <header class="partner-card-head"><h4 id="partner-window-title">1. Choose a window</h4><button type="button" class="secondary" id="partner-refresh">Refresh list</button></header>
      <div class="partner-window-row">
        <label for="partner-window">Open windows</label>
        <select id="partner-window"><option value="">Select a window</option></select>
        <button type="button" id="partner-scan" class="primary" disabled>Read controls</button>
      </div>
      <p class="partner-hint">Reads Windows accessibility labels, not screenshots. Some windows expose few or no controls.</p>
    </div>
    <div class="partner-card card" aria-labelledby="partner-controls-title">
      <header class="partner-card-head"><h4 id="partner-controls-title">2. Select a control</h4><span id="partner-control-count" class="partner-count"></span></header>
      <label class="partner-search-label" for="partner-search">Find a control</label>
      <input id="partner-search" type="search" placeholder="Search control names or types" maxlength="160" disabled>
      <ul id="partner-controls" class="partner-controls" aria-label="Available controls"></ul>
      <p class="partner-hint" id="partner-controls-empty">Choose a window, then select Read controls.</p>
    </div>
    <div class="partner-card card" aria-labelledby="partner-ask-title">
      <header class="partner-card-head"><h4 id="partner-ask-title">Message Partner</h4><span class="partner-count">LOCAL AI</span></header>
      <form id="partner-ask-form">
        <label for="partner-question">Message</label>
        <div class="partner-window-row">
          <input id="partner-question" type="text" maxlength="500" required placeholder="What is on my screen?" disabled>
          <button type="submit" id="partner-ask" class="secondary" disabled>Ask Partner</button>
        </div>
      </form>
      <p class="partner-hint">Type a question, “click [exact control label]” on a supported control, or “back up my project”. Live answers use your latest local screen snapshot.</p>
      <p id="partner-answer" hidden></p>
    </div>
    <div class="partner-actions">
      <article class="partner-card card">
        <div class="eyebrow">READ ONLY</div><h4>Guide me</h4>
        <p>Highlight the selected control on your desktop without moving your mouse.</p>
        <button type="button" id="partner-guide" class="secondary" disabled>Highlight control</button>
      </article>
      <article class="partner-card card">
        <div class="eyebrow">APPROVAL REQUIRED</div><h4>Take over mouse</h4>
        <p>After you approve, Partner moves the mouse and clicks the selected control once. Only supported windows allow this.</p>
        <button type="button" id="partner-click" class="secondary" disabled>Review mouse click</button>
      </article>
    </div>
    <div class="partner-card card partner-backup" aria-labelledby="partner-backup-title">
      <div>
        <div class="eyebrow">BACKGROUND TASK</div><h4 id="partner-backup-title">Back up my project</h4>
        <p>Uses your existing project backup without moving the mouse.</p>
      </div>
      <button type="button" class="secondary" id="partner-backup">Review backup</button>
      <p id="partner-backup-result" hidden></p>
    </div>`;
  const status=document.createElement("p");
  status.id="partner-status";
  status.className="partner-status";
  status.setAttribute("role","status");
  status.setAttribute("aria-live","polite");
  status.textContent="Partner is idle. No window is being read.";
  const strip=document.createElement("div");
  strip.className="partner-toolbar";
  const hero=panel.querySelector(".partner-hero");
  strip.append(status,document.getElementById("partner-stop"));
  hero.after(strip);
  const liveCard=panel.querySelector(".partner-live-card");
  liveCard.after(panel.querySelector('[aria-labelledby="partner-ask-title"]'));
  const start=document.getElementById("partner-live-start");
  start.addEventListener("click",()=>post(live?"partnerStop":"partnerLiveStart"));

  const get=id=>document.getElementById("partner-"+id);
  const win=get("window"), scan=get("scan"), search=get("search");
  const controls=get("controls"), empty=get("controls-empty"), count=get("control-count");
  const selectedButtons=[get("guide"),get("click")];
  const knownCommands = ["guide","click","scan","refresh","backup"];
  let live=false; let selectedWindow="", selectedControl="", records=[], mouseAllowed=false, busy=false, scanned=false;
  const normalize=value=>String(value??"").toLocaleLowerCase().trim();
  const flag=(node,text)=>{if(text)node.textContent=String(text);};
  function enable(){
    scan.disabled=busy||!selectedWindow;
    search.disabled=!scanned||busy;
    get("ask").disabled=(!records.length&&!live)||busy;
    get("question").disabled=get("ask").disabled;
    win.disabled=busy;
    get("refresh").disabled=busy;
    get("backup").disabled=busy;
    const target=records.find(item=>item.id===selectedControl);
    selectedButtons[0].disabled=busy||!target;
    selectedButtons[1].disabled=busy||!target||!mouseAllowed||!target.canClick;
    get("click").title=!mouseAllowed?"Mouse actions are unavailable in this window.":target&&!target.canClick?"This control does not allow mouse takeover.":"Review this one physical click before it runs.";
  }
  function showControls(){
    const query=normalize(search.value);
    const shown=records.filter(x=>!query||[x.name,x.kind].some(part=>normalize(part).includes(query)));
    if(selectedControl&&!shown.some(x=>x.id===selectedControl))selectedControl="";
    controls.replaceChildren();
    for(const entry of shown){
      const row=document.createElement("li"),label=document.createElement("label");
      const radio=document.createElement("input"),title=document.createElement("span"),kind=document.createElement("small");
      radio.type="radio";
      radio.name="partner-selected-control";
      radio.value=entry.id;
      radio.checked=entry.id===selectedControl;
      radio.addEventListener("change",()=>{selectedControl=entry.id;enable();});
      title.textContent=entry.name;
      kind.textContent=entry.kind;
      label.append(radio,title,kind);
      row.append(label);
      controls.append(row);
    }
    empty.hidden=shown.length>0;
    empty.textContent=scanned?(query?"No controls match this search.":"No supported controls were exposed in this window."):"Choose a window, then select Read controls.";
    count.textContent=scanned?(query?`${shown.length} of ${records.length}`:`${records.length} found`):"";
    enable();
  }
  function clearControls(){get("answer").hidden=true;get("answer").textContent="";get("question").value="";records=[];selectedControl="";mouseAllowed=false;scanned=false;search.value="";showControls();}
  for(const name of knownCommands){
    const type="partner"+name[0].toUpperCase()+name.slice(1);
    get(name).addEventListener("click",()=>{
      if(name==="guide"||name==="click"){if(!selectedControl)return;post(type,{id:selectedControl});return;}
      if(name==="scan"&&!selectedWindow)return;
      if(name==="backup"){const result=get("backup-result");result.hidden=true;result.textContent="";}
      post(type);
    });
  }
  get("ask-form").addEventListener("submit",event=>{
    event.preventDefault();
    const question=get("question").value.trim();
    if(!question||(!records.length&&!live)||busy)return;
    const answer=get("answer");answer.hidden=true;answer.textContent="";
    post("partnerMessage",{question});
  });
  get("stop").addEventListener("click",()=>post("partnerStop"));
  win.addEventListener("change",()=>{
    if(selectedWindow===win.value)return;
    selectedWindow=win.value;
    clearControls();
    post("partnerChoose",{id:selectedWindow});
  });
  search.addEventListener("input",showControls);
  document.querySelectorAll('[data-view="partner"]').forEach(button=>{
    button.addEventListener("click",()=>post("partnerRefresh"));
  });
  bridge.addEventListener("message",event=>{
    const d=event.data;
    if(!d||typeof d!=="object")return;
    if(d.type==="partnerHotkey"){view("partner");get("question").focus();return;}
    if(d.type==="partnerLive"){
        const wasLive=live;live=!!d.active;
        hero.classList.toggle("is-live",live);
        start.textContent=live?"Stop live screen":"Start";
        start.classList.toggle("is-live",live);
        const info=document.getElementById("partner-live-state");
        info.textContent=d.note||(live?(d.source?"Live · "+d.source+" · "+d.frameTime:"Live · capturing the active display."):"Off · not reading your screen.")+(d.hotkey?(live?"   Ctrl+Space stops":"   Ctrl+Space starts"):"");
        enable();if(live&&!wasLive)get("question").focus();
        return;
    }
    if(d.type==="partnerWindows"){
      const items=(Array.isArray(d.items)?d.items:[]).filter(item=>item&&item.id!=null);
      const next=String(d.selected??"");
      if(next!==selectedWindow){selectedWindow=next;clearControls();}
      win.replaceChildren(new Option(items.length?"Select a window":"No supported windows found",""));
      for(const entry of items){
        const name=String(entry.name||"Untitled window");
        win.append(new Option(entry.app?`${name}  ·  ${entry.app}`:name,String(entry.id)));
      }
      win.value=selectedWindow;
      enable();
    }else if(d.type==="partnerControls"){
      if(!selectedWindow)return;
      records=(Array.isArray(d.items)?d.items:[]).filter(item=>item&&item.id!=null&&item.name).map(item=>({
        id:String(item.id),name:String(item.name),kind:String(item.kind??""),canClick:item.canClick===true
      }));
      mouseAllowed=d.mouseAllowed===true;
      selectedControl="";
      scanned=Boolean(d.window);
      showControls();
    }else if(d.type==="partnerStatus"){
      if(typeof d.busy==="boolean")busy=d.busy;
      flag(status,d.text);
      enable();
    }else if(d.type==="partnerAnswer"){
      const answer=get("answer");
      const content=String(d.text??"");
      if(d.delta===true)answer.textContent+=content;
      else answer.textContent=content;
      answer.hidden=!answer.textContent;
    }else if(d.type==="partnerBackupResult"){
      const result=get("backup-result");
      flag(result,d.text);
      result.hidden=!d.text;
    }
  });
  enable();
})();
;post("partnerLiveInit");