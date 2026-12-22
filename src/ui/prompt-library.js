(() => {
 "use strict";
 const bridge=window.chrome?.webview, root=document.getElementById("prompts");
 if(!bridge||!root)return;
 const send=(type,fields={})=>bridge.postMessage({type,...fields});
 const add=(start,tag,value,cls)=>{
  const e=document.createElement(tag);if(value!==undefined)e.textContent=value;
  if(cls)e.className=cls;start.append(e);return e;
 };
 const button=(start,value,cls,fn)=>{const e=add(start,"button",value,cls);e.type="button";e.addEventListener("click",fn);return e;};
 const card=add(root,"article",undefined,"card workspace-card local-prompts");
 const header=add(card,"header",undefined,"local-prompts-header");
 const head=add(header,"div"); add(head,"div","SAVED ON THIS PC","eyebrow");add(head,"h3","My Studio Prompts");
 add(head,"p","Save a render’s prompt to reuse it later. Your media and file locations stay separate.");
 const refresh=button(header,"Refresh","secondary local-prompt-refresh",()=>send("promptLibraryReady"));
 const bar=add(card,"div",undefined,"local-prompts-toolbar");
 const tablist=add(bar,"div",undefined,"local-prompt-tabs");tablist.setAttribute("role","tablist");tablist.setAttribute("aria-label","Prompt collections");
 const labels=["Recent","Saved"],tabs=[],panels=[];
 let active=0,kind="all",data=[[],[]],selected=null,loaded=false,pending=false;
 let pendingAction="";
 labels.forEach((name,index)=>{
  const tab=button(tablist,name,"local-prompt-tab",()=>switchTab(index));tab.id="local-prompt-tab-"+index;tab.setAttribute("role","tab");
  tab.setAttribute("aria-controls","local-prompt-panel-"+index);tabs.push(tab);
 });
 const find=add(bar,"div",undefined,"local-prompt-search");
 const search=add(find,"input");search.type="search";search.placeholder="Search prompts…";search.maxLength=150;search.setAttribute("aria-label","Search prompts");
 const filters=add(card,"div",undefined,"local-prompt-filters");filters.setAttribute("role","group");filters.setAttribute("aria-label","Media type");
 const filterButtons=new Map();
 for(const [key,name] of [["all","All"],["image","Image"],["video","Video"]]){
  const chip=button(filters,name,"local-prompt-filter",()=>{kind=key;render();});filterButtons.set(key,chip);
 }
 const status=add(card,"p","Loading local prompts…","local-prompts-status");status.setAttribute("role","status");status.setAttribute("aria-live","polite");
 labels.forEach((_,index)=>{
  const panel=add(card,"div",undefined,"local-prompt-panel");
  panel.addEventListener("animationend",e=>{if(e.target===panel)panel.classList.remove("local-prompt-enter");});
  panel.id="local-prompt-panel-"+index;panel.setAttribute("role","tabpanel");panel.setAttribute("aria-labelledby",tabs[index].id);panel.tabIndex=0;
  const listSection=add(panel,"div",undefined,"local-prompt-browser");
  const count=add(listSection,"p",undefined,"local-prompt-count");
  const list=add(listSection,"ul",undefined,"local-prompts-list");
  list.setAttribute("aria-label",labels[index]+" prompts");
  const detail=add(panel,"div",undefined,"local-prompt-detail");
  panels.push({panel,count,list,detail});
 });
 function note(text){status.textContent=typeof text==="string"?text:"";status.hidden=!status.textContent;}
 function switchTab(index){
  if(index===active)return;for(const p of panels)p.panel.classList.remove("local-prompt-enter");active=index;selected=null;render();panels[active].panel.classList.add("local-prompt-enter");
 }
 tablist.addEventListener("keydown",event=>{
  const index=tabs.indexOf(document.activeElement);if(index<0)return;
  const next=event.key==="ArrowLeft"||event.key==="ArrowRight"?1-index:event.key==="Home"?0:event.key==="End"?1:null;
  if(next===null)return;event.preventDefault();switchTab(next);tabs[next].focus();
 });
 search.addEventListener("input",()=>render());
 function clean(rows){
  return (Array.isArray(rows)?rows:[]).slice(0,80).filter(x=>x&&["image","video"].includes(x.kind)&&typeof x.prompt==="string"&&x.prompt.length>0&&x.prompt.length<=1500&&typeof x.id==="string"&&/^[a-f0-9]{32}$/.test(x.id)).map(x=>({
   id:x.id,kind:x.kind,prompt:x.prompt,negative:typeof x.negative==="string"&&x.negative.length<=1500?x.negative:"",saved:x.saved===true
  }));
 }
 function identity(x){return x?JSON.stringify([x.kind,x.prompt,x.negative]):"";}
 function media(x){return x.kind==="video"?"Video":"Image";}
 function snippet(x){const plain=x.prompt.replace(/\s+/g," ").trim();return plain.slice(0,160)+(plain.length>160?"…":"");}
 function begin(type,item){if(pending)return;pending=true;pendingAction=type;send(type,{id:item.id});render();}
 function render(){
  const q=search.value.trim().toLocaleLowerCase();
  const matches=data[active].filter(x=>(kind==="all"||x.kind===kind)&&(!q||x.prompt.toLocaleLowerCase().includes(q)||x.negative.toLocaleLowerCase().includes(q)));
  const pane=panels[active]; const oldFocus=document.activeElement, focusKey=oldFocus?.dataset?.promptRow, focusAction=oldFocus?.dataset?.promptAction;
  selected=matches.find(x=>identity(x)===identity(selected))||matches[0]||null;
  tabs.forEach((tab,i)=>{tab.textContent=labels[i]+(loaded?" ("+data[i].length+")":"");tab.tabIndex=i===active?0:-1;tab.setAttribute("aria-selected",String(i===active));panels[i].panel.hidden=i!==active;});
  for(const [key,chip] of filterButtons)chip.setAttribute("aria-pressed",String(kind===key));
  pane.count.textContent=!loaded?"":matches.length+" "+(matches.length===1?"prompt":"prompts");
  pane.list.replaceChildren();pane.detail.replaceChildren();
  if(!matches.length){
   const reason=!loaded?"Choose Refresh to load local prompts.":q?"No prompts match that search.":active===1?"No saved prompts here. Save a prompt from Recent to keep it.":kind==="video"?"No recent video prompts from this session. Earlier video files have no prompt history.":kind==="image"?"No image prompt history is available.": "No recent prompts to show. Successful image renders and videos from this session will appear here.";
   add(pane.list,"li",reason,"local-prompt-empty");
   if(q)button(pane.detail,"Clear search","secondary",()=>{search.value="";render();search.focus();});
   else if(active===1)button(pane.detail,"Back to Recent","secondary",()=>{switchTab(0);tabs[0].focus();});
   return;
  }
  matches.forEach((item,index)=>{
   const li=add(pane.list,"li");
   const row=button(li,undefined,"local-prompt-row",()=>{selected=item;render();});
   row.dataset.promptRow=String(index);row.setAttribute("aria-pressed",String(item===selected));
   row.setAttribute("aria-label",media(item)+": "+snippet(item));
   add(row,"span",media(item),"local-prompt-badge is-"+item.kind);add(row,"span",snippet(item),"local-prompt-preview");
   row.addEventListener("keydown",event=>{
    const next=event.key==="ArrowDown"?index+1:event.key==="ArrowUp"?index-1:null;
    if(next===null||next<0||next>=matches.length)return;
    event.preventDefault();pane.list.querySelector('[data-prompt-row="'+next+'"]')?.focus();
   });
  });
  const title=add(pane.detail,"div",undefined,"local-prompt-detail-title");
  add(title,"h4","Prompt");add(title,"span",media(selected),"local-prompt-badge is-"+selected.kind);
  add(pane.detail,"pre",selected.prompt);
  if(selected.negative){add(pane.detail,"h4","Negative prompt");add(pane.detail,"pre",selected.negative);}
  const actions=add(pane.detail,"div",undefined,"tool-buttons local-prompt-actions"), item=selected;
  const ctl=(label,cls,key,fn,disabled=false)=>{const e=button(actions,label,cls,fn);e.dataset.promptAction=key;e.disabled=disabled;return e;};
  ctl("Copy prompt","secondary","copy",()=>{send("clipboard",{text:item.prompt});note("Prompt sent to the clipboard.");});
  if(item.negative)ctl("Copy negative","secondary","negative",()=>{send("clipboard",{text:item.negative});note("Negative prompt sent to the clipboard.");});
  if(active===0)ctl(item.saved?"Saved":"Save to Library","primary","save",()=>begin("promptLibrarySave",item),item.saved||pending);
  else ctl("Remove","secondary local-prompt-remove","remove",()=>begin("promptLibraryRemove",item),pending);
  if(focusKey!==undefined&&pane.list.contains(oldFocus)===false)pane.list.querySelector('[data-prompt-row="'+focusKey+'"]')?.focus({preventScroll:true});
  if(focusAction!==undefined&&pane.detail.contains(oldFocus)===false){
   const replacement=[...actions.children].find(x=>x.dataset.promptAction===focusAction&&!x.disabled);
   (replacement||pane.list.querySelector('[aria-pressed="true"]'))?.focus({preventScroll:true});
  }
 }
 document.querySelectorAll('[data-view="prompts"]').forEach(nav=>nav.addEventListener("click",()=>send("promptLibraryReady")));
 bridge.addEventListener("message",({data:d})=>{
  if(d?.type==="promptLibraryError"){
   pending=false;pendingAction="";note(d.text||"Local prompts could not be loaded.");render();return;
  }
  if(d?.type!=="promptLibraryState")return;
  data=[clean(d.recent),clean(d.saved)];loaded=true;
  const finished=pendingAction;pending=false;pendingAction="";note(typeof d.text==="string"?d.text:"");
  render();
  if(finished==="promptLibraryRemove"&&!data[1].length)tabs[1].focus({preventScroll:true});
 });
 render();
})();
