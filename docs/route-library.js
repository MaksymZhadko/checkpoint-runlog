'use strict';

const routeUi = {appId:'',gameQuery:'',flagQuery:'',scope:'all',kind:'all',gameLimit:45,flagLimit:50,view:'routes',timingQuery:'',timingLimit:40};
const routePacks = new Map(), goalFiles = new Map(), routeCodes = new Map(), routeWarnings = new Map();
let routeIndex, routeIndexJob, routeLoadError='', routeMessage='', currentRouteRows=[], routeRequest=0;

function emptyRouteState(){return {owned:[],done:{},pins:{}};}
function routePersonal(){return state.routeLibrary || emptyRouteState();}
function validRouteCode(code){return typeof code==='string' && /^[A-Z][A-Z0-9]{1,23}$/i.test(code);}
function validRouteLibraryState(data){
  const dict=x=>x && typeof x==='object' && !Array.isArray(x);
  return dict(data) && Array.isArray(data.owned) && data.owned.length<=50000 &&
    data.owned.every(g=>dict(g)&&validAppNumber(g.appId)&&typeof g.name==='string'&&g.name.length<=512&&g.name.trim()) &&
    new Set(data.owned.map(g=>g.appId)).size===data.owned.length && dict(data.done) && dict(data.pins) &&
    Object.entries(data.done).every(([id,codes])=>validAppNumber(id)&&Array.isArray(codes)&&codes.length<=25000&&codes.every(validRouteCode)&&new Set(codes).size===codes.length) &&
    Object.entries(data.pins).every(([id,code])=>validAppNumber(id)&&validRouteCode(code));
}
function readLibraryCsv(input){
  const records=[];let row=[],field='',quoted=false;
  for(let i=0;i<input.length;i++){
    const c=input[i];
    if(c==='"'){
      if(quoted && input[i+1]==='"'){field+='"';i++;}
      else quoted=!quoted;
    }else if(!quoted && c===','){row.push(field);field='';}
    else if(!quoted && (c==='\n'||c==='\r')){
      if(c==='\r' && input[i+1]==='\n')i++;
      row.push(field);if(row.some(v=>v.trim()))records.push(row);row=[];field='';
    }else field+=c;
  }
  if(quoted)throw Error('CSV contains an incomplete quoted field.');
  row.push(field);if(row.some(v=>v.trim()))records.push(row);
  const header=(records.shift()||[]).map(v=>v.trim().toLowerCase());
  const id=header.findIndex(v=>['appid','app_id'].includes(v)),name=header.findIndex(v=>['name','title','game'].includes(v));
  if(id<0)throw Error('CSV requires an AppID column and can include a Name column.');
  return records.map(values=>({appId:values[id],name:values[name]}));
}
function readOwnedGames(input){
  let data;
  if(typeof input==='string'){
    const txt=input.trim();
    if(txt.startsWith('<')){
      if(/<!DOCTYPE/i.test(txt))throw Error('Use a Steam games XML export without a document type declaration.');
      const xml=new DOMParser().parseFromString(txt,'application/xml');
      if(xml.querySelector('parsererror') || xml.documentElement?.tagName!=='gamesList' || !xml.querySelector('games'))
        throw Error('Choose a Steam Community gamesList XML export.');
      data=[...xml.querySelectorAll('games > game')].map(game=>({appId:game.querySelector('appID')?.textContent,name:game.querySelector('name')?.textContent}));
    }else if(txt.startsWith('{')||txt.startsWith('['))data=JSON.parse(txt);
    else data=readLibraryCsv(txt);
  }else data=input;
  if(Array.isArray(data?.rgOwnedApps))data=data.rgOwnedApps.map(id=>({appId:id}));
  const response=data?.response;
  const items=Array.isArray(data)?data:response?.games || data?.games || (response?.game_count===0?[]:null);
  if(!Array.isArray(items)||items.length>50000)throw Error('Choose an owned-games JSON or Steam games XML file with up to 50,000 entries.');
  if(response && (!Number.isInteger(response.game_count) || response.game_count<0 || response.game_count>50000 || response.game_count!==items.length))
    throw Error('This owned-games response has an invalid or incomplete game count. Import the full games list.');
  const games=new Map();
  for(const inputItem of items){
    const item=Array.isArray(inputItem)?{appId:inputItem[0],name:inputItem[1]}:inputItem;
    if(!item || typeof item!=='object')throw Error('Each library entry needs a Steam app ID.');
    const appId=String(item.appId??item.appid??item.appID??'').trim();
    if(!validAppNumber(appId))throw Error('An entry has an invalid Steam app ID.');
    if(item.name!=null && (typeof item.name!=='string'||item.name.length>512))throw Error('An entry has an invalid game name.');
    const name=item.name?.trim() || games.get(appId)?.name || routeIndex?.catalogs[appId]?.name || 'Steam app '+appId;
    games.set(appId,{appId,name});
  }
  return [...games.values()];
}
function mergeOwnedGames(prior, additions){
  const merged=new Map(prior.map(g=>[g.appId,g]));
  for(const g of additions){
    if(g.name==='Steam app '+g.appId && merged.has(g.appId))continue;
    merged.set(g.appId,g);
  }
  return [...merged.values()].sort((a,b)=>a.name.localeCompare(b.name)||a.appId.localeCompare(b.appId));
}
async function goalCode(appId,apiId){
  const key=appId+'|'+apiId;
  if(!routeCodes.has(key)){
    const bytes=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(key));
    routeCodes.set(key,'A'+Array.from(new Uint8Array(bytes).slice(0,6),b=>b.toString(16).padStart(2,'0')).join('').toUpperCase());
  }
  return routeCodes.get(key);
}
async function routeJson(path,options){
  const res=await fetch(path,options);
  if(!res.ok)throw Error('Could not read '+path+' (HTTP '+res.status+').');
  return res.json();
}
async function ensureRouteIndex(){
  if(!routeIndexJob){
    routeIndexJob=routeJson('route-index.json').then(value=>{
      if(value?.version!==1||!Array.isArray(value.packs)||!value.catalogs)throw Error('Unsupported route index.');
      routeIndex=value;routeLoadError='';
    }).catch(err=>{routeLoadError=err.message;routeIndexJob=null;throw err;});
  }
  await routeIndexJob;
}
function routeWorkspaceGame(appId){return state.games.find(g=>appIdFor(g)===appId);}
function routeGames(){
  const games=new Map();
  const add=(appId,name)=>{if(validAppNumber(appId))games.set(appId,{appId,name});};
  for(const [id,meta] of Object.entries(routeIndex?.catalogs||{}))add(id,meta.name);
  for(const pack of routeIndex?.packs||[])for(const id of pack.appIds)if(!games.has(id))add(id,pack.name);
  for(const g of state.games)add(appIdFor(g),g.name);
  for(const g of routePersonal().owned)add(g.appId,g.name);
  return [...games.values()].sort((a,b)=>a.name.localeCompare(b.name)||a.appId.localeCompare(b.appId));
}
function packsFor(id){return (routeIndex?.packs||[]).filter(p=>p.appIds.includes(id));}
function routeCoverage(id){
  const authored=packsFor(id).reduce((n,p)=>n+p.flags,0),cat=routeIndex?.catalogs[id];
  const snap=routeWorkspaceGame(id)?.steamCatalog;
  const goals=snap?.rows.length ?? catalogCache.get(id)?.live?.rows.length ?? cat?.count ?? null;
  return {authored,goals};
}
function routeLink(url,label){
  try{const u=new URL(url);if(u.protocol!=='https:'||u.username||u.password)return '';}catch{return '';}
  return '<a class="text-link" target="_blank" rel="noopener noreferrer" href="'+esc(url)+'">'+esc(label)+' '+icon('external',13)+'</a>';
}
let timingDirectory, timingRequest;
async function fetchTimingDirectory(){
  if(!timingRequest)timingRequest=routeJson('route-directory.json').then(data=>{
    if(!Array.isArray(data.games))throw Error('Invalid timing directory.');
    timingDirectory=data;return data;
  }).catch(err=>{timingRequest=null;throw err;});
  return timingRequest;
}
function routeViewTabs(){
  return '<div class="catalog-tabs" aria-label="Route library view">'+
    [['routes','Game routes','flag'],['timing','Community timing tools','timer']].map(([v,n,i])=>'<button data-route-view="'+v+'" aria-pressed="'+(routeUi.view===v)+'" class="'+(routeUi.view===v?'active':'')+'">'+icon(i,16)+n+'</button>').join('')+'</div>';
}
function paintTimingResults(){
  const target=el('route-timing-list'); if(!target||!timingDirectory)return;
  const query=routeUi.timingQuery.trim().toLowerCase();
  const matches=timingDirectory.games.filter(g=>g.name.toLowerCase().includes(query));
  el('route-timing-count').innerHTML=matches.length+' games · '+routeLink(timingDirectory.source,'LiveSplit directory');
  target.innerHTML=matches.slice(0,routeUi.timingLimit).map(g=>'<div class="route-timing-row"><strong>'+esc(g.name)+'</strong>'+routeLink(g.url,'Integration details')+'</div>').join('')||empty('No timing tools match this game.');
  if(matches.length>routeUi.timingLimit)target.insertAdjacentHTML('beforeend','<button class="btn secondary route-retry" data-route-more-timing>Show more games</button>');
}
async function loadTimingResults(){
  try{await fetchTimingDirectory();paintTimingResults();}catch(e){if(el('route-timing-list'))el('route-timing-list').innerHTML=empty(e.message)+'<button class="btn secondary route-retry" data-route-retry-timing>Retry timing directory</button>';}
}
function routeTimingPage(){
  queueMicrotask(loadTimingResults);
  return '<section class="panel"><div class="manager-head"><div><h2>LiveSplit integrations</h2><p>Community-maintained timing tools for individual games. Open an integration to review its game support and timing rules.</p></div></div><div class="route-search-controls"><label class="search">'+icon('search',16)+'<input type="search" id="route-timing-query" aria-label="Search timing tools" placeholder="Search games" value="'+esc(routeUi.timingQuery)+'"></label><span id="route-timing-count"></span></div><div id="route-timing-list" aria-live="polite">'+empty('Loading timing tools…')+'</div></section>';
}
function routeLibraryPage(){
  const top=heading('Route library','<button type="button" class="btn secondary" data-route-import>'+icon('upload',16)+'Import Steam library</button>',
    'Find a game, follow its route flags, and pin your next objective.')+routeViewTabs()+
    '<input type="file" id="route-import-file" accept=".json,.xml,.csv,application/json,application/xml,text/xml,text/csv" hidden>';
  if(routeUi.view==='timing')return top+routeTimingPage();
  queueMicrotask(refreshRouteLibrary);
  return top+
    '<p id="route-message" role="status" class="route-message">'+esc(routeMessage)+'</p>'+
    '<div class="route-layout"><section class="panel route-directory"><div class="manager-head"><div><h2>Games</h2><p id="route-count">Loading index…</p></div></div>'+
    '<div class="route-search-controls"><label class="search">'+icon('search',16)+'<input type="search" id="route-game-query" placeholder="Search games or app ID" aria-label="Search route games" value="'+esc(routeUi.gameQuery)+'"></label>'+
    '<select id="route-scope" aria-label="Game coverage">'+routeOptions({all:'All indexed games',owned:'My imported games',authored:'Authored routes',goals:'Achievement goals',missing:'Catalog needed'},routeUi.scope)+'</select></div>'+
    '<div id="route-games"></div><details class="route-import-help"><summary>Library import formats</summary><p>Open a Steam owned-games JSON, a Steam Community games XML export, a CSV with AppID and Name, or a Checkpoint library export. Importing merges games by Steam app ID. Your library and checks are saved in this browser. You can also open your signed-in Steam Store library, save its JSON, and import the file here.</p>'+routeLink('https://store.steampowered.com/dynamicstore/userdata/','Steam Store library JSON')+
    (window.checkpointLocalCatalog?'<button type="button" class="btn secondary" data-route-installed>Import companion games</button>':'')+
    '</details></section><section class="panel route-detail" id="route-detail" aria-label="Game routes"></section></div>';
}
function routeOptions(labels,selected){return Object.entries(labels).map(([id,label])=>'<option value="'+id+'" '+(id===selected?'selected':'')+'>'+esc(label)+'</option>').join('');}
async function refreshRouteLibrary(){
  if(page!=='routes'||routeUi.view!=='routes')return;
  try{await ensureRouteIndex();}catch{if(page==='routes'&&el('route-count')){el('route-count').textContent=routeLoadError;el('route-games').innerHTML='<button class="btn secondary" data-route-retry>Retry route index</button>';}return;}
  if(page!=='routes'||routeUi.view!=='routes')return;
  const games=routeGames();
  if(!games.some(g=>g.appId===routeUi.appId)){
    const preferred=appIdFor(current());routeUi.appId=games.find(g=>g.appId===preferred)?.appId||games[0]?.appId||'';
  }
  paintRouteGames();await paintRouteDetail();
}
function paintRouteGames(){
  const target=el('route-games');if(!target)return;
  const all=routeGames(),owned=new Set(routePersonal().owned.map(x=>x.appId)),search=routeUi.gameQuery.trim().toLowerCase();
  const matches=all.filter(g=>{
    if(![g.name,g.appId].join(' ').toLowerCase().includes(search))return false;
    const c=routeCoverage(g.appId);
    return routeUi.scope==='all'||routeUi.scope==='owned'&&owned.has(g.appId)||routeUi.scope==='authored'&&c.authored>0||routeUi.scope==='goals'&&c.goals>0||routeUi.scope==='missing'&&c.goals===null;
  });
  el('route-count').textContent=matches.length+' shown in index · '+owned.size+' imported';
  target.innerHTML=matches.slice(0,routeUi.gameLimit).map(g=>{
    const c=routeCoverage(g.appId),label=c.authored?c.authored+' route flags':c.goals===null?'Catalog needed':c.goals?c.goals+' achievement goals':'No published achievements';
    return '<button type="button" data-route-game="'+g.appId+'" aria-pressed="'+(g.appId===routeUi.appId)+'"><strong>'+esc(g.name)+'</strong><span>'+esc(label)+'</span></button>';
  }).join('')||empty('No games match this view.');
  if(matches.length>routeUi.gameLimit)target.insertAdjacentHTML('beforeend','<button class="route-more" data-route-more-games>Show more games</button>');
}
function routeHeader(game){
  const coverage=routeCoverage(game.appId),packs=packsFor(game.appId);
  const match=timingDirectory?.games.find(g=>g.name.trim().toLowerCase()===game.name.trim().toLowerCase());
  return '<div class="manager-head"><div><h2>'+esc(game.name)+'</h2><p>Steam '+esc(game.appId)+' · '+coverage.authored+' authored flags · '+
    (coverage.goals===null?'Achievement catalog unavailable':coverage.goals+' achievement goals')+'</p></div></div>'+
    '<div class="route-resource-links">'+routeLink('https://steamcommunity.com/app/'+game.appId+'/guides/','Community guides')+
    (match?routeLink(match.url,'LiveSplit timing integration'):'')+packs.map(p=>'<a class="text-link" download href="route-packs/'+esc(p.file)+'">Route pack JSON</a>').join('')+'</div>';
}
async function cachedRouteFile(cache,key,path){
  if(!cache.has(key))cache.set(key,routeJson(path).catch(e=>{cache.delete(key);throw e;}));
  return cache.get(key);
}
async function flagsFor(game){
  const id=game.appId,packs=packsFor(id);
  const authored=await Promise.all(packs.map(p=>cachedRouteFile(routePacks,p.file,'route-packs/'+p.file)));
  const flags=authored.flatMap(pack=>pack.Flags.map(f=>({code:f.Code,type:'authored',name:f.Title,detail:f.Hint,area:f.Zone,
    goal:f.Achievement,requires:f.Requires||[],source:f.Source,positioned:Array.isArray(f.Position)})));
  const workspaceGame=routeWorkspaceGame(id), ref=workspaceGame||{id:catalogGameId(id)}, catalog=routeIndex.catalogs[id];
  let rows=[];routeWarnings.delete(id);
  try{
  if(bundledCatalogs.has(id)||window.checkpointLocalCatalog || workspaceGame?.steamCatalog){
    await loadGameCatalog(ref);
    rows=collectionFor(ref).rows;
    if(catalogCache.get(id)?.error&&!rows.length && (!catalog||catalog.source!=='goal'))throw Error(catalogCache.get(id).error);
  }
  if(!rows.length && catalog?.source==='goal' && catalog.count>0){
    const data=await cachedRouteFile(goalFiles,id,'goal-catalog/'+id+'.json');
    if(String(data.appId)!==id||!Array.isArray(data.achievements))throw Error('Invalid goal catalog for this game.');
    rows=data.achievements.map(a=>({id:a.id,name:a.name,description:a.description,status:'unknown'}));
  }
  }catch(err){
    if(!flags.length)throw err;
    routeWarnings.set(id,err.message);
  }
  const guides=workspaceGame?.achievements || SEEDS.find(s=>s.id===(id==='1449560'?'metro':catalogGameId(id)))?.achievements || [];
  const byName=new Map(guides.map(g=>[g.title.toLowerCase(),g]));
  const steps=await Promise.all(rows.map(async a=>({code:await goalCode(id,a.id),type:'goal',name:a.name,
    detail:a.description || 'Steam hides this unlock condition.',goal:a.id,requires:[],status:a.status,
    guide:byName.get(a.name.toLowerCase())})));
  return flags.concat(steps);
}
async function paintRouteDetail(){
  const seq=++routeRequest,target=el('route-detail');if(!target)return;
  const game=routeGames().find(g=>g.appId===routeUi.appId);
  currentRouteRows=[];
  if(!game){target.innerHTML=empty('Import a game library to get started.');return;}
  target.innerHTML=routeHeader(game)+'<div class="empty">Loading flags…</div>';
  try{
    const [rows]=await Promise.all([flagsFor(game),fetchTimingDirectory().catch(()=>null)]);if(seq!==routeRequest||page!=='routes'||routeUi.view!=='routes')return;
    currentRouteRows=rows;
    const warning=routeWarnings.get(game.appId);
    target.innerHTML=routeHeader(game)+(warning?'<p class="route-warning">'+esc(warning)+' <button class="btn muted" data-route-retry-game>Retry achievements</button></p>':'')+'<div class="route-search-controls"><label class="search">'+icon('search',16)+'<input id="route-flag-query" type="search" aria-label="Search flags" placeholder="Search code, area, or objective" value="'+esc(routeUi.flagQuery)+'"></label>'+
      '<select id="route-kind" aria-label="Flag type">'+routeOptions({all:'All flags',authored:'Authored steps',goal:'Achievement goals',pinned:'Pinned',done:'Checked'},routeUi.kind)+'</select></div><div id="route-flags"></div>';
    paintRouteFlags();paintRouteGames();
  }catch(e){
    if(seq===routeRequest&&page==='routes')target.innerHTML=routeHeader(game)+empty(e.message)+'<button class="btn secondary route-retry" data-route-retry-game>Retry game</button>';
  }
}
function paintRouteFlags(){
  const target=el('route-flags');if(!target)return;
  const id=routeUi.appId, personal=routePersonal(),pin=personal.pins[id],done=new Set(personal.done[id]||[]);
  const needle=routeUi.flagQuery.trim().toLowerCase();
  const hits=currentRouteRows.filter(f=>(routeUi.kind==='all'||routeUi.kind===f.type||routeUi.kind==='pinned'&&f.code===pin||routeUi.kind==='done'&&done.has(f.code))&&
    [f.code,f.name,f.area,f.goal,f.detail].join(' ').toLowerCase().includes(needle));
  const rows=pin?[...hits.filter(f=>f.code===pin),...hits.filter(f=>f.code!==pin)]:hits;
  target.innerHTML=rows.slice(0,routeUi.flagLimit).map(f=>{
    const pinned=pin===f.code,checked=done.has(f.code),remaining=f.requires.filter(code=>!done.has(code));
    const label=f.type==='authored'?(f.positioned?'Positioned step':'Authored step'):'Achievement goal';
    const annotation=f.type==='authored'?esc([f.area,f.goal].filter(Boolean).join(' · ')):f.status==='unlocked'?'Unlocked on Steam':f.status==='locked'?'Locked on Steam':'Steam status unknown';
    const guide=f.guide?.steps?.length?'<details><summary>Achievement guide</summary><ol>'+f.guide.steps.map(s=>'<li>'+esc(s)+'</li>').join('')+'</ol>'+routeLink(f.guide.source,'Guide source')+'</details>':'';
    return '<article class="route-flag"><div><code>'+esc(f.code)+'</code><span class="route-type">'+label+'</span>'+(pinned?'<span class="route-pinned">Pinned</span>':'')+'</div><h3>'+esc(f.name)+'</h3><p class="route-meta">'+annotation+'</p><p>'+esc(f.detail)+'</p>'+
      (f.requires.length?'<p class="route-meta">Requires '+esc(f.requires.join(' + '))+'</p>':'')+guide+'<div class="route-actions">'+
      '<button class="btn secondary" type="button" data-route-pin="'+esc(f.code)+'" aria-pressed="'+pinned+'">'+(pinned?'Unpin':'Pin')+'</button>'+
      '<button class="btn muted" type="button" data-route-check="'+esc(f.code)+'" aria-pressed="'+checked+'" '+(!checked&&remaining.length?'disabled':'')+'>'+(checked?'Checked':'Mark checked')+'</button>'+
      (f.type==='authored'?routeLink(f.source,'Source'):'')+'</div></article>';
  }).join('')||empty(currentRouteRows.length?'No flags match this view.':routeCoverage(id).goals===0?'Steam lists no achievement goals for this title. Community guides are linked above.':'This game has no bundled route. Check its community guides or import a desktop achievement snapshot to build goal flags.');
  if(rows.length>routeUi.flagLimit)target.insertAdjacentHTML('beforeend','<button class="btn secondary route-retry" data-route-more-flags>Show more flags</button>');
}
function persistRouteChange(fn){
  if(!saveAllowed)throw Error('Restore or export your existing workspace before saving route progress.');
  const latest=localStorage.getItem(STORE_KEY);
  const next=latest?JSON.parse(latest):clone(state);
  if(!validWorkspace(next))throw Error('The current workspace could not be read.');
  const personal=next.routeLibrary||emptyRouteState();fn(personal,next);
  if(!validRouteLibraryState(personal))throw Error('The route library contains invalid data.');
  next.routeLibrary=personal;
  if(!validWorkspace(next))throw Error('Could not save the updated library.');
  try{localStorage.setItem(STORE_KEY,JSON.stringify(next));}catch{throw Error('Browser storage is full or unavailable. Your previous library was kept.');}
  state=next;
}
function updateRouteFlag(code,pinAction){
  const flag=currentRouteRows.find(f=>f.code===code),id=routeUi.appId;if(!flag)return;
  persistRouteChange(p=>{
    if(pinAction){if(p.pins[id]===code)delete p.pins[id];else p.pins[id]=code;return;}
    const done=new Set(p.done[id]||[]);
    if(done.has(code)){
      done.delete(code);
      let count;
      do{count=done.size;for(const f of currentRouteRows)if(done.has(f.code)&&f.requires.some(r=>!done.has(r)))done.delete(f.code);}while(done.size<count);
    }else if(flag.requires.every(c=>done.has(c)))done.add(code);
    if(done.size)p.done[id]=[...done];else delete p.done[id];
  });paintRouteFlags();
}
let routePublicNames;
async function importRouteLibrary(data){
  const raw=typeof data==='string' && data.trimStart().startsWith('{') ? JSON.parse(data) : data;
  const owned=readOwnedGames(raw);
  const isProgress=raw?.format==='checkpoint.library-progress/1';
  let total,snapshots=[];
  if(isProgress){
    if(!Array.isArray(raw.snapshots) || raw.snapshots.length>owned.length)throw Error('This library progress file has invalid game snapshots.');
    const known=new Set(owned.map(g=>g.appId)),seen=new Set();
    snapshots=raw.snapshots.map(readCatalogSnapshot);
    for(const snap of snapshots){
      if(!known.has(snap.appId)||seen.has(snap.appId))throw Error('Each snapshot must belong to a different game in this library.');
      seen.add(snap.appId);
    }
  }
  if(owned.some(g=>g.name==='Steam app '+g.appId)){
    if(!routePublicNames)routePublicNames=routeJson('app-names.json').catch(()=>{routePublicNames=null;return {};});
    const names=await routePublicNames;
    for(const g of owned)if(g.name==='Steam app '+g.appId && typeof names[g.appId]==='string')g.name=names[g.appId].slice(0,512);
  }
  // Resolve names before the single save, then merge into the latest workspace
  // so edits made while the name file was loading are retained.
  persistRouteChange((personal,workspace)=>{
    personal.owned=mergeOwnedGames(personal.owned,owned);total=personal.owned.length;
    for(const snap of snapshots)applyCatalogSnapshot(workspace,snap);
  });
  routeUi.view='routes';routeMessage='Read '+owned.length+' games · '+total+' in your imported library.'+(isProgress?' Checked Steam snapshots for '+raw.snapshots.length+' games.':'');
  if(owned.length){routeUi.scope='owned';routeUi.gameQuery='';routeUi.gameLimit=45;
    if(!owned.some(g=>g.appId===routeUi.appId))routeUi.appId=owned[0].appId;}
  render();
}
document.addEventListener('click',async e=>{
  const hit=e.target.closest('button');if(!hit||page!=='routes')return;
  const d=hit.dataset;
  try{
    if(d.routeView){routeUi.view=d.routeView;render();return;}
    if('routeMoreTiming' in d){routeUi.timingLimit+=40;paintTimingResults();return;}
    if('routeRetryTiming' in d){await loadTimingResults();return;}
    if('routeImport' in d){el('route-import-file').click();return;}
    if('routeInstalled' in d){await importRouteLibrary(await routeJson('/local-games',{cache:'no-store',headers:{'X-Checkpoint-Local':'1'}}));return;}
    if('routeRetry' in d){await refreshRouteLibrary();return;}
    if('routeRetryGame' in d){const g=routeWorkspaceGame(routeUi.appId)||{id:catalogGameId(routeUi.appId)};await loadGameCatalog(g,true);await paintRouteDetail();return;}
    if(d.routeGame){routeUi.appId=d.routeGame;routeUi.flagQuery='';routeUi.kind='all';routeUi.flagLimit=50;history.replaceState(null,'','#routes/'+d.routeGame);paintRouteGames();await paintRouteDetail();return;}
    if('routeMoreGames' in d){routeUi.gameLimit+=45;paintRouteGames();return;}
    if('routeMoreFlags' in d){routeUi.flagLimit+=50;paintRouteFlags();return;}
    if(d.routePin||d.routeCheck)updateRouteFlag(d.routePin||d.routeCheck,!!d.routePin);
  }catch(err){toast(err.message);}
});
document.addEventListener('input',e=>{
  if(e.target.id==='route-timing-query'){routeUi.timingQuery=e.target.value;routeUi.timingLimit=40;paintTimingResults();}
  if(e.target.id==='route-game-query'){routeUi.gameQuery=e.target.value;routeUi.gameLimit=45;paintRouteGames();}
  if(e.target.id==='route-flag-query'){routeUi.flagQuery=e.target.value;routeUi.flagLimit=50;paintRouteFlags();}
});
document.addEventListener('change',async e=>{
  const node=e.target;
  if(node.id==='route-scope'){routeUi.scope=node.value;routeUi.gameLimit=45;paintRouteGames();}
  if(node.id==='route-kind'){routeUi.kind=node.value;routeUi.flagLimit=50;paintRouteFlags();}
  if(node.id==='route-import-file'){
    const file=node.files?.[0];node.value='';if(!file)return;
    try{
      if(file.size>16*1024*1024)throw Error('Choose an owned-games export smaller than 16 MiB.');
      await importRouteLibrary(await file.text());
    }catch(err){toast(err instanceof SyntaxError?'The file contains invalid JSON.':err.message);}
  }
});
