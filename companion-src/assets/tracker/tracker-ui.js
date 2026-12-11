'use strict';

let opportunityRules=null, opportunityRulesPromise=null, opportunityRulesError='';
let trackerDetectedContext=null, trackerContextBusy=false, activeOpportunityAlert=null;
let opportunityFilter='actionable', opportunityQuery='';
let supplementalCatalogIndex=null;
const alertedThisSession=new Set();

function trackerSettings(workspace=state){
  return {version:1,category:'all',contexts:{},alerts:true,spoilers:false,pins:{},snoozeUntil:0,notified:[],...(workspace.tracker||{})};
}
function persistTracker(change,options={}){
  try{
    if(!saveAllowed)throw Error('Export or restore your backup before changing saved preferences.');
    const raw=localStorage.getItem(STORE_KEY);
    const next=clone(raw&&!storeError?JSON.parse(raw):state);
    if(!validWorkspace(next))throw Error('The saved workspace needs to be restored before changing preferences.');
    next.tracker=trackerSettings(next);change(next.tracker,next);
    if(!validTrackerState(next.tracker))throw Error('These tracker preferences are not valid.');
    localStorage.setItem(STORE_KEY,JSON.stringify(next));state=next;storeError='';
    if(options.render)render();
    return true;
  }catch(error){toast(error.message||'Your preferences could not be saved.');return false;}
}
function trackerContext(game){
  const saved=trackerSettings().contexts[game.id]||{chapter:'',zone:'',difficulty:'',mode:'',followDetected:true,updatedAt:''};
  const id=appIdFor(game)||game.id;
  if(saved.followDetected && trackerDetectedContext?.appId===id){
    return {...trackerDetectedContext,difficulty:trackerDetectedContext.difficulty||saved.difficulty,mode:trackerDetectedContext.mode||saved.mode};
  }
  return {...saved,appId:id,source:'manual',completedIds:[]};
}
function trackerContextKey(game){const context=trackerContext(game);return JSON.stringify([game.id,context.chapter||'',context.zone||'',context.difficulty||'',context.mode||'',context.source]);}
async function ensureOpportunityRules(){
  if(opportunityRules)return opportunityRules;
  if(!opportunityRulesPromise){
    opportunityRulesPromise=fetch('opportunity-rules.json').then(async response=>{
      if(!response.ok)throw Error('Chapter suggestions could not be loaded.');
      const rules=await response.json();
      if(rules?.version!==1||!rules.games||typeof rules.games!=='object')throw Error('The chapter suggestion file is invalid.');
      opportunityRules=rules;opportunityRulesError='';return rules;
    }).catch(error=>{opportunityRulesError=error.message;throw error;});
  }
  return opportunityRulesPromise;
}
async function loadSupplementalCatalog(id){
  if(!supplementalCatalogIndex)supplementalCatalogIndex=fetch('goal-catalog/index.json').then(async response=>{
    if(!response.ok)throw Error('The offline achievement index could not be loaded.');
    const data=await response.json();if(!Array.isArray(data))throw Error('The offline achievement index is invalid.');return data;
  }).catch(error=>{supplementalCatalogIndex=null;throw error;});
  const entry=(await supplementalCatalogIndex).find(item=>String(item.appId)===id);
  if(!entry)return [];
  const response=await fetch('goal-catalog/'+id+'.json');
  if(!response.ok)throw Error('This offline achievement list could not be loaded.');
  const data=await response.json();
  if(String(data.appId)!==id||!Array.isArray(data.achievements))throw Error('This offline achievement list is invalid.');
  if(!data.achievements.length)return [];
  return readCatalogSnapshot({format:'checkpoint.achievements/1',appId:id,game:data.name||entry.name,checkedUtc:null,
    rows:data.achievements.map(a=>({id:a.id,name:a.name,description:a.description||'',hidden:a.hidden===true,status:'unknown'}))}).rows;
}
function renderTrackerNavigation(){
  const groups=[['Play',[['dashboard','Overview','grid'],['now','Available now','star'],['achievements','Achievements','trophy']]],
    ['Plan',[['library','Game library','library'],['routes','Routes & exploration','route'],['challenges','Personal challenges','flag'],['community','speedrun.com','trophy']]],
    ['Tools',[['speedrun','Speedrun timer','timer'],['desktop','Desktop & overlay','device'],['backup','Backup & restore','save']]]];
  return '<nav class="tracker-navigation" aria-label="Main navigation">'+groups.map(([label,links])=>
    '<section class="nav-group"><h2 class="nav-label">'+label+'</h2>'+links.map(link=>navLink(...link)).join('')+'</section>').join('')+'</nav>';
}
function trackerGameRule(game){return opportunityRules?.games?.[appIdFor(game)||game.id]||{};}
function trackerGuideRows(game){return game.achievements.map(a=>({...a,name:a.title,status:game.unlocked.includes(a.id)?'unlocked':'unknown',kind:'guide'}));}
function trackerVisibleRows(game,rows){
  const show=trackerSettings().spoilers,id=appIdFor(game)||game.id;
  return rows.filter(row=>show||row.status==='unlocked'||!(row.hidden||OpportunityEngine.classify(row,id,opportunityRules).rule?.hidden));
}
function trackerCategoryPicker(game,rows){
  const prefs=trackerSettings(),id=appIdFor(game)||game.id,visible=trackerVisibleRows(game,rows);
  const counts=new Map(OpportunityEngine.categories.map(category=>[category.id,0]));
  for(const row of visible)for(const category of OpportunityEngine.classify(row,id,opportunityRules).categoryIds)counts.set(category,(counts.get(category)||0)+1);
  return '<div class="category-heading"><h2>Browse by category</h2><button class="category-reset" data-ach-category="all" aria-pressed="'+(prefs.category==='all')+'">All achievements <b>'+visible.length+'</b></button></div>'+
    '<div class="achievement-categories" aria-label="Achievement categories">'+OpportunityEngine.categories.map(category=>
      '<button type="button" class="category-tile '+(prefs.category===category.id?'selected':'')+'" data-ach-category="'+category.id+'" aria-pressed="'+(prefs.category===category.id)+'" title="'+esc(category.description)+'">'+
      '<span class="category-icon">'+icon(category.icon||'trophy',18)+'</span><span>'+esc(category.label)+'</span><b>'+counts.get(category.id)+'</b></button>').join('')+'</div>';
}
function trackerCategoryChips(game,row){
  const classified=OpportunityEngine.classify(row,appIdFor(game)||game.id,opportunityRules);
  return '<span class="category-chips">'+classified.categoryIds.map(id=>{
    const category=OpportunityEngine.categories.find(c=>c.id===id);
    return category?'<span class="category-chip '+id+'" title="'+esc(category.label)+'">'+esc(category.short||category.label)+'</span>':'';
  }).join('')+(classified.inferred?'<span class="inferred-tag" title="Suggested from the achievement description. Chapter availability is checked separately.">Suggested category</span>':'')+'</span>';
}
function trackerOptions(){
  const prefs=trackerSettings();
  return '<div class="tracker-options"><label><input id="tracker-alerts" type="checkbox" '+(prefs.alerts?'checked':'')+'> Suggestion popups</label>'+
    '<label><input id="tracker-spoilers" type="checkbox" '+(prefs.spoilers?'checked':'')+'> Show hidden achievements</label>'+
    (prefs.snoozeUntil>Date.now()?'<button class="text-link" data-op-action="resume-alerts">Popups snoozed · resume</button>':'')+'</div>';
}
function trackerContextChoices(game,field){
  const rule=trackerGameRule(game),key=field==='difficulty'?'difficulties':'modes';
  const fallback=field==='difficulty'?['Normal','Hard','Hardcore','Ranger Hardcore']:['Solo','Co-op','Online'];
  return Array.isArray(rule[key])?rule[key]:Object.keys(rule).length?[]:fallback;
}
function trackerContextChoiceOptions(game,field){
  const selected=trackerContext(game)[field]||'',choices=trackerContextChoices(game,field).slice();
  const same=(a,b)=>String(a).trim().toLowerCase()===String(b).trim().toLowerCase();
  if(selected&&!choices.some(value=>same(value,selected)))choices.push(selected);
  return '<option value="" '+(!selected?'selected':'')+'>Not set</option>'+choices.map(value=>
    '<option value="'+esc(value)+'" '+(same(selected,value)?'selected':'')+'>'+esc(value)+'</option>').join('');
}
function trackerContextForm(game){
  const context=trackerContext(game),saved=trackerSettings().contexts[game.id],follow=saved?.followDetected!==false;
  const chapters=OpportunityEngine.chapters(appIdFor(game)||game.id,opportunityRules);
  const choices=chapters.length?chapters:game.chapters;
  const zones=Object.keys(trackerGameRule(game).zoneChapters||{});
  const select=(name,label)=>'<label class="context-field">'+label+'<select id="tracker-context-'+name+'" data-context-field="'+name+'" aria-label="'+label+'">'+trackerContextChoiceOptions(game,name)+'</select></label>';
  return '<section class="panel context-panel"><div class="context-title"><div><h2>'+icon('route',20)+' Where are you playing?</h2><p id="tracker-context-summary">'+esc(trackerContextText(game))+'</p></div><span class="context-source" id="tracker-context-source">'+esc(context.source==='detected'?'Game signal':'Manual context')+'</span></div>'+
    '<div class="context-fields"><label class="context-field">Chapter or level<input id="tracker-context-chapter" data-context-field="chapter" aria-label="Current chapter or level" list="tracker-chapters" value="'+esc(context.chapter||'')+'" maxlength="256" placeholder="Choose your current chapter"><datalist id="tracker-chapters">'+choices.map(v=>'<option value="'+esc(v)+'"></option>').join('')+'</datalist></label>'+
    '<label class="context-field">Area <span class="optional">optional</span><input id="tracker-context-zone" data-context-field="zone" aria-label="Current area" list="tracker-zones" value="'+esc(context.zone||'')+'" maxlength="256" placeholder="Narrow down your location"><datalist id="tracker-zones">'+zones.map(v=>'<option value="'+esc(v)+'"></option>').join('')+'</datalist></label>'+
    select('difficulty','Difficulty')+select('mode','Play mode')+'</div>'+
    '<div class="context-footer"><label><input type="checkbox" data-context-field="followDetected" '+(follow?'checked':'')+'> Use game signals when available</label><p>Choosing a chapter switches to manual context. Progress stays separate from your location.</p></div></section>';
}
function trackerContextText(game){
  const context=trackerContext(game);
  if(context.source==='detected'){
    if(!checkedTime(context.updatedAt)||Date.now()-Date.parse(context.updatedAt)>120000)return 'The last game signal is old. Choose your chapter or wait for an update.';
    return 'Game signal · '+(context.chapter||context.zone||'Location not reported')+(context.zone&&context.chapter?' / '+context.zone:'');
  }
  return context.chapter||context.zone?'Using your selection · '+[context.chapter,context.zone].filter(Boolean).join(' / '):'Choose a chapter to see relevant options. A location signal is not available yet.';
}
function trackerOpportunityRows(game){
  const official=collectionFor(game).rows.map(row=>({...row,kind:'steam'}));
  const names=new Set(official.map(row=>row.name.toLowerCase()));
  return official.concat(trackerGuideRows(game).filter(row=>!names.has(row.name.toLowerCase())));
}
function trackerOpportunities(game,options={}){
  return OpportunityEngine.evaluate(trackerOpportunityRows(game),trackerContext(game),opportunityRules,
    {appId:appIdFor(game)||game.id,showHidden:trackerSettings().spoilers,...options});
}
function trackerOpportunityCard(game,item){
  const pinned=trackerSettings().pins[game.id]===item.id;
  const label={'available':item.rule?.partial?'Progress here':'Available now','needs-check':'Check conditions','later':'Later chapter','context-needed':'Choose context','completed':'Completed'}[item.availability]||'Check conditions';
  return '<article class="opportunity-card '+(item.categoryIds.includes('missable')?'missable ':'')+(pinned?'pinned':'')+'"><div class="opportunity-top"><span class="availability '+item.availability+'">'+esc(label)+'</span><span class="evidence-label">'+(item.kind==='guide'?'Personal checklist':item.status==='locked'?'Steam: locked':item.status==='unlocked'?'Steam: unlocked':'Steam progress unknown')+'</span></div>'+
    '<h3>'+esc(item.name)+'</h3><p class="opportunity-description">'+esc(item.description||item.rule?.note||'Open the achievement for its conditions.')+'</p>'+trackerCategoryChips(game,item)+
    '<p class="opportunity-reason">'+icon('route',15)+esc(item.reason)+'</p>'+(item.warning?'<p class="missable-warning">'+icon('flag',15)+esc(item.warning)+'</p>':'')+
    '<div class="opportunity-actions"><button type="button" class="btn '+(pinned?'secondary':'primary')+'" data-op-action="pin" data-id="'+esc(item.id)+'">'+icon(pinned?'check':'flag',15)+(pinned?'Pinned target':'Pin target')+'</button><button type="button" class="btn muted" data-op-action="details" data-id="'+esc(item.id)+'">View conditions</button></div></article>';
}
function trackerPinnedTarget(game){
  return '<div id="tracker-pinned-target">'+trackerPinnedContent(game)+'</div>';
}
function trackerPinnedContent(game){
  const id=trackerSettings().pins[game.id];if(!id)return '';
  const target=trackerOpportunities(game,{includeCompleted:true}).find(item=>item.id===id);
  if(!target)return '';
  return '<section class="pinned-target"><span>'+icon('flag',19)+'</span><div><small>YOUR NEXT TARGET</small><strong>'+esc(target.name)+'</strong><p>'+esc(target.reason)+'</p></div><button class="icon-button" data-op-action="unpin" aria-label="Unpin target">'+icon('x',17)+'</button></section>';
}
function trackerOpportunitySection(game,compact=false){
  return '<section class="now-section"><div class="outside-head"><div><h2>'+icon('star',21)+' '+(compact?'What can I get now?':'Your current options')+'</h2><p class="section-subtitle">Chapter matches, remaining conditions, and missable goals.</p></div>'+(compact?'<a class="text-link" href="#now">View all options</a>':'')+'</div>'+
    '<div id="opportunity-summary" class="opportunity-summary"></div>'+
    (!compact?'<div class="filter-bar opportunity-filters"><div class="tabs" aria-label="Available achievement filter">'+[['actionable','Current options'],['available','Available now'],['needs-check','Check conditions'],['all','All upcoming']].map(([id,label])=>'<button data-op-filter="'+id+'" class="'+(opportunityFilter===id?'selected':'')+'" aria-pressed="'+(opportunityFilter===id)+'">'+label+'</button>').join('')+'</div><label class="search">'+icon('search',16)+'<input id="opportunity-search" type="search" placeholder="Search options" aria-label="Search current options" value="'+esc(opportunityQuery)+'"></label></div>':'')+
    '<div id="opportunity-list" class="opportunity-grid" data-compact="'+compact+'"></div></section>';
}
function trackerDashboard(game){
  const official=collectionFor(game),unlocked=official.rows.filter(row=>row.status==='unlocked').length;
  return heading('Play tracker',selector(game),'Your game, your next target, and the options worth checking now.')+
    '<section class="tracker-game-banner '+(art(game)?'with-art':'')+'" '+(art(game)?'style="--back:url(\''+art(game)+'\')"':'')+'><div><span class="cap">CURRENT GAME</span><h2>'+esc(game.name)+'</h2><p>'+esc(game.platform)+' · '+esc(game.genre||'Custom game')+'</p></div><div class="tracker-game-stats"><strong>'+game.completed.length+'<small> / '+game.chapters.length+'</small></strong><span>milestones checked</span><strong id="tracker-steam-progress">'+unlocked+'<small> / '+official.rows.length+'</small></strong><span>Steam unlocks recorded</span></div></section>'+
    trackerPinnedTarget(game)+trackerContextForm(game)+trackerOptions()+trackerOpportunitySection(game,true)+
    '<div class="tracker-bottom-grid">'+timerPanel(game,false)+'<section class="panel"><div class="panel-head"><h2>'+icon('layers',20)+' Plan your next session</h2></div><div class="quick-links"><a href="#achievements">'+icon('trophy',21)+'<span><strong>Browse achievement categories</strong><small>Story, exploration, challenges, and more</small></span></a><a href="#routes">'+icon('route',21)+'<span><strong>Follow route flags</strong><small>Check prerequisites and track collectibles</small></span></a><a href="#challenges">'+icon('flag',21)+'<span><strong>Set a personal challenge</strong><small>Track your own run rules separately</small></span></a></div></section></div>';
}
function opportunitiesPage(game){return heading('Available now',selector(game),'See what fits your current chapter, then pin one target.')+trackerPinnedTarget(game)+trackerContextForm(game)+trackerOptions()+trackerOpportunitySection(game);}
function paintOpportunities(){
  const game=current(),entries=trackerOpportunities(game),list=el('opportunity-list'),summary=el('opportunity-summary');
  const progress=el('tracker-steam-progress');if(progress){const rows=collectionFor(game).rows;progress.innerHTML=rows.filter(row=>row.status==='unlocked').length+'<small> / '+rows.length+'</small>';}
  const available=entries.filter(item=>item.availability==='available'),check=entries.filter(item=>item.availability==='needs-check');
  if(summary)summary.innerHTML='<span><b>'+available.length+'</b> available now</span><span><b>'+check.length+'</b> need a condition or progress check</span><span>'+esc(trackerContext(game).source==='detected'?'Game signal':'Manual context')+'</span>';
  if(list){
    const compact=list.dataset?.compact==='true';
    let filtered=entries.filter(item=>compact||opportunityFilter==='actionable'?['available','needs-check'].includes(item.availability):opportunityFilter==='all'||item.availability===opportunityFilter);
    if(!compact&&opportunityQuery.trim())filtered=filtered.filter(item=>[item.name,item.description].join(' ').toLowerCase().includes(opportunityQuery.trim().toLowerCase()));
    if(compact)filtered=filtered.slice(0,3);
    list.innerHTML=filtered.length?filtered.map(item=>trackerOpportunityCard(game,item)).join(''):
      '<div class="opportunity-empty">'+icon('route',30)+'<h3>'+(opportunityRulesError?'Suggestions could not load':!trackerContext(game).chapter&&!trackerContext(game).zone?'Set your current chapter':'No matching options in this view')+'</h3><p>'+esc(opportunityRulesError||(!trackerContext(game).chapter&&!trackerContext(game).zone?'Choose where you are playing above. Your chapter is never guessed from checked achievements.':'Try another view or chapter. Some games need an imported progress snapshot or more detailed guides.'))+'</p>'+
      (opportunityRulesError?'<button class="btn secondary" data-op-action="retry">Retry suggestions</button>':'<a class="btn secondary" href="#achievements">Browse all achievements</a>')+'</div>';
  }
  const contextSummary=el('tracker-context-summary');if(contextSummary)contextSummary.textContent=trackerContextText(game);
  const sourceLabel=el('tracker-context-source');if(sourceLabel)sourceLabel.textContent=trackerContext(game).source==='detected'?'Game signal':'Manual context';
  if(trackerSettings().contexts[game.id]?.followDetected!==false&&trackerDetectedContext?.appId===(appIdFor(game)||game.id)){
    const context=trackerContext(game);
    for(const field of ['chapter','zone','difficulty','mode']){
      const input=el('tracker-context-'+field);if(!input||document.activeElement===input)continue;
      if(field==='difficulty'||field==='mode')input.innerHTML=trackerContextChoiceOptions(game,field);
      else input.value=context[field]||'';
    }
  }
  const pin=el('tracker-pinned-target');if(pin){const content=trackerPinnedContent(game);if(pin.dataset.content!==content){pin.innerHTML=content;pin.dataset.content=content;}}
  considerOpportunityAlert(game,entries);paintOpportunityNotice();
}
function considerOpportunityAlert(game,entries){
  const prefs=trackerSettings();
  if(!prefs.alerts||prefs.snoozeUntil>Date.now()||document.hidden)return [];
  const context=trackerContext(game),prefix=[game.id,context.chapter||'',context.zone||''].join('|')+'|';
  const candidates=entries.filter(item=>item.availability==='available'&&item.kind!=='guide'&&item.status==='locked');
  const fresh=candidates.filter(item=>!prefs.notified.includes(prefix+item.id)&&!alertedThisSession.has(prefix+item.id));
  if(!fresh.length)return [];
  const keys=fresh.map(item=>prefix+item.id);
  if(!persistTracker(p=>{p.notified=[...p.notified,...keys].slice(-200);}))return [];
  keys.forEach(key=>alertedThisSession.add(key));
  activeOpportunityAlert={gameId:game.id,game:game.name,contextKey:trackerContextKey(game),chapter:context.chapter||context.zone,items:fresh.slice(0,3),total:fresh.length};
  paintOpportunityNotice();return fresh;
}
function paintOpportunityNotice(){
  const host=el('opportunity-notice');if(!host)return;
  const prefs=trackerSettings();
  if(activeOpportunityAlert&&(!prefs.alerts||prefs.snoozeUntil>Date.now()))activeOpportunityAlert=null;
  if(activeOpportunityAlert){
    const game=gameBy(activeOpportunityAlert.gameId);
    if(!game||current().id!==game.id||activeOpportunityAlert.contextKey!==trackerContextKey(game))activeOpportunityAlert=null;
    else{
      const eligible=new Map(trackerOpportunities(game).filter(item=>item.availability==='available'&&item.status==='locked'&&item.kind!=='guide').map(item=>[item.id,item]));
      activeOpportunityAlert.items=activeOpportunityAlert.items.filter(item=>eligible.has(item.id)).map(item=>eligible.get(item.id));
      if(!activeOpportunityAlert.items.length)activeOpportunityAlert=null;
    }
  }
  const alert=activeOpportunityAlert;if(!alert){host.innerHTML='';return;}
  host.innerHTML='<div class="opportunity-popup"><div class="popup-heading"><span>'+icon('star',17)+' New achievement option'+(alert.total===1?'':'s')+'</span><button class="icon-button" data-op-action="dismiss-alert" aria-label="Dismiss achievement suggestion">'+icon('x',16)+'</button></div><p class="popup-context">'+esc(alert.game)+(alert.chapter?' · '+esc(alert.chapter):'')+'</p>'+alert.items.map(item=>'<strong>'+esc(item.name)+'</strong>').join('')+'<div class="popup-actions"><button class="btn primary" data-op-action="view-alert">View options</button><button class="text-link" data-op-action="snooze">Snooze 15 min</button></div></div>';
}
function categorizedCatalogPage(game){
  return heading('Achievements',selector(game),'Find a category, check your progress, and choose your next target.')+catalogTabs(game)+trackerOptions()+
    '<div id="achievement-category-picker">'+trackerCategoryPicker(game,collectionFor(game).rows)+'</div>'+
    '<section class="panel achievement-browser"><div class="manager-head"><div><h2>Steam achievement database</h2><p id="catalog-summary"></p></div><a class="btn secondary" href="#now">'+icon('star',16)+'Available now</a></div>'+
    '<div class="filter-bar"><div class="tabs" aria-label="Achievement status">'+['all','locked','unlocked','unknown'].map(status=>'<button data-catalog-filter="'+status+'" class="'+(catalogFilter===status?'selected':'')+'" aria-pressed="'+(catalogFilter===status)+'">'+(status==='unknown'?'Not checked':status[0].toUpperCase()+status.slice(1))+'</button>').join('')+'</div><label class="search">'+icon('search',16)+'<input id="catalog-search" type="search" aria-label="Search Steam database" placeholder="Search achievements" value="'+esc(catalogQuery)+'"></label></div><div id="catalog-list"></div></section>';
}
function paintCategorizedCatalog(){
  const list=el('catalog-list'),summary=el('catalog-summary');if(!list||!summary)return;
  const game=current(),id=appIdFor(game),prefs=trackerSettings(),collection=collectionFor(game),rows=collection.rows;
  const picker=el('achievement-category-picker');if(picker)picker.innerHTML=trackerCategoryPicker(game,rows);
  const visible=trackerVisibleRows(game,rows),hidden=rows.length-visible.length;
  const matches=visible.filter(row=>(catalogFilter==='all'||row.status===catalogFilter)&&
    (prefs.category==='all'||OpportunityEngine.classify(row,id,opportunityRules).categoryIds.includes(prefs.category))&&
    [row.name,row.description,row.id].join(' ').toLowerCase().includes(catalogQuery.trim().toLowerCase()));
  const yes=rows.filter(row=>row.status==='unlocked').length,unknown=rows.filter(row=>row.status==='unknown').length;
  summary.textContent=rows.length+' achievements · '+yes+' unlocked · '+(rows.length-yes-unknown)+' locked · '+unknown+' not checked'+(hidden?' · '+hidden+' hidden':'')+(collection.checkedUtc?' · Checked '+new Date(collection.checkedUtc).toLocaleString():' · Import your progress to see Steam unlocks.');
  const error=catalogCache.get(id)?.error;
  list.innerHTML=(error?'<div class="catalog-error"><p>'+esc(error)+'</p><button class="btn secondary" data-catalog-retry>Retry achievement list</button></div>':'')+(matches.length?matches.map(row=>
    '<article class="categorized-achievement"><div class="steam-row"><span class="steam-art">'+(row.icon?'<img loading="lazy" alt="" src="'+esc(row.icon)+'">':icon('trophy',21))+'</span><div class="row-info"><strong>'+esc(row.name)+'</strong><span>'+esc(row.description||'Hidden achievement')+'</span>'+trackerCategoryChips(game,row)+'</div><span class="steam-state '+row.status+'">'+(row.status==='unknown'?'Not checked':row.status[0].toUpperCase()+row.status.slice(1))+'</span><button class="icon-button" data-op-action="details" data-id="'+esc(row.id)+'" aria-label="View conditions for '+esc(row.name)+'">'+icon('book',17)+'</button></div></article>').join(''):
    empty(rows.length?'No achievements match this category and status.':catalogLoads.has(id)?'Loading achievements…':'Import a Steam snapshot or add a personal guide for this game.'));
}
function trackerAchievementPage(game){
  if(catalogView==='steam'&&appIdFor(game))return categorizedCatalogPage(game);
  return heading('Achievements',selector(game),'Your personal guides and checked goals are separate from Steam verification.')+catalogTabs(game)+trackerOptions()+
    '<div id="achievement-category-picker">'+trackerCategoryPicker(game,trackerGuideRows(game))+'</div><section class="panel"><div class="manager-head"><div><h2>My guide checklist</h2><p>'+game.unlocked.length+' of '+game.achievements.length+' manually checked</p></div>'+btn('new-achievement','Add achievement','secondary','plus')+'</div>'+
    '<div class="filter-bar"><div class="tabs">'+['All','Locked','Unlocked'].map(status=>'<button data-action="filter" data-value="'+status+'" class="'+(filter===status?'selected':'')+'" aria-pressed="'+(filter===status)+'">'+status+'</button>').join('')+'</div><label class="search">'+icon('search',16)+'<input id="search" type="search" aria-label="Search achievements" placeholder="Search guides" value="'+esc(query)+'"></label></div><div id="matches">'+categorizedGuideMatches(game)+'</div></section>';
}
function categorizedGuideMatches(game){
  const prefs=trackerSettings();
  const rows=trackerVisibleRows(game,trackerGuideRows(game)).filter(row=>(filter==='All'||(filter==='Unlocked')===game.unlocked.includes(row.id))&&
    (prefs.category==='all'||OpportunityEngine.classify(row,appIdFor(game)||game.id,opportunityRules).categoryIds.includes(prefs.category))&&
    [row.name,row.chapter,row.description].join(' ').toLowerCase().includes(query.trim().toLowerCase()));
  return rows.length?rows.map(row=>'<article class="guide-category-row">'+achievementRow(game,game.achievements.find(a=>a.id===row.id),true)+trackerCategoryChips(game,row)+'</article>').join(''):empty('No personal guides match this category.');
}
function trackerCategoryFields(categories=[],hidden=false){
  return '<fieldset class="guide-category-fields"><legend>Categories · choose all that apply</legend>'+OpportunityEngine.categories.map(category=>'<label><input type="checkbox" name="categoryIds" value="'+category.id+'" '+(categories.includes(category.id)?'checked':'')+'>'+esc(category.label)+'</label>').join('')+'</fieldset><label class="spoiler-field"><input type="checkbox" name="hidden" '+(hidden?'checked':'')+'> Hide this guide until hidden achievements are shown</label>';
}
function showOpportunityDetails(id){
  const game=current(),item=trackerOpportunities(game,{includeCompleted:true}).find(row=>row.id===id);
  if(!item)return;
  const manual=game.achievements.find(a=>a.id===id);
  if(item.kind==='guide'&&manual){guide(game,id);return;}
  const link=item.rule?.source||item.source;
  let source='';try{if(link&&new URL(link).protocol==='https:')source='<a class="text-link" href="'+esc(link)+'" target="_blank" rel="noopener noreferrer">Open source guide</a>';}catch{}
  openDialog(item.name,'<div class="guide-kicker">'+esc(game.name)+' · '+(item.status==='unknown'?'Steam progress not checked':'Steam: '+esc(item.status))+'</div><p>'+esc(item.description)+'</p>'+trackerCategoryChips(game,item)+
    '<div class="condition-box"><strong>'+esc(item.reason)+'</strong>'+(item.rule?.note?'<p>'+esc(item.rule.note)+'</p>':'')+(item.warning?'<p class="missable-warning">'+esc(item.warning)+'</p>':'')+
    (item.requirements?.length?'<ul>'+item.requirements.map(requirement=>'<li>'+esc(requirement)+'</li>').join('')+'</ul>':'')+'</div>'+source+
    '<div class="modal-actions"><button class="btn primary" data-op-action="pin" data-id="'+esc(item.id)+'">'+icon('flag',16)+'Pin target</button></div>');
}
async function syncPlayContext(){
  if(!window.checkpointLocalCatalog||trackerContextBusy||document.hidden)return;
  trackerContextBusy=true;
  try{
    const response=await fetch('/play-context',{cache:'no-store',headers:{'X-Checkpoint-Local':'1'}});
    if(response.status===404){trackerDetectedContext=null;return;}
    if(!response.ok)return;
    const raw=await response.json();
    if(!raw||!validAppNumber(raw.appId)||!['manual','detected'].includes(raw.source)||
      !['chapter','zone','difficulty','mode'].every(key=>typeof(raw[key]??'')==='string'&&String(raw[key]??'').length<=256)||
      (raw.source==='detected'&&!checkedTime(raw.updatedAt)))return;
    trackerDetectedContext={...raw,completedIds:Array.isArray(raw.completedIds)?raw.completedIds.filter(id=>typeof id==='string').slice(0,50000):[]};
  }catch{}finally{trackerContextBusy=false;paintOpportunities();}
}
function refreshTrackerView(){
  if(!['dashboard','now','achievements'].includes(page))return;
  paintOpportunities();
  if(page==='achievements'&&catalogView==='steam')paintCatalog();
  const id=current().id;
  ensureOpportunityRules().then(()=>{
    if(current().id!==id)return;
    const chapters=OpportunityEngine.chapters(appIdFor(current())||id,opportunityRules),chapterList=el('tracker-chapters');
    if(chapterList&&chapters.length)chapterList.innerHTML=chapters.map(value=>'<option value="'+esc(value)+'"></option>').join('');
    const zoneList=el('tracker-zones');if(zoneList)zoneList.innerHTML=Object.keys(trackerGameRule(current()).zoneChapters||{}).map(value=>'<option value="'+esc(value)+'"></option>').join('');
    for(const field of ['difficulty','mode']){const input=el('tracker-context-'+field);if(input)input.innerHTML=trackerContextChoiceOptions(current(),field);}
    paintOpportunities();if(page==='achievements'){if(catalogView==='steam')paintCatalog();else{const target=el('matches');if(target)target.innerHTML=categorizedGuideMatches(current());const picker=el('achievement-category-picker');if(picker)picker.innerHTML=trackerCategoryPicker(current(),trackerGuideRows(current()));}}
  }).catch(()=>paintOpportunities());
  loadGameCatalog(current());syncPlayContext();
}
document.addEventListener('click',event=>{
  const category=event.target.closest('[data-ach-category]');
  if(category){persistTracker(p=>{p.category=category.dataset.achCategory;},{render:true});return;}
  const filterButton=event.target.closest('[data-op-filter]');
  if(filterButton){opportunityFilter=filterButton.dataset.opFilter;render();return;}
  const node=event.target.closest('[data-op-action]');if(!node)return;
  const action=node.dataset.opAction,game=current();
  if(action==='pin'){
    if(persistTracker(p=>{p.pins[game.id]=node.dataset.id;})){toast('Next target pinned.');if(dialog.open)closeDialog();render();}
  }else if(action==='unpin'){persistTracker(p=>{delete p.pins[game.id];},{render:true});}
  else if(action==='details')showOpportunityDetails(node.dataset.id);
  else if(action==='dismiss-alert'){activeOpportunityAlert=null;paintOpportunityNotice();}
  else if(action==='view-alert'){const gameId=activeOpportunityAlert?.gameId;activeOpportunityAlert=null;paintOpportunityNotice();if(gameId&&gameBy(gameId))setGame(gameId);go('now');}
  else if(action==='snooze'){if(persistTracker(p=>{p.snoozeUntil=Date.now()+15*60*1000;})){activeOpportunityAlert=null;paintOpportunityNotice();render();}}
  else if(action==='resume-alerts'){persistTracker(p=>{p.snoozeUntil=0;},{render:true});}
  else if(action==='retry'){opportunityRulesPromise=null;opportunityRulesError='';refreshTrackerView();}
});
document.addEventListener('change',event=>{
  const node=event.target,game=current(),field=node.dataset?.contextField;
  if(field){
    const valid=['chapter','zone','difficulty','mode','followDetected'];if(!valid.includes(field))return;
    persistTracker(p=>{
      const context=p.contexts[game.id]||{chapter:'',zone:'',difficulty:'',mode:'',followDetected:true,updatedAt:''};
      context[field]=field==='followDetected'?node.checked:String(node.value).trim().slice(0,256);
      if(field==='chapter'||field==='zone')context.followDetected=false;
      if(field==='chapter')context.zone='';
      context.updatedAt=new Date().toISOString();p.contexts[game.id]=context;
    },{render:true});return;
  }
  if(node.id==='tracker-alerts'||node.id==='tracker-spoilers'){
    const key=node.id==='tracker-alerts'?'alerts':'spoilers';
    if(persistTracker(p=>{p[key]=node.checked;},{render:true})&&!node.checked){activeOpportunityAlert=null;paintOpportunityNotice();}
  }
});
document.addEventListener('input',event=>{if(event.target.id==='opportunity-search'){opportunityQuery=event.target.value;paintOpportunities();}});
setInterval(()=>{
  if(document.hidden)return;
  syncPlayContext();
  if(['dashboard','now','achievements'].includes(page)){loadGameCatalog(current());paintOpportunities();}
},5000);
