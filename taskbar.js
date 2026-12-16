'use strict';

// Window IDs are short-lived native tokens. Titles stay in the DOM as text.
// Never rebuild the launcher or persist any window state during a refresh.
function createTaskbar(compact=false){
 const $=q=>document.querySelector(q);
 const send=(op,id='')=>window.chrome.webview.postMessage({op,id});
 const dock=$('#runningDock');
 dock.innerHTML=`
    <button id="dockHome" title="返回 SHIFT! 桌面" aria-label="返回 SHIFT! 桌面">SHIFT<span>!</span></button>
    <button id="taskList" title="查看全部窗口" aria-haspopup="dialog">
      <svg viewBox="0 0 24 24" class="ico" aria-hidden="true"><path d="M3 7H17V20H3ZM8 3H21V15M6 11H14"/></svg>
      <span>运行中</span><b id="taskCount">00</b>
      <svg viewBox="0 0 16 16" class="ico expand" aria-hidden="true"><path d="M3 10L8 5 13 10"/></svg>
    </button>
    <div id="runningStrip">
      <button id="taskPrev" aria-label="向左滚动任务栏" hidden>‹</button>
      <div id="taskItems" role="group" aria-label="点击切换窗口"></div>
      <span id="noTasks">正在读取窗口…</span>
      <button id="taskNext" aria-label="向右滚动任务栏" hidden>›</button>
    </div>
    <button id="dockMode" title="退出全屏，显示 Windows 任务栏"><kbd>F11</kbd><span>退出全屏</span></button>`;
 const strip=$('#runningStrip'), rail=$('#taskItems');
 const all=$('#taskList'), prev=$('#taskPrev'), next=$('#taskNext'), empty=$('#noTasks');
 let windows=[],failed=false,refreshFrame=0;

 function arrows(){
   prev.disabled=rail.scrollLeft<1;
   next.disabled=rail.scrollLeft+rail.clientWidth>=rail.scrollWidth-1;
 }
 function fit(){
   if(dock.hidden)return;
   // Measure the entire strip so the arrows cannot cause a persistent overflow.
   const more=rail.scrollWidth>strip.clientWidth+1;
   prev.hidden=next.hidden=!more;
   arrows();
 }
 function markSize(){
   cancelAnimationFrame(refreshFrame);
   refreshFrame=requestAnimationFrame(fit);
 }
 function switchTo(id){
   if(!windows.some(w=>w.id===id))return;
   if($('#windowPicker'))closeDialog(true);
   if(!compact)sound('pick',.75);
   send('switch',id);
 }
 function windowButton(w){
   const b=document.createElement('button');
   b.type='button';b.dataset.windowId=w.id;b.className='running';
   b.innerHTML='<span class="taskIcon"><svg viewBox="0 0 24 24" class="ico" aria-hidden="true"><path d="M3 4H21V17H3ZM8 21H16M12 17V21"/></svg></span><span class="taskTitle" dir="auto"></span><span class="taskState"></span>';
   const img=new Image();
   img.alt='';img.draggable=false;
   img.onload=()=>img.parentElement?.classList.add('hasIcon');
   img.onerror=()=>img.remove();
   b.firstElementChild.append(img);
   img.src='window-icon/'+w.id;
   b.onclick=()=>switchTo(w.id);
   return b;
 }
 function sync(container,list){
   const ids=new Set(list.map(w=>w.id));
   for(const node of [...container.children])if(!ids.has(node.dataset.windowId))node.remove();
   list.forEach((w,n)=>{
     let b=container.children[n];
     if(!b||b.dataset.windowId!==w.id){
       const current=container.querySelector('[data-window-id="'+w.id+'"]')||windowButton(w);
       container.insertBefore(current,b||null);b=current;
     }
     const label=(w.minimized?'还原窗口 · ':'切换窗口 · ')+w.title;
     if(b.title===label)return;
     b.title=label;b.setAttribute('aria-label',label);
     b.classList.toggle('minimized',w.minimized);
     b.querySelector('.taskTitle').textContent=w.title;
     b.querySelector('.taskState').textContent=w.minimized?'已最小化':'';
   });
 }
 function filterList(){
   const box=$('#windowPicker');
   if(!box)return;
   const query=$('#windowQuery').value.trim().toLocaleLowerCase();
   const results=windows.filter(w=>w.title.toLocaleLowerCase().includes(query));
   sync(box,results);
   $('#windowHint').textContent=results.length?'':query?'没有匹配的窗口':'暂无其他窗口';
 }
 function showList(){
   if(!overlay.hidden||dock.hidden)return;
   dialog('正在运行的窗口',
     '<label class="search">'+svg('search')+'<input id="windowQuery" autocomplete="off" placeholder="按窗口标题查找" aria-label="搜索正在运行的窗口"></label>'+
     '<div id="windowPicker"></div><div id="windowHint"></div>',()=>$('#windowQuery').focus());
   $('#windowQuery').oninput=filterList;
   filterList();
 }
 function keydown(e){
   const inList=$('#windowPicker');
   if(!inList&&(!dock.contains(e.target)||dock.hidden))return false;
   const input=$('#windowQuery');
   if(input&&e.target===input&&e.key==='Enter'){
     e.preventDefault();if(!e.repeat)inList.querySelector('button')?.click();return true;
   }
   if(input&&e.target===input&&e.key!=='ArrowDown'&&e.key!=='ArrowUp')return false;
   const buttons=[...(inList||rail).querySelectorAll('.running')];
   const pos=buttons.indexOf(e.target);
   if(e.key==='Tab')return false;
   if(['ArrowRight','ArrowDown','ArrowLeft','ArrowUp','Home','End'].includes(e.key)){
     e.preventDefault();
     const dir=e.key==='ArrowRight'||e.key==='ArrowDown'?1:-1;
     if(input&&pos===0&&dir<0&&e.key!=='Home'&&e.key!=='End')input.focus();
     else if(buttons.length){
       const idx=e.key==='Home'?0:e.key==='End'?buttons.length-1:
          pos===-1?(dir>0?0:buttons.length-1):(pos+dir+buttons.length)%buttons.length;
       buttons[idx].focus();
       buttons[idx].scrollIntoView({block:'nearest',inline:'nearest'});
     }
     return true;
   }
   // A native button handles Space and Enter. Keep grid shortcuts out of the dock.
   return !inList&&!e.ctrlKey&&!e.altKey;
 }
 function receive(data){
   if(data.type==='display'){
     dock.hidden=!data.full;
     document.body.classList.toggle('withTasks',data.full);
     if(!data.full&&$('#windowPicker'))closeDialog(true);
     windows=[];failed=false;rail.replaceChildren();
     empty.hidden=false;empty.textContent='正在读取窗口…';
     $('#taskCount').textContent='00';prev.hidden=next.hidden=true;
     all.disabled=true;
     return;
   }
   if(dock.hidden)return;
   if(data.type==='active'){
     for(const btn of rail.children){
       const current=btn.dataset.windowId===data.id;
       btn.toggleAttribute('data-current',current);
       if(current){
         btn.setAttribute('aria-current','true');
         btn.scrollIntoView({block:'nearest',inline:'nearest'});
       }else btn.removeAttribute('aria-current');
     }
     return;
   }
   if(data.type==='error'){
     const note=$('#dockError');
     note.textContent=data.text;note.hidden=false;
     clearTimeout(errorTimer);
     errorTimer=setTimeout(()=>note.hidden=true,2800);
     return;
   }
   windows=data.windows.filter(w=>/^[a-f0-9]{32}$/.test(w.id));
   failed=!!data.error;
   $('#taskCount').textContent=String(windows.length).padStart(2,'0');
   all.disabled=!windows.length;
   all.setAttribute('aria-label','查看全部 '+windows.length+' 个运行窗口');
   empty.hidden=windows.length>0;
   empty.textContent=failed?'读取窗口失败，正在重试':'暂无其他窗口';
   sync(rail,windows);
   filterList();markSize();
 }
 let errorTimer;
 if(compact){
   $('#dockHome').onclick=()=>send('home');
   $('#dockHome').insertAdjacentHTML('afterend','<button id="dockSearch" title="搜索本机文件" aria-label="文件搜索"><svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="10" r="6.8"/><path d="M15 15L22 22"/></svg></button>');
   $('#dockSearch').onclick=()=>send('files');
   dock.insertAdjacentHTML('beforeend','<span id="dockError" hidden role="status"></span>');
   const mode=$('#dockMode');
   mode.title='退出 SHIFT! 全屏，恢复 Windows 任务栏';
   mode.setAttribute('aria-label',mode.title);
   mode.innerHTML='<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><path d="M3 4H21V20H3ZM3 15H21M6 17.5H9M17 17.5H18"/></svg><span>系统栏</span>';
   all.onclick=()=>send('list');
   document.addEventListener('contextmenu',e=>{e.preventDefault();send('home')});
   document.addEventListener('keydown',e=>{
     if(e.key==='Escape'||e.key==='F11'){
       e.preventDefault();if(!e.repeat)send(e.key==='Escape'?'quit':'full');
     }else keydown(e);
   });
 }else all.onclick=showList;
 $('#dockMode').onclick=()=>send('full');
 prev.onclick=()=>rail.scrollBy({left:-Math.max(150,rail.clientWidth*.78)});
 next.onclick=()=>rail.scrollBy({left:Math.max(150,rail.clientWidth*.78)});
 rail.addEventListener('scroll',arrows,{passive:true});
 rail.addEventListener('wheel',e=>{
   if(rail.scrollWidth<=rail.clientWidth||e.ctrlKey)return;
   e.preventDefault();
   const delta=Math.abs(e.deltaX)>Math.abs(e.deltaY)?e.deltaX:e.deltaY;
   rail.scrollLeft+=delta*(e.deltaMode===1?36:1);
 },{passive:false});
 new ResizeObserver(markSize).observe(strip);
 return {receive,keydown};
}

if(document.body.classList.contains('compact')){
 const bar=createTaskbar(true);
 window.chrome.webview.addEventListener('message',e=>bar.receive(e.data));
 window.chrome.webview.postMessage({op:'ready'});
}
