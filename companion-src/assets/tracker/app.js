'use strict';
const STORE_KEY = 'checkpoint.workspace.v1';
const nav = [['dashboard','Overview','grid'],['now','Available now','star'],['library','Game library','library'],['achievements','Achievements','trophy'],['routes','Route library','route'],['challenges','Challenges','flag'],['speedrun','Speedrun timer','timer'],['community','speedrun.com','trophy'],['desktop','Desktop companion','device']];
const colors = ['ember','violet','mint','gold','sky'];
const el = key => document.getElementById(key);
const esc = value => String(value ?? '').replace(/[&<>"']/g,ch=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[ch]));
const uid = () => crypto.randomUUID();
const clone = value => JSON.parse(JSON.stringify(value));
function prepare(game) {
  return {...game, completed:[], unlocked:[], clock:RunClock.initial(), category:'Any%'};
}
function fresh() {return {version:1, active:'metro',games:SEEDS.map(s=>prepare(clone(s)))}}
let storeError = '';
function loadWorkspace() {
  try {
    const raw=localStorage.getItem(STORE_KEY);
    if(raw) {const value=JSON.parse(raw);if(validWorkspace(value)) return value;storeError='Stored data could not be read. Download your previous data from Backup before saving new progress.';}
  } catch {storeError='Browser storage is unavailable. Export a backup to keep your progress.'}
  return fresh();
}
let state = loadWorkspace();
let page='dashboard', filter='All', query='', menuOpen=false, notifyHandle, saveAllowed=!storeError;
let pendingBackup=null;
const current=()=>state.games.find(g=>g.id===state.active) || state.games[0];
const gameBy=id=>state.games.find(g=>g.id===id);
const art=g=> ({metro:'assets/metro-hero.jpg','steam-1449560':'assets/metro-hero.jpg',hollow:'assets/hollow-hero.jpg',celeste:'assets/celeste-hero.jpg'}[g.id] || '');
const pct=(number,total)=>total ? Math.round(number/total*100) : 0;
function toast(message){el('notice').textContent=message;el('notice').classList.add('show');clearTimeout(notifyHandle);notifyHandle=setTimeout(()=>el('notice').classList.remove('show'),3200)}
function save(){
  if(!saveAllowed){toast('Export a backup to keep this session.');return}
  try {localStorage.setItem(STORE_KEY,JSON.stringify(state));storeError=''} catch {storeError='Browser storage is full or unavailable. Export a backup to keep your changes.';toast(storeError)}
}
function btn(action,label,style='muted',glyph='',extra=''){return `<button type="button" class="btn ${style}" data-action="${action}" ${extra}>${glyph?icon(glyph,17):''}${esc(label)}</button>`}
function iconButton(action,name,glyph,extra=''){return `<button class="icon-button" type="button" data-action="${action}" aria-label="${esc(name)}" title="${esc(name)}" ${extra}>${icon(glyph,17)}</button>`}
function navLink(id,text,glyph){const active=page===id || (id==='library'&&page==='game');return `<a aria-label="${esc(text)}" class="navlink ${active?'active':''}" href="#${id}" ${active?'aria-current="page"':''}>${icon(glyph)}<span>${text}</span></a>`}
function displayPage(name){return nav.find(x=>x[0]===name)?.[1] || (name==='game'?current().name:'Backup')}
function syncRoute(){
  const route=location.hash.slice(1).split('/');
  page=['dashboard','now','library','achievements','challenges','speedrun','game','backup','desktop','routes','community'].includes(route[0])?route[0]:'dashboard';
  if(page!=='routes' && route[1] && gameBy(route[1])){state.active=route[1];save()}
  if(page==='routes' && validAppNumber(route[1]))routeUi.appId=route[1];
  query='';filter='All';menuOpen=false;render();window.scrollTo(0,0);
}
function go(next){if(location.hash==='#'+next) syncRoute();else location.hash=next}
function setGame(id){if(!gameBy(id))return;state.active=id;save();if(location.hash.includes('/'))history.replaceState(null,'','#'+page);render()}
function render(){
  const g=current();
  if(typeof observeBrowserChallengeAchievements==='function')observeBrowserChallengeAchievements(g);
  document.title=displayPage(page)+' · Checkpoint';
  el('app').innerHTML=`<div class="layout ${menuOpen?'menu-open':''}"><button class="backdrop" data-action="menu" aria-label="Close navigation"></button>
  <aside class="sidebar"><a class="brand" href="#dashboard" aria-label="Checkpoint dashboard"><img src="assets/checkpoint.svg" alt=""><span>CHECKPOINT</span></a>
  <div class="sidebar-body">${typeof renderTrackerNavigation==='function'?renderTrackerNavigation():`<div class="nav-label">Workspace</div><nav aria-label="Main navigation">${nav.map(n=>navLink(...n)).join('')}</nav>`}
  <div class="side-bottom">${typeof renderTrackerNavigation==='function'?'':navLink('backup','Backup','save')}<div class="profile"><span class="avatar">P</span><div><strong>Player</strong><small>Local profile</small></div></div></div></div></aside>
  <div class="work"><header class="topbar"><div class="crumb">${iconButton('menu','Open navigation','menu')}<span class="crumb-root">Workspace</span><span class="slash">/</span><b>${esc(displayPage(page))}</b></div>
  <div class="tools"><span class="save-state"><i class="status-dot ${storeError?'warn':''}"></i>${storeError?'Session only':'Local storage'}</span>${btn('new-game','Add game','primary top-add','plus')}</div></header>
  <main id="main" tabindex="-1">${storeError?`<div class="storage-warning">${esc(storeError)}</div>`:''}${bodyPage(g)}</main>
  </div></div>`;
  if(menuOpen) document.querySelector('.sidebar .active')?.focus();
  if(typeof refreshTrackerView==='function')refreshTrackerView();
  if(typeof refreshWorkbenchView==='function')refreshWorkbenchView();
}
function heading(title,side='',meta=''){return `<div class="page-heading"><div><h1>${esc(title)}</h1>${meta?`<p>${esc(meta)}</p>`:''}</div>${side}</div>`}
function selector(g){return `<div class="select-wrap">${icon('game',16)}<select aria-label="Selected game" id="game-select">${state.games.map(a=>`<option value="${esc(a.id)}" ${g.id===a.id?'selected':''}>${esc(a.name)}</option>`).join('')}</select>${icon('down',15)}</div>`}
function bodyPage(g){
  switch(page){
    case 'now':return typeof opportunitiesPage==='function'?opportunitiesPage(g):dashboard(g);
    case 'library':return heading('Game library',btn('new-game','Add game','secondary','plus'),state.games.length+' games')+cards(state.games);
    case 'game':return gamePage(g);
    case 'achievements':return achievementPage(g);
    case 'challenges':return challengePage(g);
    case 'speedrun':return speedPage(g);
    case 'community':return typeof communityPage==='function'?communityPage(g):speedPage(g);
    case 'desktop':return desktopPage();
    case 'routes':return routeLibraryPage();
    case 'backup':return backupPage();
    default:return dashboard(g);
  }
}
function hero(g){
  const image=art(g),index=state.games.indexOf(g);
  return `<section class="hero ${image?'':'generated-cover'}"><div class="hero-art" ${image?`style="background-image:url('${image}')"`:''}></div><div class="hero-shade"></div>
  <div class="hero-copy"><div class="spotlight"><i></i>Game spotlight</div><h2>${esc(g.name)}</h2><div class="hero-meta">${icon('device',16)} ${esc(g.platform)}<em></em>${esc(g.genre||'Custom game')}</div>
  <a class="btn hero-button" href="#game/${esc(g.id)}">${icon('game',18)}Open game</a></div>
  <div class="hero-pagination"><span>${String(index+1).padStart(2,'0')} <small>/ ${String(state.games.length).padStart(2,'0')}</small></span>${iconButton('prev-game','Previous spotlight game','left')}${iconButton('next-game','Next spotlight game','right')}</div></section>`;
}
function sectionTitle(glyph,title,side=''){return `<div class="panel-head"><h2>${icon(glyph,20)}${esc(title)}</h2>${side}</div>`}
function dashboard(g){
  if(typeof trackerDashboard==='function')return trackerDashboard(g);
  const queue=g.achievements.filter(a=>!g.unlocked.includes(a.id)).slice(0,3);
  const now=new Date(), date=now.toLocaleDateString(undefined,{weekday:'short',month:'short',day:'numeric'});
  return heading('Dashboard',`<span class="today">${esc(date)}</span>`)+hero(g)+
   `<div class="dash-grid"><section class="panel queue-panel">${sectionTitle('trophy','Achievement queue','<a href="#achievements" data-open-guides class="text-link">View all</a>')}
   ${queue.length?queue.map(a=>achievementRow(g,a)).join(''):empty(g.achievements.length?'All tracked achievements unlocked.':'Add an achievement to start your queue.')}</section>
   ${timerPanel(g,false)}</div>
   <section class="games-section"><div class="outside-head"><h2>Game library <span>${state.games.length}</span></h2><a class="text-link" href="#library">View library</a></div>${cards(state.games.slice(0,3))}</section>`;
}
function cards(games){
  return `<div class="cards">${games.map((g,i)=>`<a href="#game/${esc(g.id)}" class="game-card"><div class="card-art ${art(g)?'':'abstract art-'+(i%3)}" ${art(g)?`style="background-image:url('${art(g)}')"`:''}>${art(g)?'':icon('game',40)}</div>
  <div class="card-info"><div class="card-title"><h3>${esc(g.name)}</h3><span class="card-platform">${icon('device',14)}${esc(g.platform)}</span></div>
  <div class="progress-meta"><span>Campaign progress</span><strong>${pct(g.completed.length,g.chapters.length)}%</strong></div><div class="track"><i style="width:${pct(g.completed.length,g.chapters.length)}%"></i></div></div></a>`).join('')}</div>`;
}
function empty(text){return `<div class="empty">${esc(text)}</div>`}
function achievementRow(g,a,wide=false){
  const done=g.unlocked.includes(a.id),known=SEEDS.find(s=>s.id===g.id)?.achievements.some(s=>s.id===a.id);
  return `<button type="button" class="achievement-row ${done?'done':''}" data-action="guide" data-id="${esc(a.id)}">
  <span class="achievement-art">${known?`<img src="assets/icons/${esc(a.id)}.jpg" alt="">`:icon(a.icon||'trophy',24)}</span><span class="row-info"><strong>${esc(a.title)}</strong><span>${esc(a.description||a.chapter||'Custom achievement')}</span></span>
  ${wide?`<span class="chapter-tag">${esc(a.chapter)}</span>`:''}${done?`<span class="unlocked-icon">${icon('check',17)}</span>`:icon('right',15)}</button>`;
}
function clockText(g){
  const [time,sub]=RunClock.format(RunClock.elapsed(g.clock)).split('.');
  return `<span>${time}</span><small>.${sub}</small>`;
}
function best(g){
  const route=JSON.stringify(g.clock.route);
  return g.clock.history.filter(h=>(h.category||'Any%')===g.category && JSON.stringify(h.route)===route).reduce((min,h)=>Math.min(min,h.total),Infinity);
}
function timerPanel(g,full){
  if(typeof workbenchTimerPanel==='function')return workbenchTimerPanel(g,full);
  const c=g.clock,s=c.status,live=s==='running',paused=s==='paused',final=c.route.length>0 && c.route.length-c.splits.length<=1;
  const pb=best(g), pbText=Number.isFinite(pb)?RunClock.format(pb):'—';
  let controls;
  if(live) controls=btn(final?'finish-run':'split-run',final?'Finish run':'Split','primary',final?'flag':'flag')+btn('pause-run','Pause','muted','pause')+(!c.route.length?btn('finish-run','Finish','muted'): '');
  else if(paused) controls=btn('start-run','Resume','primary','play')+btn('reset-run','Reset','muted','reset')+(!c.route.length||final?btn('finish-run','Finish','muted'):'');
  else controls=btn('start-run',s==='finished'?'New run':'Start run','primary','play')+(full?btn('timer-setup','Run setup','muted','settings'):'');
  return `<section class="panel timer-panel ${full?'timer-full':''}">${sectionTitle('timer',full?'Run timer':'Speedrun timer',full?'':`<a href="#speedrun" class="icon-link" aria-label="Open speedrun timer" title="Open speedrun timer">${icon('settings',17)}</a>`)}
  <div class="timer-inner"><div class="timer-meta"><span>${esc(g.name)}<i></i>${esc(g.category)}</span><span class="clock-status ${s}"><i></i>${{idle:'Ready',running:'Running',paused:'Paused',finished:'Finished'}[s]}</span></div>
  <div class="time" data-clock aria-label="Elapsed time">${clockText(g)}</div>
  <div class="timer-actions">${controls}</div>${full?'<p class="key-hint"><kbd>Space</kbd> Start / split <span>·</span> <kbd>P</kbd> Pause / resume</p>':''}<div class="best"><span>${icon('trophy',14)}Personal best</span><b>${pbText}</b></div></div></section>`;
}
function gamePage(g){
  const progress=pct(g.completed.length,g.chapters.length);
  return heading(g.name,selector(g))+`<div class="summary-banner ${art(g)?'with-art':''}" ${art(g)?`style="--back:url('${art(g)}')"`:''}><div><div class="cap">Campaign progress</div><div class="big-value">${progress}<small>%</small></div><div>${g.completed.length} of ${g.chapters.length} milestones complete</div></div></div>
  <div class="detail-grid"><section class="panel">${sectionTitle('route',g.routeLabel||'Campaign milestones',iconButton('add-milestone','Add milestone','plus'))}
  ${g.chapters.length?g.chapters.map((name,i)=>`<label class="milestone"><input type="checkbox" data-chapter="${i}" ${g.completed.includes(i)?'checked':''}><span>${esc(name)}</span></label>`).join(''):empty('Add a chapter or checkpoint to track this game.')}</section>
  <div class="stack"><section class="panel">${sectionTitle('trophy','Tracked achievements')}<div class="block"><strong class="large">${g.unlocked.length}<small> / ${g.achievements.length}</small></strong><p>Achievements unlocked in your checklist</p><a href="#achievements" data-open-guides class="btn secondary">Open achievement guides</a></div></section><section class="panel">${sectionTitle('flag','Challenges')}<div class="block"><p>${g.challenges.filter(c=>c.status==='Active').length} active · ${g.challenges.filter(c=>c.status==='Completed').length} completed</p><a href="#challenges" class="btn secondary">Manage challenges</a></div></section></div></div>`;
}
function achievementPage(g){
  if(typeof trackerAchievementPage==='function')return trackerAchievementPage(g);
  if(catalogView==='steam'&&appIdFor(g))return catalogPage(g);
  return heading('Achievements',selector(g))+catalogTabs(g)+`<section class="panel"><div class="manager-head"><div><h2>Achievement guides</h2><p>${g.unlocked.length} of ${g.achievements.length} tracked achievements unlocked</p></div>${btn('new-achievement','Add achievement','secondary','plus')}</div>
  <div class="filter-bar"><div class="tabs" aria-label="Filter achievements">${['All','Locked','Unlocked'].map(f=>`<button data-action="filter" data-value="${f}" class="${filter===f?'selected':''}" aria-pressed="${filter===f}">${f}</button>`).join('')}</div>
  <label class="search">${icon('search',16)}<input id="search" type="search" placeholder="Search achievements" aria-label="Search achievements" value="${esc(query)}"></label></div>
  <div id="matches">${achievementMatches(g)}</div>${g.listing?`<div class="panel-foot"><a class="text-link" target="_blank" rel="noopener noreferrer" href="${esc(g.listing)}">Full Steam achievement list ${icon('external',13)}</a></div>`:''}</section>`;
}
function achievementMatches(g){
  if(typeof categorizedGuideMatches==='function')return categorizedGuideMatches(g);
  const matches=g.achievements.filter(a=> (filter==='All'||(filter==='Unlocked')===g.unlocked.includes(a.id)) && [a.title,a.chapter,a.description].join(' ').toLowerCase().includes(query.trim().toLowerCase()));
  return matches.length?matches.map(a=>achievementRow(g,a,true)).join(''):empty('No achievements match this view.');
}
function challengePage(g){
  if(typeof challengeWorkbench==='function')return challengeWorkbench(g);
  return heading('Challenges',selector(g))+`<section class="panel">${sectionTitle('flag','Challenge settings',btn('challenge-create','New challenge','secondary','plus'))}
  ${g.challenges.length?g.challenges.map(c=>`<article class="challenge"><div class="challenge-top"><div class="badge level">${esc(c.level)}</div><span class="badge ${c.status==='Active'?'active-badge':''}">${esc(c.status)}</span></div><h3>${esc(c.title)}</h3><p>${esc(c.rules)}</p><div class="inline-actions">
  ${btn('challenge-status',c.status==='Ready'?'Start challenge':c.status==='Active'?'Complete challenge':'Try again','secondary',c.status==='Active'?'check':'play',`data-id="${esc(c.id)}"`)}
  ${btn('challenge-edit','Edit rules','muted','edit',`data-id="${esc(c.id)}"`)}${c.status==='Active'?btn('challenge-reset','End attempt','muted','reset',`data-id="${esc(c.id)}"`):''}</div></article>`).join(''):empty('Create a challenge with a goal, rules, and difficulty.')}</section>`;
}
function speedPage(g){
 if(typeof speedrunWorkbench==='function')return speedrunWorkbench(g);
 const c=g.clock,rows=c.route.length?c.route:c.splits.map(s=>s.label);
 return heading('Speedrun timer',selector(g))+`<div class="detail-grid speed-layout">${timerPanel(g,true)}<section class="panel">${sectionTitle('flag','Splits',`<span class="count-text">${c.splits.length} recorded</span>`)}
 ${rows.length?rows.map((label,i)=>`<div class="split-line"><span>${esc(label)}</span><b>${c.splits[i]?RunClock.format(c.splits[i].elapsed):'—'}</b></div>`).join(''):empty('Press Split during a run to mark a checkpoint, or name your splits in Run setup.')}</section></div>
 <section class="panel history">${sectionTitle('clock','Run history')}${c.history.length?c.history.map(h=>`<details class="history-row"><summary><div><strong>${esc(h.category||'Any%')}</strong><small>${esc(new Date(h.finishedAt).toLocaleString())}</small></div><b>${RunClock.format(h.total)}</b>${icon('down',16)}</summary>${h.splits.length?h.splits.map(s=>`<div class="split-line"><span>${esc(s.label)}</span><small>+${RunClock.format(s.segment)}</small><b>${RunClock.format(s.elapsed)}</b></div>`).join(''):empty('No splits recorded.')}</details>`).join(''):empty('Your completed runs and split times will appear here.')}</section>`;
}
function backupPage(){return heading('Backup')+`<section class="panel backup-panel">${sectionTitle('save','Workspace backup')}<div class="block"><p>Your games, unlocks, challenges, and runs are saved in this browser. Export a backup to move them to another device or restore them later.</p><div class="inline-actions">${btn('export','Export backup','primary','download')}${btn('import','Restore backup','secondary','upload')}</div>${storeError?btn('export-original','Download stored data','muted','download'):''}<input type="file" accept=".json,application/json" id="restore-file" hidden></div></section>`}

