(()=>{
 const root=document.querySelector('#settings .workspace-card');
 const box=document.createElement('section');box.className='resource-big';
 box.innerHTML='<h3>Performance</h3><p>Models load on demand. Image workers exit after each job. Text models unload after 90 seconds idle, or 20 seconds in Gaming mode.</p><div class="resource-cards"><div><strong>GPU memory</strong><output id="wf-gpu">—</output></div><div><strong>System RAM</strong><output id="wf-ram">—</output></div></div><p id="wf-active" aria-live="polite"></p><label><input id="wf-gaming" type="checkbox"> Gaming mode</label><p class="resource-hint">Limits new jobs to two CPU threads and a 6 GiB image-engine budget. It does not cap other apps or system-wide GPU use.</p><div class="tool-buttons"><button type="button" class="secondary" id="wf-free">Free GPU</button><button type="button" class="secondary" id="wf-refresh">Refresh usage</button></div><p class="resource-hint">Free GPU stops the current image render and clears waiting image jobs.</p><p id="wf-state" role="status"></p>';
 root.after(box);
 const game=document.querySelector('#wf-gaming'),state=document.querySelector('#wf-state');
 game.addEventListener('change',()=>post('workflowGaming',{enabled:game.checked}));
 document.querySelector('#wf-free').addEventListener('click',()=>post('workflowFreeGpu'));
 const refresh=()=>post('workflowUsage');
 document.querySelector('#wf-refresh').addEventListener('click',refresh);
 document.querySelector('[data-view="settings"]').addEventListener('click',refresh);
 setInterval(()=>{if(!document.hidden&&!document.querySelector('#settings').hidden)refresh();},6000);
 bridge?.addEventListener('message',e=>{
  const d=e.data||{};
  if(d.type==='workflowPrefs')game.checked=!!d.gaming;
  if(d.type==='workflowResourceStatus')state.textContent=d.text;
  if(d.type==='workflowUsage'){
   document.querySelector('#wf-gpu').textContent=d.gpu;
   document.querySelector('#wf-ram').textContent=d.ram;
   document.querySelector('#wf-active').textContent=(d.rendering?'Image worker active':'Image worker idle')+' · '+(d.chat?'Text request in progress':'No text request running');
  }
 });
})();