'use strict';

// Integration checks load the same script order as the shipped dashboard.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const {webcrypto} = require('node:crypto');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../companion-src/assets/tracker'));
const html = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
const scriptNames = [...html.matchAll(/<script\b[^>]*\bsrc="([^"]+)"[^>]*>/g)].map(match => match[1].split("?")[0]);
const labels = [
  'Story & Progression', 'Challenge & Difficulty', 'Playstyle & Self-Imposed Rules',
  'Collectibles & Exploration', 'Grind', 'Misc & Quirky', 'Multiplayer / Online',
  'Missable & Timed', 'Completionist'
];

function dashboard() {
  const stored = new Map(), elements = new Map(), handlers = {document:{}, window:{}}, microtasks = [];
  const requests = [];
  let rejectWrites = false;
  function element(id = '') {
    if (elements.has(id)) return elements.get(id);
    const attributes = new Map(), classes = new Set();
    const item = {
      id, innerHTML:'', textContent:'', value:'', checked:false, open:false, hidden:false,
      dataset:{}, style:{}, children:[],
      classList:{add(...names){names.forEach(name=>classes.add(name));}, remove(...names){names.forEach(name=>classes.delete(name));},
        contains(name){return classes.has(name);}, toggle(name,force){const enabled=force??!classes.has(name);enabled?classes.add(name):classes.delete(name);return enabled;}},
      addEventListener(){}, setAttribute(name,value){attributes.set(name,String(value));},
      getAttribute(name){return attributes.get(name)??null;}, hasAttribute(name){return attributes.has(name);},
      removeAttribute(name){attributes.delete(name);}, querySelector(){return null;}, querySelectorAll(){return [];},
      close(){this.open=false;}, showModal(){this.open=true;}, focus(){}, remove(){}, click(){},
      append(...items){this.children.push(...items);}, appendChild(child){this.children.push(child);return child;},
      insertAdjacentHTML(position,value){this.innerHTML+=value;}, closest(){return null;},
      getBoundingClientRect(){return {left:0,top:0,right:100,bottom:100};}
    };
    elements.set(id,item);
    return item;
  }
  const addHandler = (scope,type,callback)=>(handlers[scope][type]??=[]).push(callback);
  const ctx = vm.createContext({
    console, URL, TextEncoder, crypto:webcrypto,
    document:{hidden:true, title:'', body:element('body'),
      addEventListener:(type,callback)=>addHandler('document',type,callback), getElementById:element,
      createElement:tag=>element('created-'+tag+'-'+elements.size), createTextNode:text=>({textContent:text}),
      querySelector(selector){if(selector==='dialog[open]')return element('modal').open?element('modal'):null;return null;},
      querySelectorAll(){return [];}
    },
    window:{addEventListener:(type,callback)=>addHandler('window',type,callback),scrollTo(){}},
    location:{hash:'#dashboard',pathname:'/',origin:'http://localhost:8000'},history:{replaceState(){}},
    localStorage:{getItem:key=>stored.get(key)??null,setItem(key,value){if(rejectWrites)throw Error('QuotaExceededError');stored.set(key,String(value));}},
    setTimeout(){return 0;},clearTimeout(){},setInterval(){return 0;},clearInterval(){},
    queueMicrotask:callback=>microtasks.push(callback),
    async fetch(url) {
      requests.push(String(url));
      if(url==='/run-reports')return {ok:true,status:200,json:async()=>[]};
      if(String(url).startsWith('/'))return {ok:false,status:404,json:async()=>null};
      const filename=[path.join(root,String(url)),path.join(root,'..',String(url))].find(file=>fs.existsSync(file));
      return {ok:!!filename,status:filename?200:404,json:async()=>JSON.parse(fs.readFileSync(filename,'utf8'))};
    }
  });
  const run = code=>vm.runInContext(code,ctx);
  for(const name of scriptNames)vm.runInContext(fs.readFileSync(path.join(root,name),'utf8'),ctx,{filename:name});
  async function settle() {
    for(let turn=0;turn<30;turn++) {
      const pending=microtasks.splice(0);
      for(const callback of pending)await callback();
      await Promise.resolve();
      if(!microtasks.length){await Promise.resolve();if(!microtasks.length)return;}
    }
    throw Error('Dashboard work did not settle; possible render/load loop');
  }
  return {ctx,run,stored,element,requests,handlers,settle,rejectWrites:value=>{rejectWrites=value;},
    async dispatch(scope,type,event){for(const callback of handlers[scope][type]||[])await callback(event);await settle();}};
}

