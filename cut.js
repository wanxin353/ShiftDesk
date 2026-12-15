/* InkCut. Call on a positioned container with ink.css. Only switch views in commit(). */
(function (scope) {
  'use strict';
  // [hidden before, fully covered, hidden after]. Equal vertex counts for interpolation.
  const forms = {
    slash: [
      'polygon(-32% 0,-10% 0,-32% 100%,-32% 100%)',
      'polygon(-32% 0,132% 0,108% 100%,-32% 100%)',
      'polygon(132% 0,132% 0,108% 100%,108% 100%)'
    ],
    fold: [
      'polygon(0 -30%,100% -30%,100% -25%,0 -5%)',
      'polygon(0 -30%,100% -30%,100% 106%,0 126%)',
      'polygon(0 126%,100% 106%,100% 106%,0 126%)'
    ],
    iris:['circle(0% at 54% 48%)','circle(110% at 54% 48%)','circle(0% at 54% 48%)'],
    split:[
      'polygon(0 65%,100% 35%,100% 35%,0 65%)',
      'polygon(0 -2%,100% -2%,100% 102%,0 102%)',
      'polygon(0 35%,100% 65%,100% 65%,0 35%)'
    ]
  };

  scope.createInkCut = function createInkCut(host) {
    const cover = document.createElement('div');
    cover.className = 'ink-cut';
    cover.setAttribute('aria-hidden','true');
    cover.hidden = true;
    for(let i=0;i<3;i++) cover.append(document.createElement('i'));
    host.append(cover);
    let live = null;

    function cancel() {
      if (!live) return;
      const old = live;
      live = null;
      old.animations.forEach(a => a.cancel());
      cover.hidden = true;
    }
    function finish() {
      const job=live;
      if(!job) return;
      cancel();
      if(!job.committed) {
        job.committed=true;
        job.commit();
      }
    }
    async function play(commit, options={}) {
      cancel();
      const {type='slash',back=false,duration=330,rate=1,reduce=false} = options;
      const reduced = reduce || matchMedia('(prefers-reduced-motion: reduce)').matches;
      if (reduced || duration<=0 || !cover.animate || !CSS.supports('clip-path','circle(10%)')) {
        commit();
        return true;
      }
      const job = {animations:[],committed:false,commit};
      live = job;
      const shapes = Object.hasOwn(forms,type) ? forms[type] : forms.slash;
      const total = duration / Math.min(4,Math.max(.1,rate || 1));
      const start = back ? 2 : 0, end = back ? 0 : 2;
      async function phase(from,to,share,enter) {
        const layers = Array.from(cover.children);
        if(!enter) layers.reverse();
        const animations = layers.map((layer,i)=> layer.animate(
          [{clipPath:shapes[from]}, {clipPath:shapes[to]}],
          {fill:'both',duration:total*share*.76,delay:i*total*share*.12,
           easing:enter?'cubic-bezier(.45,0,.94,.58)':'cubic-bezier(.12,.65,.22,1)'}
        ));
        job.animations.push(...animations);
        await Promise.all(animations.map(a=>a.finished));
      }
      cover.hidden = false;
      try {
        await phase(start,1,.43,true);
        if (live!==job) return job.committed;
        job.committed = true;
        commit();
        if (live===job) await phase(1,end,.57,false);
        return true;
      } catch(error) {
        if (live!==job && error.name==='AbortError') return job.committed;
        throw error;
      } finally {
        if(live===job) cancel();
      }
    }
    return {play,cancel,finish,destroy(){cancel();cover.remove();},
      get busy(){return !!live;}, get pending(){return !!live && !live.committed;}};
  };
})(window);
