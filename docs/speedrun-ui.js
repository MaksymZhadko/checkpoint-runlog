'use strict';
// Controls are shared by the hosted dashboard and the installed local dashboard.
const speedrunUi = new Map();
const speedrunClient = SpeedrunCom.createClient();
function srcState(g) {
  if(!speedrunUi.has(g.id))speedrunUi.set(g.id,{query:g.name,results:[],game:null,board:null,message:'',rulesInfo:null,boardInfo:null,busy:false,request:0,started:false});
  return speedrunUi.get(g.id);
}
function srcSelection(g){return SpeedrunCom.normalizeSelection(g.speedrunCom);}
function srcLink(url,label){const safe=SpeedrunCom.safeWebUrl(url);return safe?`<a class="text-link" href="${esc(safe)}" target="_blank" rel="noopener noreferrer">${esc(label)} ${icon('external',13)}</a>`:'';}
function srcFreshness(info){return info?esc(info.message)+' Retrieved '+esc(new Date(info.fetchedAt).toLocaleString())+'.'+(info.stale?' Saved data may be out of date.':''):'';}
function srcMethod(method){return ({realtime:'Real time',realtime_noloads:'Real time without loads',ingame:'Game time'})[method]||method;}
function runContext(g){
  const selection=srcSelection(g);
  return selection.categoryId?JSON.stringify([selection.gameId,selection.categoryId,selection.categoryType,selection.levelId,selection.timingMethod,Object.entries(selection.variables).sort()]):'';
}
function downloadRunFile(name,text,type='application/json'){
  const blob=new Blob([text],{type}),url=URL.createObjectURL(blob),anchor=document.createElement('a');
  anchor.href=url;anchor.download=name;document.body.append(anchor);anchor.click();anchor.remove();setTimeout(()=>URL.revokeObjectURL(url),5000);
}
function workbenchTimerPanel(g,full){
  const c=g.clock,live=c.status==='running',paused=c.status==='paused',open=live||paused;
  const final=c.route.length>0&&c.route.length-c.splits.length<=1,comparison=RunClock.comparisons(c,g.category);
  let controls='';
  if(live)controls=btn(final?'finish-run':'split-run',final?'Finish run':'Split','primary','flag')+btn('pause-run','Practice pause','muted','pause')+(!c.route.length?btn('finish-run','Finish','secondary','check'):'');
  else if(paused)controls=btn('start-run','Resume controls','primary','play')+(!c.route.length||final?btn('finish-run','Finish run','secondary','flag'):'');
  else controls=btn('start-run',c.status==='finished'?'New run':'Start run','primary','play')+btn('timer-setup','Run setup','muted','settings');
  if(open&&full)controls+=btn('run-undo','Undo split','muted','reset',c.splits.length?'':'disabled')+(c.route.length?btn('run-skip','Skip split','muted','right',c.splits.length<c.route.length?'':'disabled'):'')+btn('reset-run','Reset attempt','muted','reset');
  const status=paused&&RunClock.method(c)==='Real time'?'Practice pause · real time continues':({idle:'Ready',running:'Running',paused:'Practice paused',finished:'Finished'})[c.status];
  return `<section class="panel timer-panel ${full?'timer-full':''}">${sectionTitle('timer',full?'Run timer':'Speedrun timer',full?'':`<a class="text-link" href="#speedrun">Open timer</a>`)}<div class="timer-inner"><div class="timer-meta"><span>${esc(g.name)}<i></i>${esc(g.category)}</span><span class="clock-status ${c.status}">${esc(status)}</span></div><div class="time" data-clock aria-label="Elapsed time">${clockText(g)}</div><div class="timing-label">${esc(RunClock.method(c))}${RunClock.method(c)==='Active time'?' · practice':''}</div><div class="timer-actions">${controls}</div>${full?'<p class="key-hint"><kbd>Space</kbd> Start / split <span>·</span> <kbd>P</kbd> Pause / resume <span>·</span> <kbd>Z</kbd> Undo <span>·</span> <kbd>S</kbd> Skip <span>·</span> <kbd>R</kbd> Reset</p>':''}<div class="best"><span>${icon('trophy',14)}Personal best</span><b>${comparison.best?RunClock.format(comparison.best.total):'—'}</b></div>${full?`<div class="best"><span>Sum of best segments</span><b>${comparison.sumOfBest===null?'—':RunClock.format(comparison.sumOfBest)}</b></div>`:''}</div></section>`;
}
function speedrunWorkbench(g){
  const c=g.clock,rows=c.route.length?c.route:c.splits.map(s=>s.label),comparison=RunClock.comparisons(c,g.category),selection=srcSelection(g);
  const signed=n=>(n<0?'−':'+')+RunClock.format(Math.abs(n));
  return heading('Speedrun workbench',selector(g),'Set up your route, choose your timing method, and keep a record of each attempt.')+
    `<div class="workbench-banner"><div><strong>${selection.categoryId?esc(selection.gameName+' · '+selection.categoryName):'Choose a community category or time your own route'}</strong><p>${selection.categoryId?esc(srcMethod(selection.timingMethod))+' · review the community rules before submitting a run.':'Your local categories and personal challenges stay available offline.'}</p></div><a class="btn secondary" href="#community">speedrun.com ${icon('external',15)}</a></div>`+
    (selection.categoryId&&selection.timingMethod!=='realtime'?`<p class="workbench-warning">This community category uses ${esc(srcMethod(selection.timingMethod))}. The browser clock is practice timing for this category. Use a compatible desktop adapter and review the official timing rules.</p>`:'')+
    `<div class="detail-grid speed-layout">${timerPanel(g,true)}<section class="panel">${sectionTitle('flag','Splits',`<span class="count-text">${c.splits.length} / ${rows.length||'free'}</span>`)}${rows.length?`<div class="table-scroll"><table class="workbench-table"><thead><tr><th>Checkpoint</th><th>Time</th><th>vs PB</th></tr></thead><tbody>${rows.map((label,i)=>{const split=c.splits[i],pb=comparison.best?.splits[i],delta=split&&!split.skipped&&pb?split.elapsed-pb.elapsed:null;return `<tr class="${i===c.splits.length?'next-split':''}"><td>${i===c.splits.length?'→ ':''}${esc(label)}</td><td>${split?split.skipped?'Skipped':RunClock.format(split.elapsed):'—'}</td><td class="${delta===null?'':delta<=0?'ahead':'behind'}">${delta===null?'—':signed(delta)}</td></tr>`}).join('')}</tbody></table></div>`:empty('Add named checkpoints in Run setup, or use Split to record them as you play.')}<div class="panel-foot"><p>Comparisons use the same route, category, timing method, and community selection. Attempts with skipped splits are kept in history but excluded from comparisons.</p></div></section></div>`+
    `<section class="panel"><div class="block"><h2>Automatic timing in your game</h2><p>The Windows companion detects Steam games and accepts compatible start, split, loading, game-time, and finish events. Configure the event source on the desktop. This browser timer uses manual controls.</p><div class="inline-actions"><a class="btn secondary" href="#desktop">Desktop companion</a><a class="btn muted" href="#routes">Find game timing integrations</a><a class="btn muted" href="#challenges">Challenge presets</a></div></div></section>`+
    `<section class="panel history">${sectionTitle('clock','Run history')}${c.history.length?c.history.slice(0,100).map(h=>`<details class="history-row"><summary><div><strong>${esc(h.category||'Any%')}</strong><small>${esc(new Date(h.finishedAt).toLocaleString())} · ${esc(h.timingMethod||'Active time')} ${h.skippedSplits?'· skipped splits':''}</small></div><b>${RunClock.format(h.total)}</b>${icon('down',16)}</summary><div class="block"><p>${esc(h.source||'Local timer')} · ${h.pauseCount||0} practice pauses</p><div class="inline-actions">${btn('run-export','Run evidence JSON','secondary','download',`data-id="${esc(h.id)}"`)}${btn('run-livesplit','LiveSplit splits','muted','download',`data-id="${esc(h.id)}" ${h.splits.length?'':'disabled'}`)}</div></div>${h.splits.map(s=>`<div class="split-line"><span>${esc(s.label)}</span><small>${s.skipped?'Skipped':'+ '+RunClock.format(s.segment)}</small><b>${s.skipped?'—':RunClock.format(s.elapsed)}</b></div>`).join('')}</details>`).join(''):empty('Finish a run to save its timing, splits, and export options.')}</section>`;
}
function communityPage(g){
  const ui=srcState(g),s=srcSelection(g),game=ui.game,category=game?.categories.find(c=>c.id===s.categoryId),level=game?.levels.find(l=>l.id===s.levelId);
  const variables=game?SpeedrunCom.applicableVariables(game,s):[],issues=game?SpeedrunCom.validateSelection(s,game):[];
  return heading('speedrun.com',selector(g),'Find the right game, check its rules, and choose the category you want to run.')+
    `<section class="panel"><div class="block"><form data-src-search class="workbench-search"><label class="field">Game name<input name="srcQuery" value="${esc(ui.query)}" maxlength="150" minlength="2" required placeholder="Search speedrun.com"></label><button type="submit" class="btn primary" ${ui.busy?'disabled':''}>Search games</button></form><p role="status">${esc(ui.message||'Public boards. No account connection is needed to browse.')}</p>${ui.results.length?`<div class="src-results">${ui.results.map(result=>`<div class="src-result"><div><strong>${esc(result.name)}</strong><small>${esc(result.abbreviation)}${result.released?' · '+result.released:''}</small></div>${btn('src-map','Use this game',s.gameId===result.id?'primary':'secondary','',`data-id="${esc(result.id)}" ${ui.busy?'disabled':''}`)}</div>`).join('')}</div>`:''}</div></section>`+
    (game?`<section class="panel">${sectionTitle('flag',game.name,srcLink(game.weblink,'Open game'))}<div class="block"><p class="source-credit ${ui.rulesInfo?.stale?'workbench-warning':''}">${srcFreshness(ui.rulesInfo)}</p><div class="workbench-form-grid"><label class="field">Category<select data-src-field="category" ${ui.busy?'disabled':''}><option value="">Choose a category</option>${game.categories.map(c=>`<option value="${esc(c.id)}" ${c.id===s.categoryId?'selected':''}>${esc(c.name)}${c.type==='per-level'?' · Individual level':''}</option>`).join('')}</select></label>${s.categoryType==='per-level'?`<label class="field">Level<select data-src-field="level"><option value="">Choose a level</option>${game.levels.map(l=>`<option value="${esc(l.id)}" ${l.id===s.levelId?'selected':''}>${esc(l.name)}</option>`).join('')}</select></label>`:''}<label class="field">Leaderboard timing<select data-src-field="timing">${game.ruleset.timingMethods.map(m=>`<option value="${esc(m)}" ${m===s.timingMethod?'selected':''}>${esc(srcMethod(m))}</option>`).join('')}</select></label>${variables.map(v=>`<label class="field">${esc(v.name)}${v.mandatory?' · required':''}<select data-src-variable="${esc(v.id)}"><option value="">${v.mandatory?'Choose a value':'All / unspecified'}</option>${v.values.map(value=>`<option value="${esc(value.id)}" ${s.variables[v.id]===value.id?'selected':''}>${esc(value.label)}</option>`).join('')}</select></label>`).join('')}</div>${issues.length?`<p class="workbench-warning">${issues.map(esc).join(' ')}</p>`:''}<div class="inline-actions">${btn('src-board','Load leaderboard','primary','trophy',ui.busy||issues.length?'disabled':'')}${btn('src-apply','Use category for timer','secondary','timer',ui.busy||issues.length?'disabled':'')}${btn('src-refresh','Refresh rules','muted','reset',ui.busy?'disabled':'')}</div><p>Video ${game.ruleset.requireVideo?'required':'requirement depends on category rules'} · ${game.ruleset.requireVerification?'Moderator verification required':'Check the submission rules'}</p>${category?`<details open class="community-rules"><summary>Category rules · ${esc(category.name)}</summary><pre>${esc(category.rules||'No category text returned. Check the official game page.')}</pre>${srcLink(category.weblink,'Official category')}</details>`:''}${level?.rules?`<details class="community-rules"><summary>${esc(level.name)} rules</summary><pre>${esc(level.rules)}</pre></details>`:''}${variables.map(v=>{const value=v.values.find(value=>value.id===s.variables[v.id]);return value?.rules?`<details class="community-rules"><summary>${esc(v.name+' · '+value.label)}</summary><pre>${esc(value.rules)}</pre></details>`:''}).join('')}</div></section>`:'')+
    (ui.board?`<section class="panel">${sectionTitle('trophy','Leaderboard',srcLink(ui.board.weblink,'View full board'))}<div class="block"><p class="source-credit ${ui.boardInfo?.stale?'workbench-warning':''}">${srcFreshness(ui.boardInfo)}</p></div><div class="table-scroll"><table class="workbench-table"><thead><tr><th>Place</th><th>Runner</th><th>Time</th><th>Run</th></tr></thead><tbody>${ui.board.runs.map(run=>`<tr><td>${run.place??'—'}</td><td>${esc(run.players)}</td><td>${run.timeMs===null?'—':RunClock.format(run.timeMs)}</td><td>${srcLink(run.weblink,run.verified?'Verified run':'Run details')}</td></tr>`).join('')}</tbody></table></div>${ui.board.runs.length?'':empty('No runs were returned for these filters.')}</section>`:'')+
    `<section class="panel"><div class="block"><h2>Prepare your submission</h2><p>Record your run, review the category rules, and export your run evidence from Speedrun workbench. Submit it on the official game page. Local times and personal challenges need community review before they can be treated as leaderboard results.</p><div class="inline-actions"><a class="btn secondary" href="#speedrun">Timer & run exports</a>${srcLink(s.gameUrl||'https://www.speedrun.com','Open speedrun.com')}</div><p class="source-credit">Game rules and leaderboard data: <a href="https://www.speedrun.com" target="_blank" rel="noopener noreferrer">speedrun.com</a> · <a href="https://creativecommons.org/licenses/by-nc/4.0/" target="_blank" rel="noopener noreferrer">CC BY-NC 4.0</a>. Cached rules show their retrieval time.</p></div></section>`;
}
async function srcRequest(g,kind,value,refresh=false){
  const ui=srcState(g),request=++ui.request;ui.busy=true;ui.message='Loading from speedrun.com…';ui.board=null;ui.boardInfo=null;
  render();
  try{
    const result=kind==='search'?await speedrunClient.searchGames(value,refresh):kind==='game'?await speedrunClient.game(value,refresh):await speedrunClient.leaderboard(value,refresh);
    if(gameBy(g.id)!==g||request!==ui.request)return;
    if(kind==='search')ui.results=result.data;
    else if(kind==='game'){
      const prior=srcSelection(g);if(prior.gameId!==result.data.id&&['running','paused'].includes(g.clock.status))throw Error('A run started during lookup. Finish it before changing the connected game.');ui.game=result.data;ui.rulesInfo={message:result.message,fetchedAt:result.fetchedAt,stale:result.stale};
      if(prior.gameId!==result.data.id)g.speedrunCom=SpeedrunCom.normalizeSelection({gameId:result.data.id,gameName:result.data.name,gameUrl:result.data.weblink,timingMethod:result.data.ruleset.defaultTiming});
      if(!['running','paused'].includes(g.clock.status))g.clock.contextKey=runContext(g);save();
    } else {ui.board=result.data;ui.boardInfo={message:result.message,fetchedAt:result.fetchedAt,stale:result.stale};}
    ui.message=result.message+' Retrieved '+new Date(result.fetchedAt).toLocaleString()+'.'+(result.stale?' Saved data may be out of date.':'');
    if(kind==='search'&&!result.data.length)ui.message+=' No games matched. Try a shorter name.';
  }catch(error){if(gameBy(g.id)===g&&request===ui.request)ui.message=error.message;}
  finally{if(gameBy(g.id)===g&&request===ui.request){ui.busy=false;if(current()===g&&page==='community')render();}}
}
function canChangeRun(g){if(['running','paused'].includes(g.clock.status)){toast('Finish or reset the current attempt before changing its setup.');return false;}return true;}
function handleSpeedrunAction(action,id,value){
  const g=current(),c=g.clock,ui=srcState(g),s=srcSelection(g);
  switch(action){
    case 'src-map':if(canChangeRun(g))void srcRequest(g,'game',id);return true;
    case 'src-refresh':if(s.gameId)void srcRequest(g,'game',s.gameId,true);return true;
    case 'src-board':if(ui.game&&!SpeedrunCom.validateSelection(s,ui.game).length)void srcRequest(g,'board',s,true);return true;
    case 'src-apply':{
      if(!canChangeRun(g)||!ui.game||SpeedrunCom.validateSelection(s,ui.game).length)return true;
      g.category=s.categoryName+(s.levelName?' · '+s.levelName:'');c.contextKey=runContext(g);RunClock.reset(c);
      if(s.timingMethod==='realtime')c.timingMethod='Real time';
      save();go('speedrun');toast(s.timingMethod==='realtime'?'Category selected. Add your split route in Run setup.':'Category selected. This timing method requires a compatible desktop adapter; the browser remains a practice timer.');return true;}
    case 'run-undo':{const removed=RunClock.undo(c);if(removed){if(g.challengeWorkspace&&typeof ChallengeEngine!=='undefined')ChallengeEngine.withdrawCheckpoint(g.challengeWorkspace,removed.label);save();render();toast('Last split removed.');}return true;}
    case 'run-skip':if(RunClock.skip(c)){save();render();toast('Split skipped. This attempt is excluded from comparisons.');}return true;
    case 'run-export':case 'run-livesplit':{
      const record=c.history.find(h=>h.id===id);if(!record)return true;
      try{
        if(action==='run-livesplit')downloadRunFile('Checkpoint-'+record.id+'.lss',RunClock.livesplit(g.name,(record.category||'Any%')+(record.timingMethod==='Active time'?' [Active-time practice]':''),record),'application/xml');
        else downloadRunFile('Checkpoint-'+record.id+'-evidence.json',JSON.stringify({format:'checkpoint.run-evidence/1',game:g.name,appId:appIdFor(g)||'',run:record,leaderboardVerified:false,submissionNotes:'Review community rules and attach your recording on speedrun.com. Local timer evidence is not moderator verification.'},null,2));
      }catch(error){toast(error.message);}return true;}
    default:return false;
  }
}
function recordBrowserCheckpoint(g,split){
  if(!split||split.skipped||typeof ChallengeEngine==='undefined'||!g.challengeWorkspace)return;
  ChallengeEngine.observe(g.challengeWorkspace,{appId:challengeGameId(g),runId:g.clock.attemptId,kind:'checkpoint',target:split.label,eventId:'split-'+g.clock.splits.length,source:'manual',at:new Date().toISOString()});
}
function beforeBrowserRun(g){
  if(g.clock.status==='paused')return;
  g.clock.contextKey=runContext(g);
  g.clock.runSelection=srcSelection(g);
}
function afterBrowserRunStart(g){
  if(typeof bindBrowserChallenge==='function')bindBrowserChallenge(g);
}
function afterBrowserFinish(g,record){
  if(!record)return;
  record.speedrunCom=g.clock.runSelection||null;
  if(typeof finishBrowserChallenge==='function')finishBrowserChallenge(g,record);
}
function refreshWorkbenchView(){
  const g=current();
  if(page==='community'){
    const ui=srcState(g),s=srcSelection(g);
    if(!ui.started){ui.started=true;if(s.gameId)void srcRequest(g,'game',s.gameId);}
  }
  if(page==='challenges'&&typeof loadChallengePresets==='function')void loadChallengePresets();
}
document.addEventListener('submit',event=>{
  if(!event.target.matches?.('[data-src-search]'))return;
  event.preventDefault();const g=current(),ui=srcState(g),query=String(new FormData(event.target).get('srcQuery')||'').trim();
  ui.query=query;void srcRequest(g,'search',query);
});
document.addEventListener('change',event=>{
  const node=event.target,key=node.dataset?.srcField,variable=node.dataset?.srcVariable;if(!key&&!variable)return;
  const g=current(),ui=srcState(g),s=srcSelection(g);if(!canChangeRun(g)||!ui.game){render();return;}
  ui.board=null;++ui.request;ui.busy=false;
  if(key==='category'){
    const category=ui.game.categories.find(c=>c.id===node.value);s.categoryId=category?.id||'';s.categoryName=category?.name||'';s.categoryType=category?.type||'per-game';s.levelId='';s.levelName='';s.variables={};
  }else if(key==='level'){const level=ui.game.levels.find(l=>l.id===node.value);s.levelId=level?.id||'';s.levelName=level?.name||'';s.variables={};}
  else if(key==='timing')s.timingMethod=node.value;
  else if(variable){if(node.value)s.variables[variable]=node.value;else delete s.variables[variable];}
  g.speedrunCom=SpeedrunCom.normalizeSelection(s);g.clock.contextKey=runContext(g);save();render();
});
