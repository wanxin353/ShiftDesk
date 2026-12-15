// Short, original, offline sound effects. The switch controls this page only.
 const fx=(()=>{
   const key='shift.fx.1',toggle=document.querySelector('#sound');
   const Context=window.AudioContext || window.webkitAudioContext;
   let ctx,master,enabled=true,token=0,lastTick=-100;
   const clips=new Map(),live=new Set();
   try{enabled=localStorage.getItem(key)!=='off'}catch{}
   function reflect(){
     toggle.setAttribute('aria-pressed',String(enabled));
     toggle.title=enabled?'音效已开启，点击静音':'音效已关闭，点击开启';
     toggle.setAttribute('aria-label',toggle.title);
   }
   function unavailable(){
     enabled=false;reflect();toggle.title='此浏览器无法使用音效';
     toggle.disabled=true;
   }
   function arm(){
     if(!enabled)return;
     try{
       if(!ctx||ctx.state==='closed'){
         ctx=new Context({latencyHint:'interactive'});
         master=ctx.createGain();master.gain.value=.45;master.connect(ctx.destination);
         clips.clear();
       }
       if(ctx.state!=='running')ctx.resume().catch(()=>{});
     }catch{unavailable()}
   }
   function synth(id){
     if(clips.has(id))return clips.get(id);
     const sr=ctx.sampleRate,tau=2*Math.PI;
     const times={turn:.271,back:.201,land:.132,release:.103,pick:.078,open:.163,close:.137,brush:.127};
     const buffer=ctx.createBuffer(1,Math.ceil(times[id]*sr),sr);
     const x=buffer.getChannelData(0);
     let seed=23913;
     const rand=()=>((seed=Math.imul(1664525,seed)+1013904223|0)>>>0)/2147483648-1;
     // A moving band of noise, modulated by short irregular creases.
     function paper(delay,len,from,to,amp){
       let lo=0,hi=0,texture=.8;
       for(let n=0,j=Math.round(delay*sr);n<len*sr&&j<x.length;n++,j++){
         const u=n/(len*sr),f=from*Math.pow(to/from,u),r=rand();
         if(n%97===0) texture=.83+.25*rand();
         hi+=(r-hi)*(1-Math.exp(-tau*f*1.95/sr));
         lo+=(r-lo)*(1-Math.exp(-tau*f*.44/sr));
         const env=Math.sin(Math.PI*u)**1.3;
         x[j]+=(hi-lo)*amp*env*texture*(.86+.14*Math.sin(48*u+11*u*u));
       }
     }
     function snap(delay,freq,amp){
       const start=Math.round(sr*delay);
       for(let j=start;j<x.length;j++){
         const t=(j-start)/sr;
         const pitch=tau*freq*(t+.0035*(1-Math.exp(-t*340)));
         const wood=Math.sin(pitch)+.47*Math.sin(pitch*2.32)+.17*Math.sin(pitch*4.23);
         const finger=rand()*.86*Math.exp(-t*315);
         x[j]+=amp*(finger+wood*Math.exp(-t*59))*(1-Math.exp(-t*4800));
       }
     }
     if(id==='turn'){
       snap(.001,475,.145);paper(.002,.178,570,5100,.98);
       paper(.031,.228,1250,310,.68);paper(.084,.066,1900,5900,.38);
     }else if(id==='back'){
       snap(.001,693,.11);paper(0,.178,5250,510,.95);paper(.02,.118,2350,310,.72);
     }else if(id==='land'){
       snap(0,158,.36);snap(.009,742,.13);paper(0,.043,5000,1050,.6);
     }else if(id==='release'){
       snap(0,269,.255);snap(.014,155,.15);paper(0,.033,3650,1150,.32);
     }else if(id==='pick'){
       snap(0,695,.19);snap(.006,378,.10);paper(0,.033,3700,870,.51);
     }else if(id==='brush'){
       paper(0,.119,620,3600,.65);snap(.046,242,.13);
     }else{
       const open=id==='open';
       paper(0,.119,open?900:3950,open?4900:650,.72);
       snap(.003,open?279:630,.175);snap(.046,open?648:260,.22);
     }
     for(let i=0;i<x.length;i++)x[i]=Math.tanh(x[i]*1.26)*Math.min(1,(x.length-i)/(sr*.009));
     clips.set(id,buffer);
     return buffer;
   }
   function hush(){
     token++;
     if(!ctx)return;
     const t=ctx.currentTime;
     for(const {node,amp} of live){
       amp.gain.cancelScheduledValues(t);
       amp.gain.setTargetAtTime(0,t,.003);
       node.stop(t+.016);
     }
     live.clear();
   }
   function play(id,volume=1){
     if(!enabled||document.hidden)return;
     if(id==='pick' && performance.now()-lastTick<56)return;
     if(id==='pick')lastTick=performance.now();
     if(!ctx)arm();
     if(!enabled||!ctx)return;
     if(!['land','release'].includes(id))hush();
     const current=token,requested=performance.now();
     function start(){
       if(!enabled||current!==token||document.hidden||performance.now()-requested>400)return;
       try{
         const node=ctx.createBufferSource(),amp=ctx.createGain();
         node.buffer=synth(id);
         amp.gain.value=volume;
         node.connect(amp);amp.connect(master);
         const voice={node,amp};live.add(voice);
         node.onended=()=>{live.delete(voice);node.disconnect();amp.disconnect()};
         node.start();
       }catch{unavailable()}
     }
     if(ctx.state==='running')start();
     else ctx.resume().then(start).catch(()=>{});
   }
   reflect();
   if(!Context)unavailable();
   toggle.onclick=()=>{
     enabled=!enabled;reflect();
     try{localStorage.setItem(key,enabled?'on':'off')}catch{}
     if(enabled){arm();play('open')}else hush();
   };
   function prime(e){
     if(e.isTrusted && !toggle.contains(e.target) && (!ctx||ctx.state!=='running'))arm();
   }
   for(const type of ['pointerdown','touchend','keydown'])document.addEventListener(type,prime,{capture:true,passive:true});
   document.addEventListener('visibilitychange',()=>{if(document.hidden)hush()});
   return {play,hush,get enabled(){return enabled},get ready(){return enabled && ctx?.state==='running'}};
 })();