const plain = markup=>String(markup).replace(/<[^>]*>/g,' ').replaceAll('&amp;','&').replaceAll('&#39;',"'").replace(/\s+/g,' ').trim();
const trackerDefaults = `({version:1,category:'all',contexts:{},alerts:true,spoilers:false,pins:{},snoozeUntil:0,notified:[]})`;
async function readyDashboard(){
  const d=dashboard();
  await d.run('ensureOpportunityRules()');await d.run('loadGameCatalog(current())');await d.settle();
  d.run(`state.tracker=${trackerDefaults};save()`);
  return d;
}
function setSnapshot(d,rows){
  d.ctx.testSnapshot={format:'checkpoint.achievements/1',appId:'412020',game:'Metro Exodus',checkedUtc:'2026-12-10T12:00:00Z',rows};
  d.run("catalogCache.get('412020').live=readCatalogSnapshot(testSnapshot)");
}
function setChapter(d,chapter){
  d.ctx.testChapter=chapter;
  d.run("persistTracker(p=>{p.contexts.metro={chapter:testChapter,zone:'',difficulty:'',mode:'',followDetected:false,updatedAt:new Date().toISOString()};},{render:false})");
}
function clickTarget(attribute,dataset){return {dataset,closest:selector=>selector==='['+attribute+']'?{dataset}:null};}
let checks=0;
async function test(name,callback){await callback();checks++;console.log('PASS '+name);}

