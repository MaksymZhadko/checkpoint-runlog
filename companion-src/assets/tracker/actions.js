'use strict';
const dialog=el('modal');
function closeDialog(){if(dialog.open)dialog.close();pendingBackup=null}
function openDialog(title,content){
  dialog.innerHTML=`<div class="modal-head"><h2 id="dialog-title">${esc(title)}</h2>${iconButton('dismiss','Close dialog','x')}</div><div class="modal-body">${content}</div>`;
  dialog.setAttribute('aria-labelledby','dialog-title');
  dialog.dataset.game=current().id;
  if(!dialog.open)dialog.showModal();
  (dialog.querySelector('input:not([type="hidden"]), textarea, select') || dialog.querySelector('button'))?.focus();
}
function field(label,name,value='',options={}){
  const attrs=`name="${name}" id="field-${name}" ${options.required?'required':''} maxlength="${options.long?8000:150}" ${options.placeholder?`placeholder="${esc(options.placeholder)}"`:''}`;
  const control=options.choices?`<select ${attrs}>${options.choices.map(v=>`<option ${v===value?'selected':''}>${esc(v)}</option>`).join('')}</select>`:options.long?`<textarea ${attrs}>${esc(value)}</textarea>`:`<input ${attrs} value="${esc(value)}">`;
  return `<label class="field">${esc(label)}${control}</label>`;
}
function formDialog(kind,title,fields,label='Save',id=''){
  openDialog(title,`<form data-form="${kind}" data-id="${esc(id)}">${fields}<p class="form-error" role="alert"></p><div class="modal-actions">${btn('dismiss','Cancel','muted')}<button class="btn primary" type="submit">${esc(label)}</button></div></form>`)
}
function guide(g,id){
  const a=g.achievements.find(x=>x.id===id);if(!a)return;
  const done=g.unlocked.includes(a.id),custom=!SEEDS.find(s=>s.id===g.id)?.achievements.some(s=>s.id===a.id);
  openDialog(a.title,`<div class="guide-kicker">${esc(g.name)}${a.chapter?' · '+esc(a.chapter):''}</div><p>${esc(a.description)}</p>${a.steps.length?`<ol class="guide-steps">${a.steps.map(s=>`<li>${esc(s)}</li>`).join('')}</ol>`:''}
    <div class="guide-links">${a.source?`<a class="text-link" href="${esc(a.source)}" target="_blank" rel="noopener noreferrer">Guide source ${icon('external',13)}</a>`:''}${custom?btn('achievement-edit','Edit guide','muted','edit',`data-id="${esc(id)}"`):''}</div>
    <div class="modal-actions">${btn('toggle-unlock',done?'Mark as locked':'Mark as unlocked',done?'secondary':'primary',done?'reset':'check',`data-id="${esc(id)}"`)}</div>`);
}
function achievementForm(g,id){
  const a=g.achievements.find(x=>x.id===id);
  formDialog('achievement',a?'Edit achievement':'Add achievement',field('Achievement name','title',a?.title,{required:true})+field('Unlock condition','description',a?.description,{required:true})+field('Chapter or location','chapter',a?.chapter)+field('Guide steps · one per line','steps',a?.steps?.join('\n'),{long:true,placeholder:'Write the steps you want to follow.'})+(typeof trackerCategoryFields==='function'?trackerCategoryFields(a?.categoryIds||[],a?.hidden===true):''),a?'Save changes':'Add achievement',id);
}
function challengeForm(g,id){
  const c=g.challenges.find(x=>x.id===id);
  formDialog('challenge',c?'Edit challenge':'New challenge',field('Challenge name','title',c?.title,{required:true})+field('Rules and completion condition','rules',c?.rules,{required:true,long:true,placeholder:'What makes this run count?'})+field('Difficulty','level',c?.level||'Normal',{choices:['Easy','Normal','Hard','Extreme']}),c?'Save changes':'Create challenge',id);
}
function requestConfirm(action,title,body,label){
  openDialog(title,`<p>${esc(body)}</p><div class="modal-actions">${btn('dismiss','Cancel','muted')}${btn(action,label,'primary')}</div>`);
}
function exportJSON(raw){
  const blob=new Blob([raw],{type:'application/json'}),anchor=document.createElement('a'),url=URL.createObjectURL(blob);
  anchor.href=url;anchor.download='checkpoint-backup-'+new Date().toISOString().slice(0,10)+'.json';document.body.append(anchor);anchor.click();anchor.remove();setTimeout(()=>URL.revokeObjectURL(url),5000)
}
function doAction(action,id='',value=''){
  const g=current(),c=g.clock;
  if(dialog.open && dialog.dataset.game!==g.id && action!=='dismiss'){closeDialog();return}
  if(typeof handleSpeedrunAction==='function'&&handleSpeedrunAction(action,id,value))return;
  if(typeof handleChallengeAction==='function'&&handleChallengeAction(action,id,value))return;
  switch(action){
    case 'dismiss':closeDialog();break;
    case 'menu':menuOpen=!menuOpen;render();break;
    case 'prev-game':case 'next-game':{
      const i=state.games.indexOf(g),d=action==='next-game'?1:-1;
      setGame(state.games[(i+d+state.games.length)%state.games.length].id);break}
    case 'new-game':formDialog('game','Add a game',field('Game title','name','',{required:true,placeholder:'Game name'})+`<div class="field-row">${field('Platform','platform','PC',{required:true})}${field('Genre','genre')}</div>`+field('Campaign milestones · one per line','chapters','',{long:true,placeholder:'Optional chapters or checkpoints'}),'Add game');break;
    case 'add-milestone':formDialog('milestone','Add a milestone',field('Milestone name','name','',{required:true,placeholder:'Chapter, boss, or objective'}),'Add milestone');break;
    case 'guide':guide(g,id);break;
    case 'new-achievement':achievementForm(g,'');break;
    case 'achievement-edit':achievementForm(g,id);break;
    case 'toggle-unlock':{
      const idx=g.unlocked.indexOf(id);
      if(idx>=0)g.unlocked.splice(idx,1);else if(g.achievements.some(a=>a.id===id))g.unlocked.push(id);
      save();closeDialog();render();toast(idx>=0?'Achievement marked as locked.':'Achievement unlocked.');break}
    case 'filter':filter=value;render();break;
    case 'challenge-create':challengeForm(g,'');break;
    case 'challenge-edit':challengeForm(g,id);break;
    case 'challenge-reset':case 'challenge-status':{
      const entry=g.challenges.find(x=>x.id===id);if(!entry)break;
      entry.status=action==='challenge-reset'?'Ready':entry.status==='Active'?'Completed':'Active';
      save();render();toast('Challenge '+entry.status.toLowerCase()+'.');break}
    case 'start-run':if(typeof beforeBrowserRun==='function')beforeBrowserRun(g);RunClock.start(c);if(typeof afterBrowserRunStart==='function')afterBrowserRunStart(g);save();render();break;
    case 'pause-run':RunClock.pause(c);save();render();break;
    case 'split-run':{const split=RunClock.split(c);if(split){if(typeof recordBrowserCheckpoint==='function')recordBrowserCheckpoint(g,split);save();render();toast('Split recorded.')}break;}
    case 'finish-run':{const before=c.splits.length,record=RunClock.finish(c);if(record){if(c.splits.length>before&&typeof recordBrowserCheckpoint==='function')recordBrowserCheckpoint(g,c.splits.at(-1));record.category=g.category;if(typeof afterBrowserFinish==='function')afterBrowserFinish(g,record);save();render();toast('Finished run saved.')}break}
    case 'reset-run':requestConfirm('confirm-reset','Reset this attempt?','Reset the current timer and its splits. Previous completed runs stay in your history.','Reset attempt');break;
    case 'confirm-reset':if(typeof ChallengeEngine!=='undefined'&&g.challengeWorkspace){const attempt=ChallengeEngine.current(g.challengeWorkspace);if(attempt?.runId===c.attemptId&&ChallengeEngine.isOpen(attempt))ChallengeEngine.cancel(g.challengeWorkspace);}RunClock.reset(c);save();closeDialog();render();break;
    case 'timer-setup':if(!['idle','finished'].includes(c.status))break;
      formDialog('route','Run setup',field('Run category','category',g.category,{required:true,placeholder:'Any%, 100%, or a custom category'})+field('Timing method','timingMethod',RunClock.method(c),{choices:RunClock.methods})+field('Split names · one per line','route',c.route.join('\n'),{long:true,placeholder:'Leave blank to record splits freely.'})+'<p>Real time continues through practice pauses. Active time excludes those pauses. Game time requires a compatible desktop adapter.</p>','Save setup');break;
    case 'export':exportJSON(JSON.stringify(state,null,2));break;
    case 'export-original':try{const raw=localStorage.getItem(STORE_KEY);if(raw)exportJSON(raw);else toast('No previous backup found.')}catch{toast('Stored data is unavailable.')}break;
    case 'import':el('restore-file')?.click();break;
    case 'confirm-restore':{
      if(!pendingBackup)break;
      try{localStorage.setItem(STORE_KEY,JSON.stringify(pendingBackup));}
      catch{toast('Browser storage is full or unavailable. Your current workspace was kept. Try restoring again after freeing space.');break;}
      state=pendingBackup;saveAllowed=true;storeError='';closeDialog();go('dashboard');toast('Workspace restored.');break;
    }
  }
}
document.addEventListener('click',event=>{
  if(event.target.closest('.skip')){event.preventDefault();el('main').focus();return}
  const action=event.target.closest('[data-action]');
  if(action){event.preventDefault();doAction(action.dataset.action,action.dataset.id,action.dataset.value)}
});
document.addEventListener('submit',event=>{
  const form=event.target;if(!form.dataset.form)return;event.preventDefault();
  const g=current();if(dialog.dataset.game!==g.id){closeDialog();return}
  const data=new FormData(form),v=key=>String(data.get(key)||'').trim(),lines=key=>v(key).split(/\r?\n/).map(s=>s.trim()).filter(Boolean);
  for(const control of form.querySelectorAll('[required]'))if(!control.value.trim()){control.focus();form.querySelector('.form-error').textContent='Enter a value for '+control.closest('label').firstChild.textContent.toLowerCase()+'.';return}
  if(typeof submitStructuredChallenge==='function'&&submitStructuredChallenge(form,g))return;
  let next='',message='';
  switch(form.dataset.form){
    case 'game':{const item=prepare({id:uid(),name:v('name'),platform:v('platform'),genre:v('genre'),art:'',routeLabel:'Campaign milestones',listing:'',chapters:lines('chapters'),achievements:[],challenges:[]});
      state.games.push(item);state.active=item.id;next='game/'+item.id;message='Game added.';break}
    case 'milestone':g.chapters.push(v('name'));message='Milestone added.';break;
    case 'achievement':{
      const a=g.achievements.find(x=>x.id===form.dataset.id);
      const content={title:v('title'),description:v('description'),chapter:v('chapter'),steps:lines('steps')};
      if(typeof OpportunityEngine!=='undefined'){content.categoryIds=data.getAll('categoryIds').filter(id=>OpportunityEngine.categories.some(category=>category.id===id));content.hidden=data.has('hidden');}
      if(a)Object.assign(a,content);else g.achievements.push({id:uid(),...content,source:'',icon:'trophy'});
      query='';filter='All';message='Achievement saved.';break}
    case 'challenge':{
      const entry=g.challenges.find(x=>x.id===form.dataset.id),content={title:v('title'),rules:v('rules'),level:v('level')};
      if(entry)Object.assign(entry,content);else g.challenges.push({id:uid(),...content,status:'Ready'});
      message='Challenge saved.';break}
    case 'route':if(['idle','finished'].includes(g.clock.status)){RunClock.reset(g.clock);g.category=v('category');g.clock.route=lines('route').slice(0,200);g.clock.timingMethod=RunClock.methods.includes(v('timingMethod'))?v('timingMethod'):'Real time';if(typeof runContext==='function')g.clock.contextKey=runContext(g);message='Run setup saved.'}break;
  }
  save();closeDialog();if(next)go(next);else render();if(message)toast(message);
});
document.addEventListener('input',event=>{
  if(event.target.id==='search'){query=event.target.value;el('matches').innerHTML=achievementMatches(current())}
});
document.addEventListener('change',async event=>{
  const node=event.target,g=current();
  if(node.id==='game-select'){setGame(node.value);return}
  if(node.hasAttribute('data-chapter')){
    const idx=Number(node.dataset.chapter);
    g.completed=g.completed.filter(item=>item!==idx);if(node.checked)g.completed.push(idx);
    save();render();document.querySelector(`[data-chapter="${idx}"]`)?.focus({preventScroll:true});return;
  }
  if(node.id==='restore-file'){
    const file=node.files?.[0];if(!file)return;node.value='';
    try{
      if(file.size>32*1024*1024)throw Error('Choose a backup smaller than 32 MB.');
      const candidate=JSON.parse(await file.text());
      if(!validWorkspace(candidate))throw Error('This file is not a valid Checkpoint workspace.');
      pendingBackup=candidate;
      requestConfirm('confirm-restore','Restore this workspace?',`Replace this browser’s games and progress with the backup containing ${candidate.games.length} game${candidate.games.length===1?'':'s'}?`,'Restore backup');
    }catch(error){toast(error instanceof SyntaxError?'This backup contains invalid JSON.':error.message)}
  }
});
dialog.addEventListener('click',event=>{if(event.target===dialog){const b=dialog.getBoundingClientRect();if(event.clientX<b.left||event.clientX>b.right||event.clientY<b.top||event.clientY>b.bottom)closeDialog()}});
dialog.addEventListener('cancel',()=>{pendingBackup=null});
window.addEventListener('hashchange',()=>{closeDialog();syncRoute()});
window.addEventListener('storage',event=>{
  if(event.key!==STORE_KEY||!event.newValue)return;
  try{const updated=JSON.parse(event.newValue);if(validWorkspace(updated)){state=updated;if(dialog.open&&dialog.dataset.game!==state.active)closeDialog();render()}}catch{}
});
window.addEventListener('keydown',event=>{if(event.key==='Escape'&&menuOpen){menuOpen=false;render()}});
window.addEventListener('keydown',event=>{
  if(page!=='speedrun'||dialog.open||menuOpen||event.repeat||event.ctrlKey||event.altKey||event.metaKey||event.shiftKey)return;
  if(event.target.closest('input,select,textarea,button,a,summary,[contenteditable="true"]'))return;
  const c=current().clock;
  if(event.code==='Space'){
    event.preventDefault();
    if(c.status==='running')doAction(c.route.length && c.route.length-c.splits.length<=1?'finish-run':'split-run');
    else doAction('start-run');
  }else if(event.code==='KeyP'&&['running','paused'].includes(c.status)){
    event.preventDefault();doAction(c.status==='running'?'pause-run':'start-run');
  }else if(['running','paused'].includes(c.status)&&['KeyZ','KeyS','KeyR'].includes(event.code)){event.preventDefault();doAction(({KeyZ:'run-undo',KeyS:'run-skip',KeyR:'reset-run'})[event.code]);}
});
setInterval(()=>{const g=current(),clock=document.querySelector('[data-clock]');if(clock&&(g.clock.status==='running'||g.clock.status==='paused'&&RunClock.method(g.clock)==='Real time'))clock.innerHTML=clockText(g)},47);
syncRoute();
