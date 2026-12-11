'use strict';
let challengePresets=null,challengePresetLoading=false,challengePresetError='';
const challengeSnapshots=new Map();
function challengeGameId(g){return appIdFor(g)||g.id;}
function challengeWorkspace(g){
  if(!g.challengeWorkspace){
    g.challengeWorkspace=ChallengeEngine.createWorkspace();
    for(const legacy of (g.challenges||[]).slice(0,100))ChallengeEngine.addDefinition(g.challengeWorkspace,{id:legacy.id.length<=80?legacy.id:uid(),title:legacy.title.trim().slice(0,200),rules:legacy.rules.trim().slice(0,8000),level:legacy.level.trim().slice(0,100),presetId:'legacy',goals:[
      {id:'finish',label:'Finish the linked timer run.',kind:'finish',target:'',limit:0,scope:'during-attempt'},
      {id:'rules',label:'Review and confirm the challenge rules for the full attempt.',kind:'manual',target:'',limit:0,scope:'during-attempt'}]});
    save();
  }
  return g.challengeWorkspace;
}
async function loadChallengePresets(force=false){
  if(challengePresets||challengePresetLoading||challengePresetError&&!force)return;
  challengePresetLoading=true;
  try{const response=await fetch('challenge-presets.json');if(!response.ok)throw Error('Preset download failed.');const data=await response.json();if(data.version!==1||!Array.isArray(data.presets))throw Error('Invalid preset catalog.');challengePresets=data;challengePresetError='';}
  catch(error){challengePresetError='Presets are unavailable. You can still create and run custom challenges.';}
  finally{challengePresetLoading=false;if(page==='challenges')render();}
}
function challengeEvidence(attempt){
  return `<div class="challenge-goals">${attempt.definition.goals.map(goal=>{const result=attempt.goals.find(e=>e.goalId===goal.id),review=attempt.status==='Needs review',canConfirm=['Active','Needs review'].includes(attempt.status)&&!['time','finish'].includes(goal.kind)&&(!['manual','deaths'].includes(goal.kind)||review)&&result.result!=='fail';return `<article class="challenge-goal ${esc(result.result)}"><div><strong>${icon(result.result==='pass'?'check':result.result==='fail'?'x':'flag',16)} ${esc(goal.label)}</strong><small>${esc(result.result==='pending'?'Waiting for evidence':result.result==='pass'?'Passed':'Failed')} · ${esc(result.evidence==='none'?'No observation yet':result.evidence==='automatic'?'Observed automatically':'Confirmed by you')}</small>${result.detail?`<p>${esc(result.detail)}</p>`:''}${goal.kind==='achievement'?`<p>${goal.scope==='owned'?'Account progress accepted':'Must unlock during this attempt'} · ${esc(goal.target)}</p>`:''}</div>${canConfirm?`<div class="inline-actions">${btn('challenge-confirm-goal','Confirm passed','muted','check',`data-id="${esc(goal.id)}"`)}${btn('challenge-reject-goal','Mark failed','muted','x',`data-id="${esc(goal.id)}"`)}</div>`:''}</article>`}).join('')}</div>`;
}
function challengeWorkbench(g){
  const workspace=challengeWorkspace(g),attempt=ChallengeEngine.current(workspace),presets=ChallengeEngine.presetsFor(challengePresets,challengeGameId(g));
  return heading('Personal challenges',selector(g),'Choose a preset, define what counts as 100%, and track one attempt at a time.')+
    `<div class="workbench-banner"><div><strong>High difficulty. Clear rules. Evidence you can review.</strong><p>Choose the difficulty, completion checklist, time limit, or death limit. Supported game signals fill in what they can; full-run restrictions stay open for your review.</p></div>${btn('challenge-custom-new','Create challenge','primary','plus')}</div>`+
    (attempt?`<section class="panel active-challenge">${sectionTitle('flag',attempt.definition.title,`<span class="badge ${attempt.status==='Failed'?'failed-badge':''}">${esc(attempt.status)}</span>`)}<div class="block"><p class="preserve-lines">${esc(attempt.definition.rules)}</p><div class="challenge-stats"><span>Deaths recorded <b>${attempt.deathCount}</b></span><span>Time limit clock <b>${attempt.realTimeMs===null?'Continuous real time':RunClock.format(attempt.realTimeMs)}</b></span><span>Goals <b>${attempt.goals.filter(e=>e.result==='pass').length} / ${attempt.goals.length}</b></span></div>${attempt.note?`<p>${esc(attempt.note)}</p>`:''}${attempt.status==='Needs review'?'<p class="workbench-warning">The timer is finished. Review the remaining rules below before this challenge can be completed.</p>':''}<div class="inline-actions">${attempt.status==='Active'?btn('challenge-death','Record a death','secondary','plus')+btn('challenge-finish-run','Finish linked run','primary','flag'):''}${ChallengeEngine.isOpen(attempt)?btn('challenge-fail','Mark attempt failed','muted','x')+btn('challenge-cancel','Cancel attempt','muted','reset'):''}<a class="btn muted" href="#speedrun">Open timer</a>${btn('challenge-export','Export attempt','muted','download',`data-id="${esc(attempt.id)}"`)}</div></div>${challengeEvidence(attempt)}</section>`:'')+
    `<section class="panel">${sectionTitle('library','Ready-made presets')}<div class="preset-grid">${presets.map(p=>`<article class="preset-card"><span class="badge">${esc(p.definition.level)}</span><h3>${esc(p.title)}</h3><p>${esc(p.description)}</p><details><summary>${p.definition.goals.length} goals</summary><ul>${p.definition.goals.map(goal=>`<li>${esc(goal.label)}</li>`).join('')}</ul></details>${btn('challenge-use-preset','Add & customize','secondary','plus',`data-id="${esc(p.id)}"`)}</article>`).join('')||`<div class="empty">${esc(challengePresetLoading?'Loading presets…':challengePresetError||'Loading game presets…')}${challengePresetError?btn('challenge-reload','Retry presets','muted','reset'):''}</div>`}</div></section>`+
    `<section class="panel">${sectionTitle('flag','Your challenges',btn('challenge-custom-new','New challenge','secondary','plus'))}${workspace.definitions.length?workspace.definitions.map(def=>{const latest=workspace.attempts.find(a=>a.definitionId===def.id),locked=ChallengeEngine.isOpen(attempt)&&attempt.definitionId===def.id;return `<article class="challenge"><div class="challenge-top"><span class="badge level">${esc(def.level||'Custom')}</span><span class="badge">${esc(latest?.status||'Ready')}</span></div><h3>${esc(def.title)}</h3><p class="preserve-lines">${esc(def.rules)}</p><p>${def.goals.length} goals · personal rules</p><div class="inline-actions">${btn('challenge-start-linked','Start challenge & timer','primary','play',`data-id="${esc(def.id)}" ${ChallengeEngine.isOpen(attempt)?'disabled':''}`)}${btn('challenge-custom-edit','Edit rules','muted','edit',`data-id="${esc(def.id)}" ${locked?'disabled':''}`)}${btn('challenge-duplicate','Duplicate','muted','plus',`data-id="${esc(def.id)}"`)}${btn('challenge-remove','Delete','muted','x',`data-id="${esc(def.id)}" ${locked?'disabled':''}`)}</div></article>`}).join(''):empty('Add a preset or create your own rules to begin.')}</section>`+
    `<section class="panel">${sectionTitle('clock','Challenge history')}${workspace.attempts.length?workspace.attempts.slice(0,100).map(a=>`<details class="history-row"><summary><div><strong>${esc(a.definition.title)}</strong><small>${esc(new Date(a.startedUtc).toLocaleString())} · ${esc(a.status)}</small></div><b>${a.realTimeMs===null?'—':RunClock.format(a.realTimeMs)}</b>${icon('down',16)}</summary><div class="block"><p>${esc(a.note||'Rules and evidence are stored with this attempt.')}</p>${btn('challenge-export','Export evidence','secondary','download',`data-id="${esc(a.id)}"`)}</div></details>`).join(''):empty('Each attempt keeps a copy of its rules and recorded results.')}</section>`;
}
function challengeGoalRow(goal,index){
  const kinds=[['manual','Full-run checklist / restriction'],['checkpoint','Named checkpoint'],['achievement','Steam achievement'],['time','Time limit (minutes)'],['deaths','Maximum deaths']];
  return `<div class="goal-editor" data-goal-row><div class="workbench-form-grid"><label class="field">Goal type<select name="goal-kind-${index}" data-goal-kind>${kinds.map(([value,label])=>`<option value="${value}" ${value===goal.kind?'selected':''}>${label}</option>`).join('')}</select></label><label class="field">Goal description<input name="goal-label-${index}" value="${esc(goal.label||'')}" maxlength="500" required placeholder="What must be true?"></label><label class="field">Checkpoint name or Steam achievement ID<input name="goal-target-${index}" value="${esc(goal.target||'')}" maxlength="200" placeholder="For checkpoint and achievement goals"></label><label class="field">Time limit in minutes / maximum deaths<input name="goal-limit-${index}" type="number" min="0" step="any" value="${goal.kind==='time'?(goal.limit||0)/60000:goal.limit||0}"></label><label class="field">Achievement progress<select name="goal-scope-${index}"><option value="during-attempt" ${goal.scope!=='owned'?'selected':''}>Must unlock during this attempt</option><option value="owned" ${goal.scope==='owned'?'selected':''}>Previously owned is allowed</option></select></label></div>${btn('challenge-remove-goal','Remove goal','muted','x',`data-id="${index}"`)}</div>`;
}
function customChallengeForm(g,id){
  const workspace=challengeWorkspace(g),definition=workspace.definitions.find(d=>d.id===id);
  if(definition&&ChallengeEngine.isOpen(ChallengeEngine.current(workspace))&&ChallengeEngine.current(workspace).definitionId===id){toast('Finish or cancel this attempt before editing its rules.');return;}
  const goals=(definition?.goals||[{id:'checklist',kind:'manual',label:'Confirm the chosen difficulty and completion checklist.',target:'',limit:0,scope:'during-attempt'}]).filter(goal=>goal.kind!=='finish');
  formDialog('challenge-structured',definition?'Edit challenge':'Create a challenge',field('Challenge name','title',definition?.title||'',{required:true})+field('Difficulty or challenge type','level',definition?.level||'High difficulty')+field('Rules, start/finish conditions & what counts as 100%','rules',definition?.rules||'',{required:true,long:true,placeholder:'Name the difficulty, define the start and finish, and list all completion requirements. Does DLC count?'})+`<p>The timer finish is included automatically. Add the other conditions your attempt must satisfy.</p><div id="challenge-goal-editor" data-next-index="${goals.length}">${goals.map(challengeGoalRow).join('')}</div>${btn('challenge-add-goal','Add goal','secondary','plus')}<p class="key-hint">Time limits use real time, including pauses. Manual full-run rules and death coverage are confirmed after the run.</p>`,definition?'Save rules':'Create challenge',id);
}
function bindBrowserChallenge(g){
  const workspace=g.challengeWorkspace;if(!workspace)return;
  const snapshot=g.steamCatalog,at=Date.parse(snapshot?.checkedUtc),now=Date.now();
  const baseline=/^[0-9]{17}$/.test(snapshot?.accountId||'')&&snapshot?.appId===challengeGameId(g)&&Number.isFinite(at)&&now-at>=-5000&&now-at<=120000&&Array.isArray(snapshot.rows)&&snapshot.rows.every(row=>row.status==='locked'||row.status==='unlocked')&&ChallengeEngine.current(workspace)?.definition.goals.filter(goal=>goal.kind==='achievement').every(goal=>snapshot.rows.some(row=>row.id===goal.target))?snapshot.rows.filter(row=>row.status==='unlocked').map(row=>row.id):null;
  if(ChallengeEngine.bindRun(workspace,challengeGameId(g),g.clock.attemptId,now,baseline)){const attempt=ChallengeEngine.current(workspace);attempt.steamAccountId=/^[0-9]{17}$/.test(snapshot?.accountId||'')?snapshot.accountId:'';}
}
function finishBrowserChallenge(g,record){
  const workspace=g.challengeWorkspace;if(!workspace)return;
  const updated=ChallengeEngine.finishRun(workspace,{appId:challengeGameId(g),runId:record.id,outcome:'Completed',realTimeMs:record.realTime});
  if(updated)record.challengeAttemptId=ChallengeEngine.current(workspace)?.id;
}
function observeBrowserChallengeAchievements(g){
  const workspace=g.challengeWorkspace,attempt=ChallengeEngine.current(workspace),snapshot=g.steamCatalog;
  if(attempt?.status!=='Active'||!/^[0-9]{17}$/.test(snapshot?.accountId||'')||attempt.steamAccountId&&attempt.steamAccountId!==snapshot.accountId||!snapshot?.checkedUtc||snapshot.appId!==challengeGameId(g)||!Array.isArray(snapshot.rows)||snapshot.rows.some(row=>!['locked','unlocked'].includes(row.status))||attempt.definition.goals.some(goal=>goal.kind==='achievement'&&!snapshot.rows.some(row=>row.id===goal.target)))return;
  const at=Date.parse(snapshot.checkedUtc),now=Date.now(),key=attempt.id+'|'+snapshot.checkedUtc;
  if(!Number.isFinite(at)||at<Date.parse(attempt.startedUtc)||now-at>120000||at>now+5000||challengeSnapshots.get(g.id)===key)return;
  if(!attempt.steamAccountId)attempt.steamAccountId=snapshot.accountId;
  challengeSnapshots.set(g.id,key);
  if(ChallengeEngine.observe(workspace,{appId:challengeGameId(g),runId:attempt.runId,kind:'achievements',ids:(snapshot.rows||[]).filter(row=>row.status==='unlocked').map(row=>row.id),source:'steam',at:snapshot.checkedUtc},now))save();
}
function handleChallengeAction(action,id){
  if(!action.startsWith('challenge-'))return false;
  const g=current(),workspace=challengeWorkspace(g),attempt=ChallengeEngine.current(workspace);
  try{
    switch(action){
      case 'challenge-custom-new':customChallengeForm(g,'');return true;
      case 'challenge-custom-edit':customChallengeForm(g,id);return true;
      case 'challenge-reload':void loadChallengePresets(true);return true;
      case 'challenge-use-preset':{
        const preset=ChallengeEngine.presetsFor(challengePresets,challengeGameId(g)).find(p=>p.id===id);if(!preset)return true;
        const definition=clone(preset.definition);definition.id=uid();ChallengeEngine.addDefinition(workspace,definition);save();customChallengeForm(g,definition.id);return true;}
      case 'challenge-duplicate':ChallengeEngine.duplicateDefinition(workspace,id);break;
      case 'challenge-remove':openDialog('Delete challenge?',`<p>Delete this template? Its previous attempts and evidence will remain in history.</p><div class="modal-actions">${btn('dismiss','Cancel','muted')}${btn('challenge-remove-confirm','Delete template','primary','x',`data-id="${esc(id)}"`)}</div>`);return true;
      case 'challenge-remove-confirm':ChallengeEngine.removeDefinition(workspace,id);closeDialog();break;
      case 'challenge-add-goal':{
        const container=el('challenge-goal-editor');if(!container)return true;
        const count=container.querySelectorAll('[data-goal-row]').length;if(count>=99)throw Error('A challenge can contain at most 100 goals.');
        const index=Number(container.dataset.nextIndex||count);container.dataset.nextIndex=String(index+1);
        container.insertAdjacentHTML('beforeend',challengeGoalRow({kind:'manual',label:'',target:'',limit:0,scope:'during-attempt'},index));return true;}
      case 'challenge-remove-goal':document.querySelector(`[name="goal-kind-${id}"]`)?.closest('[data-goal-row]')?.remove();return true;
      case 'challenge-start-linked':{
        if(!canChangeRun(g))return true;
        const definition=workspace.definitions.find(d=>d.id===id);if(!definition)return true;
        ChallengeEngine.arm(workspace,id,challengeGameId(g));RunClock.reset(g.clock);
        g.category=definition.title;g.clock.route=definition.goals.filter(goal=>goal.kind==='checkpoint').map(goal=>goal.target);
        g.clock.timingMethod='Real time';g.clock.contextKey='challenge:'+JSON.stringify(definition);g.clock.runSelection=null;
        RunClock.start(g.clock);bindBrowserChallenge(g);break;}
      case 'challenge-death':if(attempt)ChallengeEngine.observe(workspace,{appId:challengeGameId(g),runId:attempt.runId,kind:'death',eventId:uid(),source:'manual',at:new Date().toISOString()});break;
      case 'challenge-confirm-goal':case 'challenge-reject-goal':{
        if(!ChallengeEngine.confirmGoal(workspace,id,action==='challenge-confirm-goal','Confirmed by the runner in the challenge checklist.'))throw Error('This goal needs its linked run to finish, or cannot be changed after failure.');break;}
      case 'challenge-finish-run':{
        if(attempt?.runId!==g.clock.attemptId)throw Error('This challenge is not linked to the current timer.');
        if(g.clock.route.length-g.clock.splits.length>1)throw Error('Record the remaining checkpoints in Speedrun workbench before finishing.');
        const before=g.clock.splits.length,record=RunClock.finish(g.clock);if(record){if(g.clock.splits.length>before)recordBrowserCheckpoint(g,g.clock.splits.at(-1));record.category=g.category;afterBrowserFinish(g,record);}break;}
      case 'challenge-fail':ChallengeEngine.fail(workspace,'Marked failed by the runner.');break;
      case 'challenge-cancel':ChallengeEngine.cancel(workspace);break;
      case 'challenge-export':{
        const record=workspace.attempts.find(a=>a.id===id);if(!record)return true;
        const run=g.clock.history.find(h=>h.id===record.runId)||null;
        downloadRunFile('Checkpoint-challenge-'+record.id+'.json',JSON.stringify({format:'checkpoint.challenge-evidence/1',game:g.name,attempt:record,run,leaderboardVerified:false},null,2));return true;}
      default:return false;
    }
    save();render();return true;
  }catch(error){toast(error.message);return true;}
}
function submitStructuredChallenge(form,g){
  if(form.dataset.form!=='challenge-structured')return false;
  try{
    const data=new FormData(form),value=name=>String(data.get(name)||'').trim(),goals=[{id:'finish',label:'Finish the linked timer run using the stated finish condition.',kind:'finish',target:'',limit:0,scope:'during-attempt'}];
    for(const row of form.querySelectorAll('[data-goal-row]')){
      const select=row.querySelector('[data-goal-kind]'),index=select.name.replace('goal-kind-',''),kind=value('goal-kind-'+index),raw=Number(value('goal-limit-'+index)||0),limit=kind==='time'?Math.round(raw*60000):kind==='deaths'?raw:0;
      if(!Number.isFinite(raw)||raw<0||kind==='deaths'&&!Number.isInteger(raw))throw Error('Use a nonnegative time limit or a whole number of deaths.');
      goals.push({id:'goal-'+index,kind,label:value('goal-label-'+index),target:['checkpoint','achievement'].includes(kind)?value('goal-target-'+index):'',limit,scope:value('goal-scope-'+index)||'during-attempt'});
    }
    const previous=challengeWorkspace(g).definitions.find(d=>d.id===form.dataset.id);
    ChallengeEngine.addDefinition(challengeWorkspace(g),{id:form.dataset.id||uid(),title:value('title'),rules:value('rules'),level:value('level'),presetId:previous?.presetId||'',goals});
    save();closeDialog();render();toast('Challenge rules saved.');
  }catch(error){form.querySelector('.form-error').textContent=error.message;}
  return true;
}
