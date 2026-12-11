'use strict';

const seedAppIds = {metro:'412020', hollow:'367520', celeste:'504230'};
const bundledCatalogs = new Set(['412020','1449560','367520','504230']);
const catalogCache = new Map();
const catalogLoads = new Map();
let catalogView = 'steam', catalogFilter = 'all', catalogQuery = '';

function appIdFor(game) {
  if (Object.hasOwn(seedAppIds,game.id)) return seedAppIds[game.id];
  const match = /^steam-([1-9]\d{0,9})$/.exec(game.id);
  return match ? match[1] : null;
}
function catalogGameId(id) {
  return Object.keys(seedAppIds).find(key=>seedAppIds[key]===id) || 'steam-'+id;
}
function validAppNumber(id) { return typeof id==='string' && /^[1-9]\d{0,9}$/.test(id) && Number(id)<=4294967295; }
function checkedTime(text) {
  if(typeof text!=='string' || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/.test(text))return false;
  const time=Date.parse(text);
  // Date.parse normalizes impossible dates such as February 30. Keep snapshots
  // chronological only when their UTC date and time survive a round trip.
  return Number.isFinite(time) && new Date(time).toISOString().slice(0,19)===text.slice(0,19);
}
function safeSteamIcon(value) {
  if (!value) return '';
  try {
    const u=new URL(value);
    return u.protocol==='https:' && !u.username && !u.password && !u.port &&
      /(^|\.)(steamstatic\.com|steamusercontent\.com|akamaihd\.net)$/.test(u.hostname) &&
      /\/[a-f\d]{40}\.(jpg|png)$/i.test(u.pathname) ? u.href : '';
  } catch {return '';}
}
function readCatalogSnapshot(raw) {
  if (!raw || raw.format!=='checkpoint.achievements/1' || !validAppNumber(raw.appId) ||
      typeof raw.game!=='string' || !raw.game.trim() || raw.game.length>256 ||
      (raw.checkedUtc!=null && !checkedTime(raw.checkedUtc)) ||
      (raw.accountId!=null && (typeof raw.accountId!=='string'||!/^[0-9]{17}$/.test(raw.accountId))) || !Array.isArray(raw.rows) || !raw.rows.length || raw.rows.length>20000)
    throw Error('Choose a valid Checkpoint achievement snapshot.');
  const ids=new Set(), rows=raw.rows.map(a=>{
    if(!a || typeof a.id!=='string' || !a.id.trim() || a.id.length>256 || ids.has(a.id) ||
       typeof a.name!=='string' || !a.name.trim() || a.name.length>512 ||
       (a.description!=null && (typeof a.description!=='string' || a.description.length>8192)) ||
       !['locked','unlocked','unknown'].includes(a.status) || (a.status!=='unknown' && !raw.checkedUtc) ||
       (a.percent!=null && (!Number.isFinite(a.percent)||a.percent<0||a.percent>100)))
      throw Error('The achievement snapshot has an invalid entry or an unverified personal status.');
    ids.add(a.id);
    if(a.hidden!=null && typeof a.hidden!=='boolean')throw Error('The achievement snapshot has an invalid hidden flag.');
    return {id:a.id,name:a.name,description:a.description||'',status:a.status,percent:a.percent??null,icon:safeSteamIcon(a.icon),hidden:a.hidden===true};
  });
  return {format:raw.format,appId:raw.appId,game:raw.game.trim(),checkedUtc:raw.checkedUtc||null,rows,...(raw.accountId?{accountId:raw.accountId}:{})};
}
function applyCatalogSnapshot(next,snapshot) {
  const gameId=catalogGameId(snapshot.appId);
  let g=next.games.find(item=>item.id===gameId);
  if(!g){
    const seed=SEEDS.find(s=>s.id===(snapshot.appId==='1449560'?'metro':gameId));
    g=prepare(seed?clone(seed):{id:gameId,name:snapshot.game,genre:'',platform:'PC',art:'',listing:'',routeLabel:'Campaign milestones',chapters:[],achievements:[],challenges:[]});
    g.id=gameId;g.name=snapshot.game;g.listing='https://steamcommunity.com/achievements/'+snapshot.appId;next.games.push(g);
  }
  if(g.steamCatalog?.checkedUtc && (!snapshot.checkedUtc || Date.parse(snapshot.checkedUtc)<Date.parse(g.steamCatalog.checkedUtc))) {
    return {changed:false,message:'Your saved personal snapshot is newer. Its achievement states were kept.'};
  }
  if(JSON.stringify(g.steamCatalog)===JSON.stringify(snapshot))return {changed:false,message:'This achievement snapshot is already available.'};
  g.steamCatalog=snapshot;
  const earned=new Set(snapshot.rows.filter(r=>r.status==='unlocked').map(r=>r.name.toLowerCase()));
  for(const a of g.achievements)if(earned.has(a.title.toLowerCase()) && !g.unlocked.includes(a.id))g.unlocked.push(a.id);
  return {changed:true,message:'Imported '+snapshot.rows.length+' Steam achievements for '+g.name+'.'};
}
function mergeAchievementSnapshot(workspace,raw) {
  const next=clone(workspace);
  const result=applyCatalogSnapshot(next,readCatalogSnapshot(raw));
  if(result.changed && !validWorkspace(next))throw Error('Could not save this snapshot into your current workspace.');
  return {...result,workspace:result.changed?next:workspace};
}
function observeReportCatalog(game,raw) {
  if(!checkedTime(raw.steamCheckedUtc) || !Array.isArray(raw.steamUnlocked) || !Array.isArray(raw.lockedAchievements))return;
  if(![raw.steamUnlocked,raw.lockedAchievements].every(a=>a.length<=20000 && a.every(s=>typeof s==='string'&&s.length<=1024)))return;
  if(game.steamObservation?.checkedUtc && Date.parse(game.steamObservation.checkedUtc)>=Date.parse(raw.steamCheckedUtc))return;
  game.steamObservation={checkedUtc:raw.steamCheckedUtc, unlocked:raw.steamUnlocked, locked:raw.lockedAchievements};
}
function catalogTabs(game){
  if(!appIdFor(game))return '';
  return '<div class="catalog-tabs" aria-label="Achievement view">'+['steam','guides'].map(k=>
    '<button class="'+(catalogView===k?'active':'')+'" data-catalog-view="'+k+'" aria-pressed="'+(catalogView===k)+'">'+icon(k==='steam'?'layers':'book',17)+(k==='steam'?'Steam database':'My guides')+'</button>').join('')+'</div>';
}
function collectionFor(game) {
  const id=appIdFor(game),cache=catalogCache.get(id);
  const snapshot=cache?.live || game.steamCatalog;
  // An active local account is authoritative even when its personal status is unavailable.
  const report=cache?.live ? null : game.steamObservation;
  const obs=checkedTime(report?.checkedUtc) && Array.isArray(report.locked) && Array.isArray(report.unlocked) &&
    (!snapshot?.checkedUtc || Date.parse(report.checkedUtc)>Date.parse(snapshot.checkedUtc)) ? report : null;
  const known=new Map((cache?.seed||[]).map(r=>[r.id,r]));
  const rows=(snapshot?.rows||cache?.seed||[]).map(r=>{
    const base=known.get(r.id);
    return {...r,icon:base?.icon || safeSteamIcon(r.icon),hidden:base?.hidden===true||r.hidden===true};
  });
  if(obs){
    const yes=new Set(obs.unlocked.map(s=>String(s).toLowerCase())), no=new Set(obs.locked.map(s=>String(s).toLowerCase()));
    for(const r of rows){const name=r.name.toLowerCase();if(yes.has(name))r.status='unlocked';else if(no.has(name))r.status='locked';else r.status='unknown';}
  }
  return {rows,checkedUtc:obs?.checkedUtc||snapshot?.checkedUtc||null};
}
async function loadGameCatalog(g,force=false) {
  const id=appIdFor(g);if(!id)return;
  if(catalogLoads.has(id))return catalogLoads.get(id);
  const entry=catalogCache.get(id)||{};
  if(!force && entry.at && (Date.now()-entry.at<15000 || (!entry.error && !window.checkpointLocalCatalog)))return;
  let settled;catalogLoads.set(id,new Promise(resolve=>{settled=resolve;}));
  catalogCache.set(id,entry);entry.error='';
  try {
    if(!entry.seed && bundledCatalogs.has(id)){
      const r=await fetch('steam-catalog/'+id+'.json');if(!r.ok)throw Error('The bundled Steam database could not be loaded.');
      const body=await r.json();
      entry.seed=body.response.achievements.filter(a=>!a.archived).map(a=>{
        const iconName=String(a.icon||''),p=parseFloat(a.player_percent_unlocked);
        return {id:a.internal_name,name:a.localized_name||a.internal_name,description:a.localized_desc||'',hidden:a.hidden===true,status:'unknown',percent:Number.isFinite(p)?p:null,
          icon:/^[a-f\d]{40}\.jpg$/i.test(iconName)?'steam-catalog/icons/'+iconName:''};
      });
    }
    if(!entry.seed && !bundledCatalogs.has(id) && typeof loadSupplementalCatalog==='function')entry.seed=await loadSupplementalCatalog(id);
    if(window.checkpointLocalCatalog){
      const r=await fetch('/achievement-catalog/'+id,{cache:'no-store',headers:{'X-Checkpoint-Local':'1'}});
      if(r.ok){const raw=await r.json();entry.live=readCatalogSnapshot(raw);}
      else if(r.status===404)delete entry.live;
      else throw Error('The companion could not read its achievement cache.');
    }
  } catch(e){entry.error=e.message;}
  finally{entry.at=Date.now();catalogLoads.delete(id);settled();if(page==='achievements' && appIdFor(current())===id && catalogView==='steam')paintCatalog();if(typeof paintOpportunities==='function' && appIdFor(current())===id)paintOpportunities();}
}
function catalogPage(g){
  if(typeof categorizedCatalogPage==='function')return categorizedCatalogPage(g);
  queueMicrotask(()=>{if(page==='achievements' && catalogView==='steam' && current().id===g.id){paintCatalog();loadGameCatalog(g);}});
  return heading('Achievements',selector(g))+catalogTabs(g)+
    '<section class="panel"><div class="manager-head"><div><h2>Steam achievement database</h2><p id="catalog-summary"></p></div></div>'+
    '<div class="filter-bar"><div class="tabs">'+['all','unlocked','locked','unknown'].map(k=>'<button data-catalog-filter="'+k+'" class="'+(catalogFilter===k?'selected':'')+'" aria-pressed="'+(catalogFilter===k)+'">'+k[0].toUpperCase()+k.slice(1)+'</button>').join('')+
    '</div><label class="search">'+icon('search',16)+'<input id="catalog-search" type="search" aria-label="Search Steam database" placeholder="Search Steam database" value="'+esc(catalogQuery)+'"></label></div><div id="catalog-list"></div></section>';
}
function paintCatalog(){
  if(typeof paintCategorizedCatalog==='function'){paintCategorizedCatalog();return;}
  const list=el('catalog-list'),summary=el('catalog-summary');if(!list||!summary)return;
  const g=current(),id=appIdFor(g),{rows,checkedUtc}=collectionFor(g);
  const earned=rows.filter(r=>r.status==='unlocked').length,unknown=rows.filter(r=>r.status==='unknown').length;
  summary.textContent=rows.length+' achievements · '+(checkedUtc?earned+' unlocked · '+(rows.length-earned-unknown)+' locked · '+unknown+' unknown · Checked '+new Date(checkedUtc).toLocaleString():'Personal status unknown. '+(window.checkpointLocalCatalog?'Check Steam in the companion to load your unlocks.':'Import a companion snapshot to see your unlocks.'));
  const match=rows.filter(a=>(catalogFilter==='all'||a.status===catalogFilter) && [a.name,a.description,a.id].join(' ').toLowerCase().includes(catalogQuery.trim().toLowerCase()));
  const failure=catalogCache.get(id)?.error;
  if(failure) {
    const retry=document.createElement('button');
    retry.type='button';retry.className='btn secondary';retry.dataset.catalogRetry='';retry.textContent='Retry Steam database';
    summary.append(document.createTextNode(' '+failure+' '),retry);
  }
  const glyph=icon('trophy',21);
  list.innerHTML=match.length ? match.map(a=>'<div class="steam-row"><span class="steam-art">'+(a.icon?'<img loading="lazy" alt="" src="'+esc(a.icon)+'">':glyph)+'</span><span class="row-info"><strong>'+esc(a.name)+'</strong><span>'+esc(a.description||'Hidden achievement')+'</span></span><span class="steam-state '+a.status+'">'+a.status[0].toUpperCase()+a.status.slice(1)+'</span></div>').join('') :
    empty(rows.length?'No achievements match this filter.':catalogCache.get(id)?.error || (catalogLoads.has(id)||bundledCatalogs.has(id)&&!catalogCache.get(id)?.at?'Loading Steam database…':'Import a Steam snapshot from the desktop companion to see this game’s achievements.'));
}
document.addEventListener('click',e=>{
  const toggle=e.target.closest('[data-catalog-view]'),f=e.target.closest('[data-catalog-filter]');
  if(e.target.closest('[data-open-guides]'))catalogView='guides';
  if(e.target.closest('[data-catalog-retry]'))loadGameCatalog(current(),true);
  if(toggle){catalogView=toggle.dataset.catalogView;render();}
  if(f){catalogFilter=f.dataset.catalogFilter;render();}
});
document.addEventListener('input',e=>{if(e.target.id==='catalog-search'){catalogQuery=e.target.value;paintCatalog();}});