async function main(){
  await test('production scripts bootstrap and preserve all existing navigation destinations',async()=>{
    const d=dashboard();
    assert.equal(d.run('typeof ensureOpportunityRules'),'function');
    await d.run('ensureOpportunityRules()');await d.settle();
    const navigation=d.run('renderTrackerNavigation()');
    for(const group of ['Play','Plan','Tools'])assert.match(plain(navigation),new RegExp('\\b'+group+'\\b','i'));
    for(const destination of ['dashboard','library','achievements','routes','challenges','speedrun','desktop','backup'])
      assert.ok(navigation.includes('href="#'+destination+'"'),'Missing navigation destination: '+destination);
    assert.match(plain(navigation),/Available now/i);
    d.run("location.hash='#now';syncRoute()");assert.equal(d.run('page'),'now');
    d.run("location.hash='#game/celeste';syncRoute()");assert.equal(d.run('current().id'),'celeste');
    d.run("location.hash='#routes/412020';syncRoute()");assert.equal(d.run('routeUi.appId'),'412020');
    assert.ok(d.requests.every(url=>!/^https?:/.test(url)),'The tracker should not need third-party calls to open');
  });

  await test('all nine achievement categories have separate accessible filter controls',async()=>{
    const d=dashboard();await d.run('ensureOpportunityRules()');
    const markup=d.run('trackerCategoryPicker(current(),[])');
    const content=plain(markup);
    for(const label of labels)assert.ok(content.includes(label),'Missing category: '+label);
    for(const id of ['story','challenge','playstyle','exploration','grind','quirky','multiplayer','missable','completionist'])
      assert.ok(new RegExp('data-ach-category=["\']'+id+'["\']').test(markup),'Missing category control: '+id);
  });

  await test('manual context survives game switches and failed preference writes preserve the saved workspace',async()=>{
    const d=dashboard();await d.run('ensureOpportunityRules()');
    d.run(`state.tracker=${trackerDefaults};save()`);
    assert.equal(d.run("persistTracker(p=>{p.contexts.metro={chapter:'Moscow',zone:'',difficulty:'',mode:'',followDetected:false,updatedAt:new Date().toISOString()};p.contexts.celeste={chapter:'Old Site',zone:'',difficulty:'',mode:'',followDetected:false,updatedAt:new Date().toISOString()};},{render:false})"),true);
    assert.equal(d.run('trackerContext(current()).chapter'),'Moscow');
    assert.match(d.run("trackerContextChoiceOptions(current(),'difficulty')"),/Ranger Hardcore/);
    d.run("setGame('celeste')");assert.equal(d.run('trackerContext(current()).chapter'),'Old Site');
    assert.match(d.run("trackerContextForm(current())"),/A-Side/);
    assert.match(d.run("trackerContextForm(current())"),/B-Side/);
    assert.doesNotMatch(d.run("trackerContextForm(current())"),/Ranger Hardcore|Co-op/,'Curated game controls must use the game\'s own requirements');
    d.run("persistTracker(p=>{p.contexts.celeste.mode='Custom mode';},{render:false})");
    assert.match(d.run("trackerContextChoiceOptions(current(),'mode')"),/value="Custom mode" selected/,'Existing custom context must remain selectable');
    d.run("setGame('metro')");assert.equal(d.run('trackerContext(current()).chapter'),'Moscow');
    const before=d.stored.get(d.run('STORE_KEY'));
    d.rejectWrites(true);
    assert.equal(d.run("persistTracker(p=>{p.category='grind';},{render:false})"),false);
    assert.equal(d.stored.get(d.run('STORE_KEY')),before,'Storage failure must preserve the saved preferences');
    assert.equal(d.run('trackerSettings().category'),'all','Storage failure must preserve the active preferences');
  });

  await test('old workspace backups remain valid and malformed new tracker preferences are rejected',()=>{
    const d=dashboard();
    assert.equal(d.run('validWorkspace(fresh())'),true);
    assert.equal(d.run(`validWorkspace({...fresh(),tracker:${trackerDefaults}})`),true);
    for(const mutation of ["category:'fake-category'","alerts:'yes'","spoilers:1","snoozeUntil:-1","contexts:[]","pins:[]","notified:[{}]"])
      assert.equal(d.run(`validWorkspace({...fresh(),tracker:{...${trackerDefaults},${mutation}}})`),false,mutation);
  });

  await test('category and status filters compose while hidden titles remain suppressed',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[
      {id:'exodus',name:'Exodus',description:'Finish Moscow.',status:'locked'},
      {id:'crew_friend',name:'Friend of the Crew',description:'Find the guitar and teddy bear.',status:'locked'},
      {id:'coachman',name:'Brakeman',description:'Detach the train cars.',status:'locked',hidden:true},
      {id:'d1',name:'Duke',description:'Duke survives.',status:'unlocked',hidden:true}
    ]);
    d.run("page='achievements';catalogView='steam';catalogFilter='all';catalogQuery=''");
    await d.dispatch('document','click',{target:clickTarget('data-ach-category',{achCategory:'exploration'}),preventDefault(){}});
    let rendered=d.element('catalog-list').innerHTML;
    assert.match(rendered,/<strong>Friend of the Crew<\/strong>/);
    assert.doesNotMatch(rendered,/<strong>Exodus<\/strong>|<strong>Brakeman<\/strong>/);
    assert.equal(d.run('trackerSettings().category'),'exploration');
    await d.dispatch('document','click',{target:clickTarget('data-ach-category',{achCategory:'all'}),preventDefault(){}});
    await d.dispatch('document','click',{target:clickTarget('data-catalog-filter',{catalogFilter:'unlocked'}),preventDefault(){}});
    rendered=d.element('catalog-list').innerHTML;
    assert.match(rendered,/<strong>Duke<\/strong>/);
    assert.doesNotMatch(rendered,/<strong>Exodus<\/strong>|<strong>Brakeman<\/strong>/);
    d.run("showOpportunityDetails('d1')");
    assert.equal(d.element('modal').open,true,'Earned hidden achievements must still have working details');
    assert.match(d.element('modal').innerHTML,/Duke/);
  });

  await test('unknown progress and missing context never become available-now suggestions',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[{id:'exodus',name:'Exodus',description:'Finish Moscow.',status:'unknown'}]);
    assert.equal(d.run("trackerOpportunities(current()).filter(item=>item.availability==='available').length"),0);
    setChapter(d,'Moscow');
    assert.equal(d.run("trackerOpportunities(current()).find(item=>item.id==='exodus').availability"),'needs-check');
    d.run("page='now';paintOpportunities()");
    assert.match(d.element('opportunity-list').innerHTML,/Steam progress unknown/);
    assert.doesNotMatch(d.element('opportunity-list').innerHTML,/class="availability available"/);
    d.run('document.hidden=false');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),0);
  });

  await test('live context stays with its game and manual chapter changes override stale or later signals',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[{id:'exodus',name:'Exodus',description:'Finish Moscow.',status:'locked'}]);
    d.run("trackerDetectedContext={appId:'412020',source:'detected',chapter:'Moscow',zone:'',difficulty:'',mode:'',updatedAt:new Date().toISOString(),completedIds:[]}");
    assert.equal(d.run('trackerContext(current()).source'),'detected');
    d.run('paintOpportunities()');assert.equal(d.element('tracker-context-chapter').value,'Moscow','A detected chapter must appear in the current-context field');
    const chapterInput=d.element('tracker-context-chapter');chapterInput.value='Editing chapter';d.ctx.document.activeElement=chapterInput;
    d.run('paintOpportunities()');assert.equal(chapterInput.value,'Editing chapter','Polling must preserve a focused context field');d.ctx.document.activeElement=null;
    assert.equal(d.run("trackerOpportunities(current()).find(item=>item.id==='exodus').availability"),'available');
    d.run("setGame('celeste')");
    assert.equal(d.run('trackerContext(current()).chapter'),'','A Metro signal cannot select a Celeste chapter');
    assert.equal(d.run('trackerContext(current()).source'),'manual');
    d.run("setGame('metro');trackerDetectedContext.updatedAt=new Date(Date.now()-120001).toISOString()");
    assert.equal(d.run("trackerOpportunities(current()).filter(item=>item.availability==='available').length"),0,'Stale game signals cannot create available-now suggestions');
    const target=d.element('test-chapter');target.dataset.contextField='chapter';target.value='Winter';
    await d.dispatch('document','change',{target});
    assert.equal(d.run('trackerSettings().contexts.metro.followDetected'),false);
    assert.equal(d.run('trackerContext(current()).chapter'),'Winter');
    d.run("trackerDetectedContext.updatedAt=new Date().toISOString()");
    assert.equal(d.run('trackerContext(current()).source'),'manual');
    assert.equal(d.run('trackerContext(current()).chapter'),'Winter','Manual selection must remain authoritative when a new signal arrives');
  });

  await test('popup suggestions are deduplicated and respect snooze and disabled alerts',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[
      {id:'exodus',name:'Exodus',description:'Finish Moscow.',status:'locked'},
      {id:'aurora',name:'Aurora',description:'Name the locomotive.',status:'locked'}
    ]);
    setChapter(d,'Moscow');d.run('document.hidden=false');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),1);
    assert.match(d.element('opportunity-notice').innerHTML,/Exodus/);
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),0,'Polling must not repeat the same popup');
    assert.equal(d.run('trackerSettings().notified.length'),1);
    setChapter(d,'Winter');
    d.run('paintOpportunityNotice()');assert.equal(d.element('opportunity-notice').innerHTML,'','A popup from the previous chapter must disappear');
    d.run('persistTracker(p=>{p.snoozeUntil=Date.now()+60000;},{render:false})');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),0);
    d.run('persistTracker(p=>{p.snoozeUntil=0;p.alerts=false;},{render:false})');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),0);
    d.run('persistTracker(p=>{p.alerts=true;},{render:false})');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),1);
    assert.match(d.element('opportunity-notice').innerHTML,/Aurora/);
    setSnapshot(d,[{id:'aurora',name:'Aurora',description:'Name the locomotive.',status:'unlocked',unlockedUtc:'2026-12-10T11:00:00Z'}]);
    d.run('paintOpportunityNotice()');assert.equal(d.element('opportunity-notice').innerHTML,'','A popup must disappear when its goal is unlocked');
  });

  await test('a failed popup-state write can be retried after storage recovers',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[{id:'exodus',name:'Exodus',description:'Finish Moscow.',status:'locked'}]);
    setChapter(d,'Moscow');d.run('document.hidden=false');
    d.rejectWrites(true);
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),0);
    assert.equal(d.run('trackerSettings().notified.length'),0);
    d.rejectWrites(false);
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),1,'Failed storage must not suppress the future popup');
  });

  await test('disabling spoilers also removes a hidden achievement from an open popup',async()=>{
    const d=await readyDashboard();
    setSnapshot(d,[{id:'coachman',name:'Brakeman',description:'Detach the train cars.',status:'locked',hidden:true}]);
    setChapter(d,'Moscow');
    d.run('persistTracker(p=>{p.spoilers=true;},{render:false});document.hidden=false');
    assert.equal(d.run('considerOpportunityAlert(current(),trackerOpportunities(current())).length'),1);
    assert.match(d.element('opportunity-notice').innerHTML,/Brakeman/);
    const target=d.element('tracker-spoilers');target.checked=false;
    await d.dispatch('document','change',{target});
    assert.equal(d.run('trackerSettings().spoilers'),false);
    assert.doesNotMatch(d.element('opportunity-notice').innerHTML,/Brakeman/,'Hidden title must disappear when spoiler display is disabled');
  });

  console.log(checks+' navigation integration groups passed for '+root);
}

main().catch(error=>{console.error(error);process.exitCode=1;});
