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
  let testNow=Date.now();
  class TestDate extends Date { constructor(...args){super(...(args.length?args:[testNow]));} static now(){return testNow;} }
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
    console, URL, TextEncoder, crypto:webcrypto, Date:TestDate,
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
  return {ctx,run,stored,element,requests,handlers,settle,advance:ms=>{testNow+=ms;},rejectWrites:value=>{rejectWrites=value;},
    async dispatch(scope,type,event){for(const callback of handlers[scope][type]||[])await callback(event);await settle();}};
}

let count=0;
async function test(name,callback){await callback();count++;console.log('PASS '+name);}
async function main(){
  await test('real time continues through practice pauses and cannot shorten a time-limit challenge',()=>{
    const d=dashboard();d.run("const timerTest=RunClock.initial();RunClock.start(timerTest,1000);RunClock.pause(timerTest,2000)");
    assert.equal(d.run('RunClock.elapsed(timerTest,6000)'),5000);
    assert.equal(d.run('RunClock.activeElapsed(timerTest,6000)'),1000);
    d.run('RunClock.start(timerTest,7000)');
    assert.equal(d.run('RunClock.finish(timerTest,10000).realTime'),9000);
    assert.equal(d.run('timerTest.history[0].activeTime'),4000);
  });
  await test('legacy active-time clocks keep their pause semantics and valid backups',()=>{
    const d=dashboard();d.run("const oldClock={status:'idle',route:[],splits:[],history:[],accumulated:0,startedAt:null};RunClock.start(oldClock,1000);RunClock.pause(oldClock,2000)");
    assert.equal(d.run('RunClock.elapsed(oldClock,9000)'),1000);
    d.run('RunClock.start(oldClock,10000)');assert.equal(d.run('RunClock.finish(oldClock,11000).total'),2000);
    assert.equal(d.run('validWorkspace(state)'),true);
  });
  await test('undo and skipped splits preserve order while excluding incomplete comparisons',()=>{
    const d=dashboard();d.run("const t=RunClock.initial();t.route=['A','B','Finish'];RunClock.start(t,1000);RunClock.split(t,2000);RunClock.skip(t,3000)");
    assert.equal(d.run('t.splits[1].skipped'),true);assert.equal(d.run('RunClock.undo(t).label'),'B');
    d.run('RunClock.split(t,4000);const r=RunClock.finish(t,6000);r.category="Any%"');
    assert.equal(d.run('RunClock.comparisons(t,"Any%").best.total'),5000);
    assert.equal(d.run('RunClock.comparisons(t,"Any%").sumOfBest'),5000);
    d.run('RunClock.start(t,7000);RunClock.skip(t,7500);RunClock.split(t,8000);RunClock.finish(t,9000).category="Any%"');
    assert.equal(d.run('RunClock.comparisons(t,"Any%").best.total'),5000);
    d.run('t.timingMethod="Active time"');assert.equal(d.run('RunClock.comparisons(t,"Any%").best'),null);
    d.run('t.timingMethod="Real time";t.contextKey="different-board"');assert.equal(d.run('RunClock.comparisons(t,"Any%").best'),null);
  });
  await test('LiveSplit export escapes labels and preserves long elapsed hours',()=>{
    const d=dashboard();d.ctx.exportRecord={timingMethod:'Real time',splits:[{label:'A < B & C',elapsed:90061001,segment:90061001}]};
    const xml=d.run('RunClock.livesplit("Game & One","100% <hard>",exportRecord)');
    assert.match(xml,/Game &amp; One/);assert.match(xml,/100% &lt;hard&gt;/);assert.match(xml,/A &lt; B &amp; C/);assert.match(xml,/25:01:01\.0010000/);
  });
  await test('new navigation and real challenge presets render without replacing older workspace data',async()=>{
    const d=dashboard();await d.run('loadChallengePresets()');await d.settle();
    d.run("location.hash='#community';syncRoute()");assert.equal(d.run('page'),'community');assert.match(d.element('app').innerHTML,/Search games/);
    d.run("location.hash='#challenges';syncRoute()");assert.match(d.element('app').innerHTML,/Highest difficulty/);assert.match(d.element('app').innerHTML,/Metro Exodus/);
    assert(d.run('current().challenges.length')>0);assert(d.run('current().challengeWorkspace.definitions.length')>0);
    assert.equal(d.run('validWorkspace(state)'),true);
    d.run("location.hash='#speedrun';syncRoute()");assert.match(d.element('app').innerHTML,/Sum of best segments/);assert.match(d.element('app').innerHTML,/speedrun.com/);
  });
  await test('challenge start, split, undo and finish require full-run confirmation and survive restore',()=>{
    const d=dashboard();
    d.run(`const w=challengeWorkspace(current());ChallengeEngine.addDefinition(w,{id:'test-run',title:'Hard 100%',rules:'Finish the full checklist.',level:'Hard',goals:[
      {id:'finish',kind:'finish',label:'Finish',target:'',limit:0,scope:'during-attempt'},
      {id:'cp',kind:'checkpoint',label:'Reach first',target:'First',limit:0,scope:'during-attempt'},
      {id:'cp2',kind:'checkpoint',label:'Reach final',target:'Final',limit:0,scope:'during-attempt'},
      {id:'manual',kind:'manual',label:'Confirm 100%',target:'',limit:0,scope:'during-attempt'}]});
      doAction('challenge-start-linked','test-run');`);
    assert.equal(d.run('ChallengeEngine.current(w).status'),'Active');d.advance(2000);
    d.run("doAction('split-run')");assert.equal(d.run('ChallengeEngine.current(w).goals[1].result'),'pass');
    d.run("doAction('run-undo')");assert.equal(d.run('ChallengeEngine.current(w).goals[1].result'),'pending');d.advance(500);
    d.run("doAction('split-run')");d.advance(500);
    d.run("doAction('finish-run')");assert.equal(d.run('ChallengeEngine.current(w).status'),'Needs review');
    d.run("doAction('challenge-confirm-goal','manual')");assert.equal(d.run('ChallengeEngine.current(w).status'),'Completed');
    assert.equal(d.run('validWorkspace(JSON.parse(JSON.stringify(state)))'),true);
  });
  await test('real-time paused workspace validates even after active-time and RTA diverge',()=>{
    const d=dashboard();d.run("current().clock.route=['A','B'];doAction('start-run')");d.advance(1000);d.run("doAction('pause-run')");d.advance(5000);d.run("doAction('start-run')");d.advance(1000);d.run("doAction('split-run');doAction('pause-run')");
    assert.equal(d.run('validWorkspace(state)'),true);
    d.run("doAction('confirm-reset')");assert.equal(d.run('validWorkspace(state)'),true);
  });
  await test('a lookup finishing after a new attempt cannot replace its connected game',async()=>{
    const d=dashboard();let finish;d.ctx.pendingGame=new Promise(resolve=>{finish=resolve;});
    d.run('speedrunClient.game=()=>pendingGame');
    const job=d.run("srcRequest(current(),'game','abc123')");d.run("doAction('start-run')");
    finish({data:{id:'abc123',name:'Other game',weblink:'https://www.speedrun.com/other',ruleset:{defaultTiming:'realtime'}},message:'Loaded',fetchedAt:Date.now()});await job;
    assert.equal(d.run('srcSelection(current()).gameId'),'');assert.match(d.run('srcState(current()).message'),/run started/i);
  });
  await test('community category changes clear old filters and require explicit variable choices',async()=>{
    const d=dashboard();d.run(`srcState(current()).game={id:'g1',name:'Game',categories:[{id:'c1',name:'Any%',type:'per-game'}],levels:[],ruleset:{timingMethods:['realtime']},variables:[{id:'v1',name:'Version',categoryId:'',scope:'global',levelId:'',mandatory:true,defaultValue:'placeholder',values:[{id:'placeholder',label:'Please select version'},{id:'realvalue',label:'1.0'}]}]};
      current().speedrunCom=SpeedrunCom.normalizeSelection({gameId:'g1',gameName:'Game',gameUrl:'https://www.speedrun.com/game',categoryId:'old',variables:{old:'oldvalue'}})`);
    const target={dataset:{srcField:'category'},value:'c1',id:'',hasAttribute(){return false;}};
    await d.dispatch('document','change',{target});
    assert.equal(d.run('Object.keys(current().speedrunCom.variables).length'),0);
    assert.match(d.run('SpeedrunCom.validateSelection(current().speedrunCom,srcState(current()).game).join()'),/Choose Version/);
  });
  await test('clock rollback cannot reverse a displayed timer or its pause sample',()=>{
    const d=dashboard();d.run('const rollback=RunClock.initial();RunClock.start(rollback,1000)');
    assert.equal(d.run('RunClock.elapsed(rollback,2000)'),1000);assert.equal(d.run('RunClock.elapsed(rollback,1500)'),1000);
    d.run('RunClock.pause(rollback,1400)');assert.equal(d.run('rollback.accumulated'),1000);
  });
  await test('delayed Finish uses the same final checkpoint for total, RTA and active time',()=>{
    const d=dashboard();d.run("const final=RunClock.initial();final.route=['Finish'];RunClock.start(final,1000);RunClock.split(final,5000);const frozen=RunClock.finish(final,10000)");
    assert.equal(d.run('frozen.total'),4000);assert.equal(d.run('frozen.realTime'),4000);assert.equal(d.run('frozen.activeTime'),4000);
    assert.equal(d.run('RunClock.realElapsed(final,20000)'),4000);
  });
  await test('paused and imported attempts cannot set browser personal bests',()=>{
    const d=dashboard();d.run("const scoped=RunClock.initial();RunClock.start(scoped,1000);RunClock.pause(scoped,2000);RunClock.start(scoped,3000);RunClock.finish(scoped,4000).category='Any%'");
    assert.equal(d.run("RunClock.comparisons(scoped,'Any%').best"),null);
    d.run("scoped.history[0].pauseCount=0;scoped.history[0].source='Desktop companion'");assert.equal(d.run("RunClock.comparisons(scoped,'Any%').best"),null);
  });
  await test('Active-time export uses recorded RTA and rejects older pause-excluded samples',()=>{
    const d=dashboard();d.run("const practice=RunClock.initial();practice.timingMethod='Active time';practice.route=['End'];RunClock.start(practice,1000);RunClock.pause(practice,2000);RunClock.start(practice,5000);const p=RunClock.finish(practice,6000)");
    assert.equal(d.run('p.total'),2000);assert.equal(d.run('p.realTime'),5000);assert.equal(d.run('RunClock.realElapsed(practice,7000)'),5000);
    assert.match(d.run("RunClock.livesplit('Game','Practice',p)"),/00:00:05.0000000/);
    d.run('delete p.splits[0].realTime');assert.throws(()=>d.run("RunClock.livesplit('Game','Practice',p)"),/no reliable/);
  });
  await test('unknown and wrong-game Steam observations cannot establish a challenge unlock baseline',()=>{
    const d=dashboard();d.run(`const uw=challengeWorkspace(current());ChallengeEngine.addDefinition(uw,{id:'unlock-test',title:'New unlock',rules:'Unlock during this attempt',level:'Custom',goals:[{id:'a',kind:'achievement',label:'New achievement',target:'ACH_TEST',limit:0,scope:'during-attempt'}]});
      current().steamCatalog={appId:'412020',checkedUtc:new Date().toISOString(),rows:[{id:'ACH_TEST',name:'Test',description:'',status:'unknown'}]};doAction('challenge-start-linked','unlock-test')`);
    assert.equal(d.run('ChallengeEngine.current(uw).baselineKnown'),false);
    d.advance(1000);d.run("current().steamCatalog={appId:'999',checkedUtc:new Date().toISOString(),rows:[{id:'ACH_TEST',name:'Test',description:'',status:'locked'}]};observeBrowserChallengeAchievements(current())");
    assert.equal(d.run('ChallengeEngine.current(uw).baselineKnown'),false);
    d.run("current().steamCatalog={appId:'412020',checkedUtc:new Date().toISOString(),rows:[{id:'ACH_TEST',name:'Test',description:'',status:'unlocked'}]};observeBrowserChallengeAchievements(current())");
    assert.equal(d.run('ChallengeEngine.current(uw).goals[0].result'),'pending');
  });
  await test('long legacy challenge fields migrate without losing the original entry',()=>{
    const d=dashboard();d.run("current().challenges=[{id:'a'.repeat(100),title:'T'.repeat(300),rules:'R'.repeat(9000),level:'L'.repeat(200),status:'Ready'}];challengeWorkbench(current())");
    assert.equal(d.run('current().challenges[0].rules.length'),9000);assert.equal(d.run('current().challengeWorkspace.definitions[0].rules.length'),8000);assert.equal(d.run('validWorkspace(state)'),true);
  });
  console.log(count+' speedrun workbench integration checks passed.');
}
main().catch(error=>{console.error(error);process.exitCode=1;});
