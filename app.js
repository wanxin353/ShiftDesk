'use strict';
window.faults=[];
window.addEventListener('error',e=>{if(e.message)faults.push(e.message)});
const $=q=>document.querySelector(q), $$=q=>[...document.querySelectorAll(q)];
const esc=x=>String(x??'').replace(/[&<>'"]/g,t=>({'&':'&amp;','<':'&lt;','>':'&gt;',"'":'&#39;','"':'&quot;'}[t]));
const post=(op,id='')=>window.chrome.webview.postMessage({op,id});
const symbols={
 star:'M12 2L15 8.8 22 9.7 16.7 14.5 18.3 22 12 18 5.7 22 7.3 14.5 2 9.7 9 8.8Z',
 code:'M8 6L2 12 8 18M16 6L22 12 16 18M14 3L10 21',
 chat:'M3 4H21V17H10L5 21V17H3ZM8 9H16M8 13H13',
 games:'M7 6H17Q20 6 21 12L22 17Q21 21 18 18L15 15H9L6 18Q3 21 2 17L3 12Q4 6 7 6ZM6 11H10M8 9V13M16 12H16.15M18 10H18.15',
 music:'M9 17V5L21 3V15M9 8L21 6M9 17A3.5 3 0 1 1 2 17A3.5 3 0 1 1 9 17M21 15A3.5 3 0 1 1 14 15A3.5 3 0 1 1 21 15',
 folder:'M2 6Q2 4 4 4H9L12 7H20Q22 7 22 9V18Q22 20 20 20H4Q2 20 2 18ZM3 10H21',
 system:'M3 4H21V17H3ZM8 21H16M12 17V21',
 grid:'M3 3H10V10H3ZM14 3H21V10H14ZM3 14H10V21H3ZM14 14H21V21H14Z',
 list:'M3 5H5M3 12H5M3 19H5M9 5H21M9 12H21M9 19H21',
 settings:'M9.8 2H14.2L15 4.8 17.1 6 20 5.4 22 9.1 19.9 11.3V13L22 15 20 18.6 17 18 15 19.2 14.2 22H9.8L9 19.2 7 18 4 18.6 2 15 4.1 13V11L2 9 4 5.4 7 6 9 4.8ZM15.5 12A3.5 3.5 0 1 1 8.5 12A3.5 3.5 0 1 1 15.5 12',
 search:'M17.5 10.5A7 7 0 1 1 3.5 10.5A7 7 0 1 1 17.5 10.5M16 16L22 22',
 plus:'M4 12H20M12 4V20',next:'M9 5L16 12 9 19',back:'M21 12H3M10 5L3 12 10 19',up:'M6 14L12 8 18 14',down:'M6 10L12 16 18 10',
 min:'M4 12H20',size:'M4 4H20V20H4Z',quit:'M5 5L19 19M5 19L19 5',more:'M5 12H5.1M12 12H12.1M19 12H19.1',
 sound:'M3 9H7L12 5V19L7 15H3ZM16 8Q20 12 16 16M19 5Q25 12 19 19',mute:'M3 9H7L12 5V19L7 15H3ZM16 9L22 15M16 15L22 9',
 move:'M3 7H21L17 3M21 17H3L7 21',check:'M4 13L10 19 21 5',
 refresh:'M20 9A8.5 8.5 0 1 0 20 16M20 3V9H14',edit:'M4 16L17 3 21 7 8 20 3 21ZM14 6L18 10',minus:'M5 12H19',
 mouse:'M5 9A7 7 0 0 1 19 9V15A7 7 0 0 1 5 15ZM5 10H19M12 2V10',
 play:'M6 4L20 12 6 20Z',box:'M3 5H21V19H3ZM3 9H21',flash:'M14 2L3 14H10L8 22 21 9H14Z'
};
function svg(n){return '<svg class="ico" aria-hidden="true" viewBox="0 0 24 24"><path d="'+(symbols[n]||symbols.grid)+'"/></svg>'}
const btn=(op,text,icon,cls='btn',extra='')=>'<button type="button" data-op="'+op+'" class="'+cls+'" '+extra+'>'+(icon?svg(icon):'')+esc(text)+'</button>';
const mini=(op,icon,title,extra='')=>btn(op,'',icon,'mini','title="'+esc(title)+'" aria-label="'+esc(title)+'" '+extra);
const basePages=[
 ['fav','常用','star'],['dev','开发工具','code'],['work','沟通办公','chat'],['media','影音创作','music'],
 ['game','游戏娱乐','games'],['folders','文件夹','folder'],['system','系统工具','system'],['other','未分类','grid']
].map(([id,name,icon])=>({id,name,icon}));
const panels=[{id:'assign',name:'应用分配',icon:'move'},{id:'pages',name:'功能页面',icon:'grid'},{id:'options',name:'偏好设置',icon:'settings'}];
const defaults=['Visual Studio Code','CodeArts','STM32CubeMX','嘉立创EDA(专业版)','机械臂 · ESP32','esp32s3','微信','QQ','Microsoft Edge','网易云音乐','哔哩哔哩','文件资源管理器','ChatGPT','Microsoft Store','下载'];
function category(item){
 const s=item.name;
 if(defaults.includes(s))return 'fav';
 if(item.kind==='dir')return 'folders';
 if(/Steam|游戏|WeGame|Game[s ]|Epic |XBOX|Ubisoft|Rockstar|UU加速器|Fate Trigger|OpenUU/i.test(s))return 'game';
 if(/音乐|网易云|哔哩|剪映|PotPlayer|相机|画图|照片|播放器|电视|OBS |Clipchamp|Comfy|录音|Media Player|Photoshop|Adobe|Visualize|截图|标注/i.test(s))return 'media';
 if(/code|git |python|studio|Arduino|stm32|ST-LINK|terminal|终端|^WSL|^sql |SOLIDWORKS|CAD|EDA|Anaconda|DeepSeek|ollama|Uart|Etcher|PowerShell|Ubuntu|Jupyter|eDrawings|编程|设置向导|配置程序|模板编辑|GPUView|^IDLE/i.test(s))return 'dev';
 if(/微信|QQ|飞书|钉钉|网盘|Telegram|百度|豆包|千问|Claude|ChatGPT|邮箱|邮件|office|word|excel|powerpoint|Edge|Outlook|OneNote|OneDrive|Whiteboard|日记|便笺|日历|VocoType|Chrome|To Do|Sticky Notes|Access|Todo|WPS/i.test(s))return 'work';
 if(/windows|Microsoft|系统|管理器|设置|时钟|文件|联想|管家|ZIP|NVIDIA|设备|控制|笔记本|记事本|计算器|Disk|Tools|System|Config|Remote|Audio|Command|Regist|Character Map|Recovery|Task |Panel|Security|Driver|Manager|Computer|Services|Monitor|Firewall|Screen|Resource|Run$|Event View|助手|Clash|v2ray|ToDesk|Lenovo|提示|帮助|中心|天气|手机连接|^开始$/i.test(s))return 'system';
 return 'other'
}
const key='shift.pages.1';
let prefs={pages:basePages.slice(),map:{},order:{},last:'fav',list:false,reduce:false,minimize:false};
try{let v=JSON.parse(localStorage.getItem(key));if(v&&v.pages?.some(p=>p.id==='other')&&v.map&&v.order)Object.assign(prefs,v)}catch{}
let items=[],byId=new Map(),page=prefs.pages.some(p=>p.id===prefs.last)?prefs.last:prefs.pages[0].id;
let panel='',q='',filter='',active='',selected=new Set(),drag='',undo=null,loaded=false;
let timer,oldFocus,backStack=[],returnFocus=null;
const cut=createInkCut($('#stage')),media=matchMedia('(prefers-reduced-motion: reduce)');
const content=$('#content'),bar=$('#bar'),bottom=$('#bottom'),nav=$('#nav'),actions=$('#actions'),overlay=$('#overlay');
const curr=()=>prefs.pages.find(p=>p.id===page)||prefs.pages[0];
const assigned=i=>prefs.pages.some(p=>p.id===prefs.map[i.id])?prefs.map[i.id]:'other';
const titleOf=id=>prefs.pages.find(g=>g.id===id)?.name||'未分类';
const group=id=>items.filter(i=>assigned(i)===id);
const number=n=>String(n).padStart(2,'0');
function save(){
 try{localStorage.setItem(key,JSON.stringify(prefs))}catch{toast('无法保存布局，请检查本地空间')}
}
function toast(t,op){
 clearTimeout(timer);const e=$('#toast');
 e.innerHTML='<span>'+esc(t)+'</span>'+(op?btn(op,'撤销',null,'undo'):'');e.classList.add('on');
 timer=setTimeout(()=>e.classList.remove('on'),op?4600:2300);
}
function sound(id,gain=1){fx.play(id,gain)}
function transition(fn,back=false,type='slash'){
 if(cut.pending)cut.finish();
 if(prefs.reduce||media.matches){fn();sound(back?'release':'pick',.65);return}
 sound(back?'back':'turn');
 cut.play(()=>{fn();sound(back?'release':'land',.72)},{type,back,duration:back?200:292});
}
function updateClock(){
 const now=new Date();
 $('#clock b').textContent=number(now.getHours())+':'+number(now.getMinutes());
 $('#clock span').textContent=(now.getMonth()+1)+'月'+now.getDate()+'日  周'+'日一二三四五六'[now.getDay()];
}
function matches(i){
 const s=(i.name+' '+i.source+' '+titleOf(assigned(i))+' '+(i.kind==='dir'?'文件夹':'应用')+' '+(i.name==='微信'?'weixin wechat wx':i.name==='Visual Studio Code'?'vscode':i.name==='文件资源管理器'?'explorer':i.name==='网易云音乐'?'netease music':'')).toLowerCase();
 return q.toLowerCase().trim().split(/\s+/).every(w=>s.includes(w))
}
function ordered(id){
 const arr=group(id),order=prefs.order[id]||[],rank=i=>order.includes(i.id)?order.indexOf(i.id):order.length+(id==='fav'&&defaults.includes(i.name)?defaults.indexOf(i.name):1000);
 return arr.sort((a,b)=>rank(a)-rank(b)||a.name.localeCompare(b.name,'zh-Hans-CN',{numeric:true}));
}
function visible(){
 if(panel==='assign')return items.filter(i=>(!filter||assigned(i)===filter)&&matches(i)).sort((a,b)=>a.name.localeCompare(b.name,'zh-Hans-CN'));
 return q.trim()?items.filter(matches).sort((a,b)=>Number(a.kind==='dir')-Number(b.kind==='dir')||a.name.localeCompare(b.name,'zh-Hans-CN')):ordered(page)
}
function pic(i){
 if(i.kind==='dir')return '<span class="pic"><svg viewBox="0 0 64 60" aria-hidden="true"><path fill="#121116" d="M3 8H25L31 15H58V51H3Z"/><path fill="#ef1733" d="M6 11H24L30 18H55V45H6Z"/><path d="M9 21L53 15 57 44H9Z" fill="#fffbf0" stroke="#111" stroke-width="2.4"/><path d="M3 51L10 24H62L55 51Z" fill="#ffcf48" stroke="#121116" stroke-width="3"/><path d="M16 30H37L36 34H15Z"/></svg></span>';
 return '<span class="pic">'+svg('box')+'<img draggable="false" loading="lazy" src="icon/'+i.id+'" alt=""></span>'
}
document.addEventListener('load',e=>{if(e.target.matches?.('.pic img'))e.target.previousElementSibling.style.display='none'},true);
document.addEventListener('error',e=>{if(e.target.matches?.('.pic img'))e.target.style.display='none'},true);
function search(label){
 return '<label class="search">'+svg('search')+'<input type="text" autocomplete="off" autocapitalize="off" spellcheck="false" id="find" maxlength="90" placeholder="'+label+'" aria-label="'+label+'" value="'+esc(q)+'"><kbd>Ctrl K</kbd></label>'
}
function drawNav(){
 const scroll=nav.scrollTop;
 nav.innerHTML=(panel?panels:prefs.pages).map((p,n)=>'<button class="navitem '+(p.id===(panel||page)?'current':'')+'" data-tab="'+p.id+'" title="'+esc(p.name)+'" aria-current="'+(p.id===(panel||page)?'page':'false')+'">'+svg(p.icon)+'<span>'+esc(p.name)+'</span><b>'+number(panel?n+1:group(p.id).length)+'</b></button>').join('');
 nav.scrollTop=scroll;
 nav.querySelector('.current')?.scrollIntoView({block:'nearest'});
 $('#settings').innerHTML=panel?svg('back')+'返回桌面':svg('settings')+'设置'+svg('next');
 $('#settings').title=panel?'返回启动器':'应用分配与功能页面';
 $('#summary').innerHTML='<em></em>'+(panel?'设置':prefs.pages.length+' 个功能页　/　'+items.length+' 个入口');
 $('#keys').innerHTML='<span>'+svg('mouse')+' 左键 '+(panel?'选择':'打开')+'</span><span>'+svg('back')+' 右键 返回</span><span><kbd>Esc</kbd> 退出</span>';
}
function heading(){
 const p=panel?panels.find(x=>x.id===panel):curr();
 const idx=panel?panels.indexOf(p)+1:prefs.pages.indexOf(p)+1;
 const name=!panel&&q.trim()?'搜索结果':p.name;
 $('#title').innerHTML='<span class="index">'+(!panel&&q.trim()?svg('search'):number(idx))+'</span><h1 class="'+(name.length>6?'long':'')+'" title="'+esc(name)+'">'+esc(name)+'</h1>';
}
function draw(){
 document.body.classList.toggle('settings',!!panel);document.body.classList.toggle('reduce',prefs.reduce);
 drawNav();heading();
 actions.innerHTML=!panel?search('搜索入口')+btn('add','添加','plus','btn')+btn('layout','',prefs.list?'grid':'list','square','title="切换网格或列表" aria-label="切换布局"'):
 panel==='assign'?search('搜索应用和文件夹')+btn('refresh','重新扫描','refresh'):
 panel==='pages'?btn('new','新建页面','plus','btn red'):'';
 const input=$('#find');
 if(input){
   input.oninput=()=>{q=input.value;active='';heading();drawBody();};
 }
 content.scrollTop=0;drawBody();
}
function drawBody(){
 if(panel==='assign')drawAssign();
 else if(panel==='pages')drawPages();
 else if(panel==='options')drawOptions();
 else drawApps();
}
function drawApps(){
 const list=visible(),query=!!q.trim();
 if(!list.some(i=>i.id===active))active=list[0]?.id||'';
 const n=list.length;
 bar.innerHTML='<span>'+(query?'在全部功能页中找到 <strong>'+n+'</strong> 个结果':'<strong>'+n+'</strong> 个入口')+'</span>'+
 '<div class="group"><button class="line" id="fileLaunch" data-op="files" title="搜索本机文件和文件夹 · Ctrl+F">'+svg('search')+'<span>文件搜索</span><kbd>Ctrl F</kbd></button>'+
 (query?btn('clear','清除搜索','quit','line'):btn('assign','分配应用','move','line'))+'</div>';
 content.className=prefs.list?'list':'grid';
 content.innerHTML=list.map(i=>'<div role="button" tabindex="'+(active===i.id?'0':'-1')+'" class="tile '+(active===i.id?'active':'')+'" draggable="true" data-id="'+i.id+'" aria-label="打开 '+esc(i.name)+'" title="'+esc(i.name)+'">'+pic(i)+'<span class="appname">'+esc(i.name)+'</span>'+(prefs.list?'<span class="label">'+esc(titleOf(assigned(i)))+'</span><span class="label">'+esc(i.source)+'</span>':'')+
 '<button class="more" data-op="move" aria-label="分配 '+esc(i.name)+'" title="移动到其他功能页">'+svg('more')+'</button></div>').join('')||
 '<div class="empty">'+svg(query?'search':'grid')+'<b>'+(loaded?query?'没有匹配的入口':'此页尚未分配应用':'正在读取本机应用…')+'</b>'+(loaded?(query?btn('clear','清空搜索'):btn('assignAll','分配应用','move')):'')+'</div>';
 bottom.innerHTML='<b id="detail"></b><span class="meta">'+(query?'搜索范围为所有功能页':'拖动排序，或拖到左侧功能页')+'</span>';
 details();
}
function details(){
 const i=byId.get(active);
 let out=$('#detail');if(!out)return;
 out.innerHTML=i?svg('flash')+'<span class="ellipsis">'+esc(i.name)+'</span><span class="label">/　'+esc(q.trim()?titleOf(assigned(i)):i.source)+'</span>':'';
}
function focusApp(id,keyboard=false){
 if(id===active&&!keyboard)return;
 const node=content.querySelector('[data-id="'+id+'"]');if(!node)return;
 const last=content.querySelector('.active');
 if(last){last.classList.remove('active');last.tabIndex=-1;}
 active=id;node.classList.add('active');node.tabIndex=0;
 if(keyboard){node.focus({preventScroll:true});node.scrollIntoView({block:'nearest'})}
 details();if(keyboard)sound('pick',.26);
}

function drawAssign(){
 const list=visible();
 bar.innerHTML='<div class="group"><button class="filter" data-op="filter">'+esc(filter?titleOf(filter):'全部页面')+svg('down')+'</button><button class="line" data-op="all">'+(list.length&&list.every(i=>selected.has(i.id))?'取消全选':'全选本页')+'</button><span>'+list.length+' 项</span></div>'+btn('add','添加入口','plus','line');
 content.className='rows smallpic';
 content.innerHTML=list.map(i=>'<div class="entry '+(selected.has(i.id)?'chosen':'')+'" data-id="'+i.id+'"><button class="pickrow" data-op="select" aria-pressed="'+selected.has(i.id)+'"><span class="box">'+svg('check')+'</span>'+pic(i)+'<span class="ellipsis" title="'+esc(i.name)+'">'+esc(i.name)+'</span></button><span class="label">'+esc(i.source)+'</span><button class="target" data-op="move" title="分配到其他页面"><span class="ellipsis">'+esc(titleOf(assigned(i)))+'</span>'+svg('down')+'</button></div>').join('')||
 '<div class="empty"><b>没有匹配的入口</b>'+btn('clear','查看全部')+'</div>';
 bottom.innerHTML='<b>'+svg('check')+'已选择 '+selected.size+' 项</b><div class="group">'+(selected.size?btn('clearSelection','取消选择','','line'):'<span class="meta">点右侧页名可单独分配</span>')+btn('batch','移动到','move','btn red',selected.size?'':'disabled')+'</div>';
}
function drawPages(){
 bar.innerHTML='<span>按左侧顺序排列 · '+prefs.pages.length+' 页</span><span>调整后自动保存</span>';
 content.className='rows pages';
 content.innerHTML=prefs.pages.map((p,n)=>'<div class="entry" data-page="'+p.id+'"><b class="ordinal">'+number(n+1)+'</b>'+svg(p.icon)+'<strong class="ellipsis">'+esc(p.name)+'</strong><span class="label">'+group(p.id).length+' 项</span><div class="group">'+
 mini('pgUp','up','上移',n===0?'disabled':'')+mini('pgDown','down','下移',n===prefs.pages.length-1?'disabled':'')+
 mini('rename','edit','修改页面',p.id==='other'?'disabled':'')+mini('remove','minus','移除页面',p.id==='other'?'disabled':'')+'</div></div>').join('');
 bottom.innerHTML='<b>'+svg('grid')+'移除页面后，入口会回到「未分类」。</b><span class="meta">保留原文件和快捷方式</span>';
}
function drawOptions(){
 bar.innerHTML='<span>在这台电脑上生效</span>';
 content.className='rows prefs';
 const option=(op,n,d,on)=>'<button class="option" data-op="'+op+'" role="switch" aria-checked="'+on+'"><span><strong>'+n+'</strong><small>'+d+'</small></span><i></i></button>';
 content.innerHTML=option('audio','操作音效','翻页、返回和选择时播放简短提示音。',fx.enabled)+
 option('reduce','减少动态效果',media.matches?'已跟随 Windows 的减少动态效果偏好。':'关闭斜切转场与图标动效。',prefs.reduce||media.matches)+
 option('minimize','打开后最小化','启动应用或打开文件夹后收起 SHIFT!。',prefs.minimize)+
 option('layout','使用列表','显示每个入口所属的页面与来源。',prefs.list);
 bottom.innerHTML='<b>'+svg('system')+'仅调整启动器内部的显示方式</b>'+btn('full','切换全屏','size','line');
}
function remember(){return {panel,page,filter,q,active,y:content.scrollTop}}
function navigate(tab,back=false,reset=false){
 if(cut.pending)cut.finish();
 $('#toast').classList.remove('on');
 const toSettings=panels.some(a=>a.id===tab);
 if(!toSettings&&!prefs.pages.some(p=>p.id===tab))tab=prefs.pages[0].id;
 if(tab===(panel||page)&&!filter&&!q&&!reset)return;
 const before=remember();
 const type=toSettings===!!panel?'split':'slash';
 const wasSettings=!!panel;
 transition(()=>{
   if(!back&&!wasSettings){
     if(toSettings)returnFocus=before;
     else if(tab!==before.page){backStack.push(before);if(backStack.length>24)backStack.shift()}
   }
   if(toSettings){panel=tab;filter=reset===true?page:'';}
   else{page=tab;panel='';prefs.last=page;save()}
   if(!toSettings)filter='';
   active='';q='';selected.clear();
   if(wasSettings&&!panel&&returnFocus&&back){
    q=returnFocus.q;active=returnFocus.active;draw();content.scrollTop=returnFocus.y;returnFocus=null;
   }else draw();
 },back,type);
}
function back(){
 if(cut.pending){cut.cancel();sound('back',.57);return}
 if(!overlay.hidden){closeDialog();return}
 if(q){q='';draw();sound('back',.62);return}
 if(panel){
   if(panel!=='assign'){navigate('assign',true);return}
   navigate(page,true);return;
 }
 let prev=backStack.pop();
 while(prev&&!prefs.pages.some(p=>p.id===prev.page))prev=backStack.pop();
 if(prev){
   transition(()=>{page=prev.page;prefs.last=page;q=prev.q;active=prev.active;save();draw();content.scrollTop=prev.y;},true,'split');
 }else if(page!==prefs.pages[0].id)navigate(prefs.pages[0].id,true);
}
function dialog(title,html,after){
 oldFocus=document.activeElement;overlay.hidden=false;
 overlay.innerHTML='<section role="dialog" aria-modal="true" aria-labelledby="dialogTitle"><div class="modhead"><h2 id="dialogTitle">'+esc(title)+'</h2>'+mini('cancel','quit','关闭此面板')+'</div>'+html+'</section>';
 $('#sheet').inert=true;$('aside').inert=true;$('#runningDock').inert=true;
 if(after)after();else overlay.querySelector('button:not(.mini):not(:disabled)')?.focus();
 sound('open',.65)
}
function closeDialog(quiet=false){
 files.close();
 overlay.hidden=true;overlay.replaceChildren();$('#sheet').inert=false;$('aside').inert=false;$('#runningDock').inert=false;
 if(oldFocus?.isConnected)oldFocus.focus({preventScroll:true});
 if(!quiet)sound('close',.65);
}
function choose(ids,filtering=false){
 const item=ids.length===1?byId.get(ids[0]):null;
 const rows=(filtering?[{id:'',name:'全部页面',icon:'list'},...prefs.pages]:prefs.pages).map(p=>{
   const on=filtering?p.id===filter:ids.every(id=>assigned(byId.get(id))===p.id);
   return '<button class="choice '+(on?'on':'')+'" data-where="'+p.id+'" '+(!filtering&&on?'disabled':'')+'>'+svg(p.icon)+'<span class="ellipsis">'+esc(p.name)+'</span>'+(on?svg('check'):'')+'</button>';
 }).join('');
 dialog(filtering?'按功能页筛选':'移动到',(!filtering?'<p class="wrap">'+(item?esc(item.name):'已选择 '+ids.length+' 个入口')+'</p>':'')+
 '<div class="choices">'+rows+'</div>'+(item?'<div class="dialogactions">'+btn('first','移到页首','up','line')+(item.custom?btn('forget','从启动器移除','minus','line'):'')+'</div>':''));
 for(const el of overlay.querySelectorAll('[data-where]'))el.onclick=()=>{
   const dest=el.dataset.where;closeDialog(true);
   if(filtering){filter=dest;content.scrollTop=0;drawBody();sound('pick')}
   else changeGroup(ids,dest);
 };
 if(item){
   const first=overlay.querySelector('[data-op=first]');
   first.onclick=()=>{
      const id=assigned(item);
      snapshot();
      prefs.order[id]=[item.id,...ordered(id).filter(a=>a!==item).map(a=>a.id)];
      closeDialog(true);content.scrollTop=0;changed('已移到「'+titleOf(id)+'」页首');
   };
   const del=overlay.querySelector('[data-op=forget]');
   if(del)del.onclick=()=>{closeDialog(true);post('forget',item.id);toast('已从启动器移除，原文件保留')};
 }
}
function snapshot(){
 undo={prefs:JSON.stringify(prefs),page};
}
function changed(msg){
 save();selected.clear();drawNav();heading();drawBody();toast(msg,'undo');sound('land',.7);
}
function changeGroup(ids,dest){
 if(!prefs.pages.some(p=>p.id===dest))return;
 snapshot();
 let add=ids.filter(i=>prefs.map[i]!==dest);
 const target=ordered(dest).map(i=>i.id);
 for(const id of add)prefs.map[id]=dest;
 prefs.order[dest]=[...target,...add];
 active='';changed('已将 '+add.length+' 项移到「'+titleOf(dest)+'」');
}
function orderOn(id,to){
 if(id===to||q||!byId.has(to))return;
 const order=ordered(page).map(a=>a.id);
 const from=order.indexOf(id),pos=order.indexOf(to);
 if(pos<0||from<0)return;
 snapshot();order.splice(from,1);order.splice(pos,0,id);prefs.order[page]=order;active=id;
 changed('顺序已保存');
}
function editPage(id){
 const current=prefs.pages.find(p=>p.id===id);
 let icon=current?.icon||'grid';
 dialog(current?'修改功能页':'新建功能页','<form id="editForm"><label>页面名称<input id="pageName" type="text" autocomplete="off" maxlength="14" required placeholder="例如　硬件调试" value="'+esc(current?.name||'')+'"></label><label>页面图标</label><div id="symbols">'+['grid','star','folder','code','music','games','chat','flash','system','box','list','play'].map(s=>'<button type="button" data-icon="'+s+'" aria-label="'+s+'" class="'+(icon===s?'on':'')+'">'+svg(s)+'</button>').join('')+'</div><div class="dialogactions">'+btn('cancel','取消','','btn pale')+'<button type="submit" class="btn red">'+(current?'保存':'创建页面')+'</button></div></form>',()=>$('#pageName').select());
 for(const b of $$('[data-icon]'))b.onclick=()=>{icon=b.dataset.icon;$$('[data-icon]').forEach(e=>e.classList.toggle('on',e===b));sound('pick',.45)};
 $('#editForm').onsubmit=e=>{
  e.preventDefault();let name=$('#pageName').value.trim();
  if(!name||prefs.pages.some(p=>p.id!==id&&p.name.toLowerCase()===name.toLowerCase())){toast('请填写未使用的页面名称');return}
  snapshot();let uid=id;
  if(current)Object.assign(current,{name,icon});
  else{uid='p'+Date.now().toString(36);let idx=prefs.pages.findIndex(g=>g.id==='other');prefs.pages.splice(idx,0,{id:uid,name,icon})}
  closeDialog(true);changed(current?'页面已修改':'新页面已创建');
  document.querySelector('[data-page="'+uid+'"]')?.scrollIntoView({block:'nearest'})
 };
}
function removePage(id){
 if(id==='other')return;
 dialog('移除这个功能页？','<p class="wrap">「'+esc(titleOf(id))+'」里的 '+group(id).length+' 个入口将移到「未分类」。Windows 桌面和原文件保持原样。</p><div class="dialogactions">'+btn('cancel','取消','','btn pale')+btn('confirm','移除页面','','btn red')+'</div>');
 overlay.querySelector('[data-op=confirm]').onclick=()=>{
   snapshot();group(id).forEach(i=>prefs.map[i.id]='other');
   prefs.pages=prefs.pages.filter(a=>a.id!==id);delete prefs.order[id];
   if(page===id)page=prefs.pages[0].id;
   if(prefs.last===id)prefs.last=page;
   closeDialog(true);changed('页面已移除');
 };
}
function dialogAdd(){
 dialog('添加入口','<p>将已有应用或文件夹加入「'+esc(titleOf(filter||page))+'」。</p><div class="choices">'+btn('pick','选择应用','box','choice')+btn('folder','选择文件夹','folder','choice')+'</div><div class="dialogactions">'+btn('assignAll','从已有入口分配','move','line')+btn('refresh','重新扫描','refresh','line')+'</div>');
}

let pendingTarget='',lastLaunch=-1000;
function launch(id){
 if(!byId.has(id)||performance.now()-lastLaunch<450||panel||!overlay.hidden)return;
 lastLaunch=performance.now();sound('open',.75);
 post(prefs.minimize?'openMin':'open',id);
}
function action(op,id,pg){
 if(!op)return;
 if(op==='files'){files.show(q);return}
 if(['audio','reduce','minimize','layout'].includes(op)){
  if(op==='audio')$('#sound').click();
  else{
    const k=op==='layout'?'list':op;prefs[k]=!prefs[k];save();sound('pick',.48)
  }
  draw();return;
 }
 if(['min','size','full','quit','refresh','pick','folder'].includes(op)){
   if(!overlay.hidden)closeDialog(true);
   if(op==='refresh')toast('正在读取应用…');
   if(op==='pick'||op==='folder')pendingTarget=filter||page;
   post(op);return;
 }
 if(op==='assign'||op==='assignAll'){
   if(!overlay.hidden)closeDialog(true);
   if(panel==='assign'){filter='';q='';draw()}
   else navigate('assign',false,op==='assign');
 }else if(op==='clear'){q='';filter='';draw();sound('pick',.4)}
 else if(op==='add')dialogAdd();
 else if(op==='move')choose([id]);
 else if(op==='batch')choose([...selected]);
 else if(op==='filter')choose([],true);
 else if(op==='cancel')closeDialog();
 else if(op==='new')editPage();
 else if(op==='rename')editPage(pg);
 else if(op==='remove')removePage(pg);
 else if(op==='pgUp'||op==='pgDown'){
   const n=prefs.pages.findIndex(i=>i.id===pg),m=n+(op==='pgUp'?-1:1);
   if(m<0||m>=prefs.pages.length)return;
   snapshot();[prefs.pages[n],prefs.pages[m]]=[prefs.pages[m],prefs.pages[n]];changed('页面顺序已保存');
   document.querySelector('[data-page="'+pg+'"]')?.scrollIntoView({block:'nearest'});
 }else if(['all','select','clearSelection'].includes(op)){
   if(op==='select'){
    if(selected.has(id))selected.delete(id);else selected.add(id);
   }else if(op==='all'){
     const list=visible();let all=list.every(i=>selected.has(i.id));
     for(const i of list)if(all)selected.delete(i.id);else selected.add(i.id);
   }else selected.clear();
   sound('pick',.35);drawAssign();
 }else if(op==='undo'&&undo){
   prefs=JSON.parse(undo.prefs);page=undo.page;undo=null;selected.clear();filter='';save();draw();toast('已撤销');sound('back',.6);
 }
}
function receive(d){
 if(d.type==='showFiles'){files.show('');return}
 if(d.type.startsWith('file')){files.receive(d);return}
 if(d.type==='detached'){$('#runningDock').style.visibility=d.visible?'hidden':'';return}
 if(d.type==='runningList'){$('#taskList').click();return}
 if(d.type==='dockSound'){sound('pick',.75);return}
 if(d.type==='windows'||d.type==='display'){tasks.receive(d);return}
 if(d.type==='error'){toast(d.text);return}
 if(d.type==='opened'){if(!panel)toast('正在打开「'+d.name+'」');return}
 if(d.type!=='items')return;
 const first=!loaded;loaded=true;
 items=d.items.filter(i=>/^[0-9a-f]{24}$/.test(i.id));byId=new Map(items.map(i=>[i.id,i]));
 selected=new Set([...selected].filter(id=>byId.has(id)));
 for(const i of items)if(!prefs.pages.some(p=>p.id===prefs.map[i.id])){
   let id=category(i);
   prefs.map[i.id]=prefs.pages.some(p=>p.id===id)?id:'other';
 }
 if(d.newId&&pendingTarget&&byId.has(d.newId)){
   prefs.map[d.newId]=pendingTarget;
   prefs.order[pendingTarget]=[d.newId,...ordered(pendingTarget).map(i=>i.id).filter(x=>x!==d.newId)];
   toast('已添加到「'+titleOf(pendingTarget)+'」');pendingTarget='';q='';active=d.newId;
 }else if(!first&&d.newId===null)toast('已更新，共 '+items.length+' 项');
 save();draw();
}
function navigateSettings(){
 if(panel)navigate(page,true);
 else navigate('assign');
}
function moveFocus(key){
 const list=$$('.tile');if(!list.length)return;
 let n=list.findIndex(a=>a.dataset.id===active);
 const cols=Math.max(1,list.findIndex(a=>a.offsetTop!==list[0].offsetTop)<0?list.length:list.findIndex(a=>a.offsetTop!==list[0].offsetTop));
 let m=key==='ArrowDown'?cols:key==='ArrowUp'?-cols:key==='ArrowLeft'?-1:1;
 n=key==='Home'?0:key==='End'?list.length-1:Math.min(list.length-1,Math.max(0,n+m));
 focusApp(list[n].dataset.id,true);
}
document.addEventListener('keydown',e=>{
 const key=e.key;
 if(key==='Escape'){e.preventDefault();post('quit');return}
 if(e.isComposing)return;
 if(e.key==='F11'){e.preventDefault();if(!e.repeat)post('full');return}
 if(e.ctrlKey&&key.toLowerCase()==='f'&&!e.altKey){
    e.preventDefault();if(!e.repeat)files.show(panel?'':q);return;
 }
 if(files.keydown(e))return;
 if(tasks.keydown(e))return;
 if(!overlay.hidden){
    if(key==='Tab'){
      const controls=[...overlay.querySelectorAll('input,button:not(:disabled)')];
      if(!controls.length)return;
      const last=controls.at(-1);
      if(e.shiftKey&&document.activeElement===controls[0]){e.preventDefault();last.focus()}
      else if(!e.shiftKey&&document.activeElement===last){e.preventDefault();controls[0].focus()}
    }
    return
 }
 if(e.ctrlKey&&key.toLowerCase()==='k'){e.preventDefault();$('#find')?.select();return}
 if(e.altKey&&key==='ArrowLeft'){e.preventDefault();back();return}
 if(e.target.tagName==='INPUT'){
    if(key==='Enter'&&!panel&&!e.repeat){e.preventDefault();launch(active)}
    if(key==='ArrowDown'&&!panel&&active){e.preventDefault();focusApp(active,true)}
    return;
 }
 if(panel)return;
 if(e.ctrlKey||e.altKey||e.metaKey)return;
 if(key==='PageDown'||key==='PageUp'){
   e.preventDefault();if(e.repeat)return;
   const n=prefs.pages.indexOf(curr()),count=prefs.pages.length;
   navigate(prefs.pages[(n+(key==='PageDown'?1:-1)+count)%count].id);return;
 }
 if(['ArrowUp','ArrowDown','ArrowRight','ArrowLeft','Home','End'].includes(key)){e.preventDefault();moveFocus(key);return}
 if(e.target.closest?.('button'))return;
 if(key==='Enter'&&!e.repeat){e.preventDefault();launch(active)}
 else if(key===' '&&active){e.preventDefault();choose([active])}
 else if(/^[0-9a-zA-Z]$/.test(key)||key==='/'){
   const input=$('#find');if(input){e.preventDefault();input.focus();if(key!=='/'){input.value=key;input.dispatchEvent(new Event('input'))}}
 }
});
document.addEventListener('contextmenu',e=>{e.preventDefault();back()});
document.addEventListener('click',e=>{
 const t=e.target;
 if(t===overlay){closeDialog();return}
 const b=t.closest('button');
 if(b?.id==='sound'){if(panel==='options')drawOptions();return}
 if(['quit','size','min'].includes(b?.id)){post(b.id);return}
 if(!overlay.hidden&&!overlay.contains(t))return;
 if(b?.id==='settings'){navigateSettings();return}
 if(b?.id==='home'){navigate(prefs.pages[0].id,false,true);return}
 if(b?.dataset.tab){navigate(b.dataset.tab);return}
 const id=t.closest('[data-id]')?.dataset.id;
 if(b?.dataset.op){action(b.dataset.op,id,t.closest('[data-page]')?.dataset.page);return}
 if(t.closest('.tile')&&!drag){focusApp(id);launch(id)}
});
content.addEventListener('pointermove',e=>{
 if(panel||drag||e.pointerType==='touch')return;
 let id=e.target.closest('.tile')?.dataset.id;if(id&&id!==active)focusApp(id)
});
document.addEventListener('dragstart',e=>{
 const tile=e.target.closest('.tile');
 if(!tile||panel){e.preventDefault();return}
 drag=tile.dataset.id;e.dataTransfer.setData('text/plain',drag);e.dataTransfer.effectAllowed='move';tile.classList.add('held')
});
function dragEnd(){
 drag='';$$('.held,.drop,.dragover').forEach(t=>t.classList.remove('held','drop','dragover'));
}
document.addEventListener('dragend',dragEnd);
document.addEventListener('dragover',e=>{
 if(!drag)return;
 e.preventDefault();
 const tab=e.target.closest('[data-tab]'),tile=e.target.closest('.tile');
 $$('.drop,.dragover').forEach(t=>t.classList.remove('drop','dragover'));
 if(tab)tab.classList.add('drop');else if(tile&&!q)tile.classList.add('dragover');
 const rect=content.getBoundingClientRect();
 if(e.clientY<rect.top+28)content.scrollTop-=22;
 if(e.clientY>rect.bottom-28)content.scrollTop+=22;
 if(tab){const b=nav.getBoundingClientRect();if(e.clientY<b.top+20)nav.scrollTop-=20;if(e.clientY>b.bottom-20)nav.scrollTop+=20;}
});
document.addEventListener('drop',e=>{
 e.preventDefault();if(!drag)return;
 const before=drag;dragEnd();
 let dest=e.target.closest('[data-tab]')?.dataset.tab;
 if(dest&&dest!==assigned(byId.get(before)))changeGroup([before],dest);
 else if(!dest)orderOn(before,e.target.closest('.tile')?.dataset.id);
});
for(const id of ['min','size','quit'])$('#'+id).innerHTML=svg(id);
$('#sound').insertAdjacentHTML('afterbegin',svg('sound')+svg('mute'));
$('#sound span').hidden=true;
$('#handle').onmousedown=e=>{if(e.button===0)post('drag')};
$('#handle').ondblclick=()=>post('size');
media.addEventListener('change',()=>{if(media.matches)cut.finish();if(panel==='options')drawOptions()});
const files=createFileSearch();
const tasks=createTaskbar();
updateClock();setInterval(updateClock,5000);draw();
window.chrome.webview.addEventListener('message',e=>receive(e.data));post('ready');
