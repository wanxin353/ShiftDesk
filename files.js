'use strict';

function createFileSearch(){
 const docIcon='<svg viewBox="0 0 24 24" class="ico" aria-hidden="true"><path d="M4 2h10l6 6v14H4ZM14 2v6h6M8 13h8M8 17h6"/></svg>';
 const copyIcon='<svg viewBox="0 0 24 24" class="ico" aria-hidden="true"><path d="M8 8h13v13H8ZM3 16V3h13"/></svg>';
 const presets=[
   ['PDF 文档','*.pdf'],['办公文件','ext:doc;docx;xls;xlsx;ppt;pptx'],['图片','ext:png;jpg;jpeg;webp;gif'],
   ['源代码','ext:c;h;cpp;py;js;cs'],['压缩包','ext:zip;rar;7z'],['应用程序','*.exe']
 ];
 let serial=0,session=null;
 const format=n=>n.toLocaleString('zh-CN');
 function show(seed){
   if(session){session.input.select();return}
   if(!overlay.hidden){toast('请先关闭当前面板');return}
   dialog('文件搜索',
     '<div id="fileBox">'+
     '<div class="fileSearch">'+svg('search')+'<input id="fileInput" type="text" maxlength="320" aria-label="搜索本机文件和文件夹" placeholder="输入文件名、扩展名或路径" autocapitalize="off" autocomplete="off" spellcheck="false">'+
     '<button id="fileClear" class="mini" title="清空搜索" aria-label="清空搜索" hidden>'+svg('quit')+'</button></div>'+
     '<div class="fileTools"><div id="fileKinds" role="group" aria-label="结果类型">'+
     ['全部','文件','文件夹'].map((v,i)=>'<button data-kind="'+['all','file','folder'][i]+'" aria-pressed="'+(!i)+'">'+v+'</button>').join('')+
     '</div><select id="fileDrive" aria-label="磁盘范围"><option value="">所有磁盘</option></select>'+
     '<span id="fileCount" role="status"></span></div>'+
     '<div id="fileRows" tabindex="-1"></div>'+
     '<div class="fileFoot"><span id="indexState"></span><button id="reIndex" class="mini" title="重新扫描本机文件" aria-label="重新扫描文件">'+svg('refresh')+'</button>'+
     '<div class="filePages" hidden><button class="mini" id="filePrev" aria-label="上一页" title="上一页 · Page Up">'+svg('back')+'</button><strong id="filePage"></strong><button class="mini" id="fileNext" aria-label="下一页" title="下一页 · Page Down">'+svg('next')+'</button></div>'+
     '<span class="fileTips"><kbd>Enter</kbd> 打开　<kbd>Ctrl Enter</kbd> 定位</span></div></div>',
     ()=>$('#fileInput').focus());
   const s=session={input:$('#fileInput'),list:$('#fileRows'),kind:'all',page:0,pages:0,rows:[],active:0,busy:false,phase:'starting',query:'',drives:'',signature:''};
   s.input.value=seed||'';
   s.input.oninput=e=>{if(!e.isComposing)search()};
   s.input.oncompositionend=()=>search();
   $('#fileClear').onclick=()=>{s.input.value='';search();s.input.focus()};
   for(const b of $$('#fileKinds button'))b.onclick=()=>{
     s.kind=b.dataset.kind;
     for(const t of $$('#fileKinds button'))t.setAttribute('aria-pressed',String(t===b));
     search();s.input.focus();
   };
   $('#fileDrive').onchange=()=>{search();s.input.focus()};
   $('#reIndex').onclick=()=>{post('fileRefresh');$('#reIndex').disabled=true;notice('正在重新扫描…');s.input.focus()};
   $('#filePrev').onclick=()=>turn(-1);$('#fileNext').onclick=()=>turn(1);
   s.list.addEventListener('click',e=>{
      const preset=e.target.closest('[data-example]');
      if(preset){
         if(s.kind==='folder')$('#fileKinds [data-kind="all"]').click();
         s.input.value=presets[+preset.dataset.example][1];search();s.input.select();return;
      }
      const action=e.target.closest('[data-file]');
      if(!action)return;
      select(+action.closest('.fileRow').dataset.pos,false);take(action.dataset.file);
   });
   s.list.addEventListener('pointermove',e=>{
     if(e.movementX||e.movementY){
       const row=e.target.closest('.fileRow');if(row)select(+row.dataset.pos,false);
     }
   });
   s.list.addEventListener('focusin',e=>{
     const row=e.target.closest('.fileRow');if(row)select(+row.dataset.pos,false);
   });
   post('fileStart');search();s.input.select();
 }
 function close(){
    if(!session)return;
    clearTimeout(session.timer);clearTimeout(session.noteTimer);session=null;
    ++serial;post('fileStop');
 }
 function empty(){
    const s=session;
    s.list.innerHTML='<div class="fileExamples"><strong>按类型查找</strong><div>'+
      presets.map((p,i)=>'<button data-example="'+i+'"><i>'+['PDF','DOC','IMG','{ }','ZIP','EXE'][i]+'</i><span>'+p[0]+'<small>'+['.pdf','.docx  .xlsx  .pptx','.png  .jpg  .webp','.c  .h  .py  .js','.zip  .rar  .7z','.exe'][i]+'</small></span></button>').join('')+
      '</div><p>空格分隔多个关键词，用 <b>*</b> 匹配任意字符。也可以加上盘符缩小范围。</p>'+
      '<p><code>设计 *.pdf</code>　<code>D:\\项目</code>　<code>ext:c;h</code></p></div>';
 }
 function search(page=0,last=false){
    const s=session;
    clearTimeout(s.timer);const ticket=++serial;
    s.query=s.input.value.trim();s.busy=!!s.query;s.rows=[];s.page=page;s.active=0;s.signature='';s.last=last;s.deferred=null;
    $('#fileClear').hidden=!s.input.value;$('.filePages').hidden=true;
    $('#fileCount').textContent=s.busy?'搜索中…':'';
    s.list.scrollTop=0;s.list.replaceChildren();
    const request={text:s.query,serial:ticket,page,filter:s.kind,disk:$('#fileDrive').value};
    if(!s.query){post('fileQuery',JSON.stringify(request));empty();return}
    s.timer=setTimeout(()=>{if(ticket===serial)post('fileQuery',JSON.stringify(request))},65);
 }
 function turn(dir,last=false){
    const s=session;
    if(!s.busy&&s.page+dir>=0&&s.page+dir<s.pages){
       s.input.focus();search(s.page+dir,last);
    }
 }
 function select(index,scroll=true){
    const s=session;
    if(!s.rows[index])return;
    const old=s.list.children[s.active],now=s.list.children[index];
    if(old){old.classList.remove('current');old.firstElementChild.tabIndex=-1;}
    s.active=index;
    now.classList.add('current');now.firstElementChild.tabIndex=0;
    if(scroll)now.scrollIntoView({block:'nearest'});
 }
 function take(action){
   const s=session;
   if(!s||s.input.value.trim()!==s.query)return;
   if(s.busy){s.deferred={action,until:performance.now()+1300};return}
   const item=s.rows[s.active];if(!item)return;
   sound(action==='Open'?'open':'pick',.65);post('file'+action,item.id);
 }
 function state(){
   const s=session;
   if(!s||!s.status||s.note)return;
   const st=s.status;
   const msg=st.phase==='error'?'无法建立索引，点击重试':
     st.phase==='ready'?(st.watch?'部分目录需手动刷新':st.cache?'本次未保存缓存':'索引就绪'):
     st.phase==='loading'?'加载索引':st.phase==='checking'?'后台校验':st.phase==='saving'?'保存索引':'正在扫描';
   const node=$('#indexState');
   node.textContent=msg+' · '+format(st.total)+' 项';
   node.title='仅索引本机固定磁盘中的文件名和路径，跳过无权访问的目录及目录链接。';
   node.classList.toggle('done',st.phase==='ready'&&!st.watch);
   $('#reIndex').disabled=!['ready','error'].includes(st.phase);
   if(s.query&&!s.rows.length&&!s.busy&&$('#fileMissing'))
      $('#fileMissing').textContent=st.phase==='ready'?'没有匹配的文件或文件夹':st.phase==='error'?'索引不可用，请重新扫描':'当前未找到匹配，索引仍在更新…';
 }
 function notice(text){
    const s=session;clearTimeout(s.noteTimer);s.note=true;
    $('#indexState').textContent=text;
    s.noteTimer=setTimeout(()=>{s.note=false;state()},1600);
 }
 function marked(name,query){
   const key=query.split(/\s+/).map(w=>w.replace(/["*?]/g,'')).find(w=>w&&!w.includes(':')&&!w.includes('\\'));
   const at=key?name.toLowerCase().indexOf(key.toLowerCase()):-1;
   return at<0?esc(name):esc(name.slice(0,at))+'<mark>'+esc(name.slice(at,at+key.length))+'</mark>'+esc(name.slice(at+key.length));
 }
 function result(w,i){
   const ext=w.name.includes('.')?w.name.split('.').pop().slice(0,5).toUpperCase():'';
   const badge=w.folder?svg('folder'):ext&&/^[A-Z0-9]+$/.test(ext)?'<b>'+ext+'</b>':docIcon;
   return '<div class="fileRow" data-pos="'+i+'">'+
     '<button class="fileOpen" data-file="Open" tabindex="-1" title="'+esc(w.parent+w.name)+'">'+
     '<span class="fileBadge '+(w.folder?'isFolder':'')+'">'+badge+'</span>'+
     '<span class="fileText"><b class="ellipsis" dir="auto">'+marked(w.name,session.query)+'</b><span class="ellipsis">'+esc(w.parent)+'</span></span></button>'+
     '<button class="mini" data-file="Locate" title="在文件资源管理器中定位 · Ctrl+Enter" aria-label="定位文件" tabindex="-1">'+svg('folder')+'</button>'+
     '<button class="mini" data-file="Copy" title="复制路径 · Ctrl+Shift+C" aria-label="复制路径" tabindex="-1">'+copyIcon+'</button></div>';
 }
 function receive(d){
   const s=session;if(!s)return;
   if(d.type==='fileCopied'){notice('已复制完整路径');return}
   if(d.type==='fileStatus'){
      s.phase=d.phase;s.status=d;
      if(s.drives!==d.drives.join('|')){
        s.drives=d.drives.join('|');
        const select=$('#fileDrive'),old=select.value;
        select.options.length=1;
        for(const drive of d.drives)select.add(new Option(drive,drive));
        select.value=d.drives.includes(old)?old:'';
      }
      state();return;
   }
   if(d.type!=='fileResults'||d.serial!==serial||!s.query)return;
   s.busy=false;
   const old=s.rows[s.active];
   const signature=JSON.stringify(d.items.map(f=>[f.parent,f.name,f.folder]));
   s.page=d.page;s.pages=Math.ceil(d.total/d.size);s.rows=d.items;
   $('#fileCount').textContent=d.error?'搜索失败':format(d.total)+' 个结果';
   $('.filePages').hidden=s.pages<2;$('#filePage').textContent=(s.page+1)+' / '+format(s.pages);
   $('#filePrev').disabled=s.page===0;$('#fileNext').disabled=s.page+1>=s.pages;
   if(!s.rows.length){
      s.list.innerHTML='<div class="empty">'+svg('search')+(d.error?'<b>搜索失败，请换个关键词重试</b>':'<b id="fileMissing"></b>')+'</div>';
      state();
   }else if(s.signature!==signature){
      const focused=s.list.contains(document.activeElement);
      const prior=old?s.rows.findIndex(w=>w.name===old.name&&w.parent===old.parent):-1;
      s.list.innerHTML=s.rows.map(result).join('');
      select(s.last?s.rows.length-1:Math.max(0,prior),!old||focused);
      if(focused)s.list.children[s.active].firstElementChild.focus({preventScroll:true});
   }
   s.signature=signature;s.last=false;
   const task=s.deferred;s.deferred=null;
   if(task&&task.until>performance.now()&&s.rows.length)take(task.action);
 }
 function keydown(e){
   const s=session;if(!s)return false;
   if(e.key==='Tab')return false;
   if(e.target.tagName==='SELECT')return true;
   if(e.ctrlKey&&e.shiftKey&&e.key.toLowerCase()==='c'){e.preventDefault();take('Copy');return true}
   if(e.target!==s.input&&!e.target.closest('.fileRow'))return true;
   if(e.key==='Enter'){
     e.preventDefault();if(!e.repeat)take(e.ctrlKey?'Locate':'Open');
   }else if(e.key==='ArrowDown'||e.key==='ArrowUp'){
     e.preventDefault();
     const dir=e.key==='ArrowDown'?1:-1,next=s.active+dir;
     if(next<0||next>=s.rows.length)turn(dir,dir<0);else{
        if(e.target!==s.input)s.input.focus({preventScroll:true});
        select(next);
     }
   }else if(e.key==='PageDown'||e.key==='PageUp'){
     e.preventDefault();turn(e.key==='PageDown'?1:-1);
   }
   return true;
 }
 return {show,close,receive,keydown};
}
