"use strict";
(() => {
 if(!bridge)return;
 const targetScope={general:"General",project:"Project"};
 let chatScope="general", items=[], debounce=0;
 const el=(tag,cls,text)=>{const n=document.createElement(tag);if(cls)n.className=cls;if(text)n.textContent=text;return n;};
 const widget=el("details","chatbig-history");const summary=el("summary","secondary","Find chats");
 const panel=el("div","chatbig-panel card");const search=el("input");
 search.type="search";search.maxLength=100;search.placeholder="Search chats";search.setAttribute("aria-label","Search local conversations");
 const results=el("div","chatbig-results");results.setAttribute("aria-live","polite");panel.append(search,results);widget.append(summary,panel);
 $("new").after(widget);
 widget.addEventListener("toggle",()=>{if(widget.open){post("chatBigSearch",{query:search.value});search.focus();}});
 search.addEventListener("input",()=>{clearTimeout(debounce);debounce=setTimeout(()=>post("chatBigSearch",{query:search.value}),100);});
 window.addEventListener("keydown",e=>{if(e.key==="Escape"&&widget.open){e.preventDefault();widget.open=false;summary.focus();}});
 const workspace=el("div","chatbig-workspace"), label=el("label",null,"Chat workspace");
 const scope=el("select");scope.setAttribute("aria-label","Chat workspace");
 for(const [key,name] of Object.entries(targetScope)){const op=el("option",null,name);op.value=key;scope.append(op);}
 label.append(scope);
 const tags=el("div","chatbig-attachments");tags.setAttribute("aria-label","Approved local attachments");
 const indicator=el("span","chatbig-indicator");indicator.setAttribute("aria-live","polite");
 workspace.append(label,tags,indicator);$("chat-form").before(workspace);
 scope.addEventListener("change",()=>{if(busy){scope.value=chatScope;return;}post("chatBigScope",{scope:scope.value});});
 const settings=el("label","chatbig-history-setting"), toggle=el("input");toggle.type="checkbox";toggle.checked=true;
 settings.append(toggle,document.createTextNode(" Save new chats on this PC"));$("settings").querySelector("article").append(settings);
 const privacy=document.querySelector(".sidebar-footer .privacy span");
 if(privacy)privacy.textContent="Chats stay on this PC";
 const docs=$("docs").querySelector("p");if(docs)docs.textContent="Approve a local file, then send a message asking what you want to do with it. Files never leave this PC.";
 $("attach").title="Attach a local file for your next message";$("attach").setAttribute("aria-label",$("attach").title);
 toggle.addEventListener("change",()=>post("chatBigSaving",{enabled:toggle.checked}));
 function locks(){
  $("attach").disabled=busy||items.length>=3; $("document").disabled=$("attach").disabled;
  scope.disabled=busy;toggle.disabled=busy;
  tags.querySelectorAll("button").forEach(b=>b.disabled=busy);
 }
 function showResults(data){
  results.replaceChildren();
  if(!data.items.length){results.append(el("p","chatbig-empty",search.value?"No chats match.":"No saved chats yet."));return;}
  for(const item of data.items){
   const b=el("button","chatbig-result");b.type="button";b.append(el("strong",null,item.title),el("small",null,item.project));if(item.active)b.setAttribute("aria-current","true");
   b.addEventListener("click",()=>{if(busy)return;post("chatBigOpen",{id:item.id});widget.open=false;});
   results.append(b);
  }
 }
 bridge.addEventListener("message",e=>{
  const d=e.data;if(!d||typeof d!=="object")return;
  switch(d.type){
   case "chatBigResults": showResults(d);break;
   case "chatBigOpen":
    $("messages").replaceChildren();streaming=null;last="";
    $("compose").value="";
    for(const entry of d.messages||[]){message(entry.role,String(entry.text||""));if(entry.role==="assistant")last=entry.text;}
    setCopy();view("chat");$("compose").focus();break;
   case "chatBigWorkspace":
    chatScope=Object.hasOwn(targetScope,d.scope)?d.scope:"general";scope.value=chatScope;
    items=Array.isArray(d.attachments)?d.attachments:[];
    toggle.checked=Boolean(d.saving);tags.replaceChildren();
    for(const [index,name] of items.entries()){
     const b=el("button","chatbig-chip",name+" ×");b.type="button";b.title="Remove "+name;
     b.setAttribute("aria-label",b.title);
     b.addEventListener("click",()=>post("chatBigDrop",{index}));tags.append(b);
    }
    locks();break;
   case "busy": locks();if(!busy)indicator.textContent="";break;
   case "chatBigStage": indicator.textContent=String(d.text||"");break;
  }
 });
 post("chatBigReady");
})();
