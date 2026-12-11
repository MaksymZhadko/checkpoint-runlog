'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {createHash} = require('node:crypto');
const root = path.resolve(process.argv[2] || path.join(__dirname,'../companion-src/assets/tracker'));
const engine = require(path.join(root,'opportunities.js'));
const rules = JSON.parse(fs.readFileSync(path.join(root,'opportunity-rules.json'),'utf8'));
const canonical = path.join(__dirname,'../companion-src/assets/opportunity-rules.json');
const now = Date.parse('2026-12-10T18:00:00.000Z');
const manual = {appId:'412020',chapter:'Moscow',source:'manual'};
const current = {id:'exodus',name:'Exodus',description:'Complete the MOSCOW level.',status:'locked'};
const later = {id:'aurora',name:'Aurora',description:'Name the locomotive.',status:'locked'};
const evaluate = (rows,context=manual,options={}) => engine.evaluate(rows,context,rules,{now,appId:'412020',...options});
let groups = 0;
function test(name, run) { run();groups++;console.log('PASS ' + name); }

test('all nine requested categories, manual tags and deterministic multi-category suggestions', () => {
  assert.deepEqual(engine.categories.map(category => category.id),['story','challenge','playstyle','exploration','grind','quirky','multiplayer','missable','completionist']);
  assert.deepEqual(engine.categories.map(category => category.label),['Story & Progression','Challenge & Difficulty','Playstyle & Self-Imposed Rules','Collectibles & Exploration','Grind','Misc & Quirky','Multiplayer / Online','Missable & Timed','Completionist']);
  const suggested=engine.classify({id:'unknown',name:'Team challenge',description:'Win 100 online matches without dying.'},'999999',rules);
  assert.equal(suggested.inferred,true);
  for (const category of ['challenge','playstyle','grind','multiplayer']) assert(suggested.categoryIds.includes(category),category);
  assert.deepEqual(engine.classify({id:'custom',kind:'guide',name:'My personal run',categoryIds:['playstyle','grind','invalid','grind']},'999999',rules).categoryIds,['playstyle','grind']);
  assert.deepEqual(engine.classify({id:'custom',name:'An unusual experiment'},'999999',rules).categoryIds,['quirky']);
});

test('current chapter is actionable, other chapters stay separate and unknown status needs checking', () => {
  const rows=evaluate([later,current,{...current,id:'librarian',name:'Librarian',status:'unknown'}]);
  assert.equal(rows.find(row=>row.id==='exodus').availability,'available');
  assert.equal(rows.find(row=>row.id==='aurora').availability,'later');
  assert.equal(rows.find(row=>row.id==='librarian').availability,'needs-check');
  assert.match(rows.find(row=>row.id==='librarian').reason,/status is unknown/);
  assert.equal(evaluate([current],{appId:'412020',zone:'Moscow clinic',source:'manual'})[0].availability,'available');
  assert.equal(evaluate([current],{appId:'412020',source:'manual'})[0].availability,'context-needed');
});

test('completed goals and hidden spoilers are suppressed unless explicitly requested', () => {
  const hidden={id:'coachman',name:'Brakeman',description:'Detach all train cars on the MOSCOW level.',status:'locked'};
  assert.equal(evaluate([{...current,status:'unlocked'},hidden]).length,0);
  const revealed=evaluate([hidden],manual,{showHidden:true})[0];
  assert.equal(revealed.hidden,true);
  assert(revealed.categoryIds.includes('missable'));
  assert.match(revealed.warning,/before leaving/);
  assert.equal(evaluate([{...current,status:'unlocked'}],manual,{includeCompleted:true})[0].availability,'completed');
  assert.equal(evaluate([{...hidden,status:'unlocked'}],manual,{includeCompleted:true})[0].availability,'completed','earned hidden goals remain inspectable without revealing locked spoilers');
  assert.equal(evaluate([{...current,id:'custom',hidden:true}],manual).length,0);
});

test('categories do not invent live eligibility, proximity or complete cumulative goals', () => {
  const unknown={id:'unknown',name:'Collector',description:'Find all hidden items.',status:'locked'};
  assert.equal(evaluate([unknown])[0].availability,'context-needed');
  assert.equal(evaluate([{...unknown,chapter:'Moscow'}])[0].availability,'context-needed');
  const progress=evaluate([{id:'librarian',name:'Librarian',description:'Find all 70 hidden Diary pages.',status:'locked'}])[0];
  assert.equal(progress.availability,'available');
  assert.equal(progress.partial,true);
  assert.match(progress.reason,/does not guarantee the unlock/);
  assert.equal(Object.hasOwn(progress,'distance'),false);
});

test('supported game signals must be fresh and belong to the selected game', () => {
  const signal={...manual,source:'detected',updatedAt:new Date(now-30000).toISOString()};
  assert.equal(evaluate([current],signal)[0].availability,'available');
  for (const change of [{updatedAt:new Date(now-120001).toISOString()},{updatedAt:new Date(now+6000).toISOString()},{updatedAt:null},{appId:'504230'},{source:'guessed'}]) {
    assert.equal(evaluate([current],{...signal,...change})[0].availability,'context-needed');
  }
  assert.equal(evaluate([current],{...manual,updatedAt:'2000-01-01T00:00:00Z'})[0].availability,'available','explicit manual selection is not advertised as fresh telemetry');
});

test('full-run restrictions and unobserved prerequisites require confirmation', () => {
  const hardcore={id:'hardcore',name:'Hardcore',description:'Complete the game in Ranger Hardcore mode.',status:'locked'};
  const needs=evaluate([hardcore],{...manual,difficulty:'Ranger Hardcore'})[0];
  assert.equal(needs.availability,'needs-check');
  assert(needs.requirements.some(value=>/entire run/.test(value)));
  assert.equal(evaluate([hardcore],{...manual,difficulty:'Normal'})[0].availability,'later');
  const custom=JSON.parse(JSON.stringify(rules));custom.games['412020'].achievements.exodus.requires=['FIRST'];
  assert.equal(engine.evaluate([current],manual,custom,{now})[0].availability,'needs-check');
  assert.equal(engine.evaluate([current],{...manual,completedIds:['first']},custom,{now})[0].availability,'available');
});

test('Celeste side selection matters and a personal guide never pretends to be a Steam verification', () => {
  const celeste={id:'CH1',name:'Forsaken',description:'Complete Chapter 1',status:'locked'};
  const context={appId:'504230',chapter:'Forsaken City',mode:'A-Side',source:'manual'};
  assert.equal(evaluate([celeste],context,{appId:'504230',showHidden:true})[0].availability,'available');
  assert.equal(evaluate([celeste],{...context,mode:'B-Side'},{appId:'504230',showHidden:true})[0].availability,'later');
  assert.equal(evaluate([celeste],{...context,mode:''},{appId:'504230',showHidden:true})[0].availability,'needs-check');
  const guide=evaluate([{id:'my-route',name:'My chapter route',chapter:'Moscow',description:'A personal goal.',status:'locked',kind:'guide',categoryIds:['playstyle']}])[0];
  assert.equal(guide.availability,'needs-check');
  assert.match(guide.evidence,/personal checklist/);
  assert.match(guide.reason,/not a verified Steam status/);
});

test('engine remains pure and shipped metadata refers to real bundled achievement IDs', () => {
  const rows=[current,later],before=JSON.stringify({rows,manual,rules});
  evaluate(rows);
  assert.equal(JSON.stringify({rows,manual,rules}),before);
  const valid=new Set(engine.categories.map(category=>category.id));
  for (const [appId,game] of Object.entries(rules.games)) {
    const paths=[path.join(root,'steam-catalog',appId+'.json'),path.join(root,'../steam-catalog',appId+'.json'),path.join(root,'goal-catalog',appId+'.json'),path.join(root,'../goal-catalog',appId+'.json')];
    const source=paths.find(file=>fs.existsSync(file));assert(source,appId);
    const raw=JSON.parse(fs.readFileSync(source,'utf8'));
    const ids=new Set((raw.response?.achievements||raw.achievements).map(row=>row.internal_name||row.id));
    for (const [id,rule] of Object.entries(game.achievements)) {
      assert(ids.has(id),appId+'/'+id);
      assert((rule.categories||[]).every(category=>valid.has(category)),appId+'/'+id);
      assert((rule.chapters||[]).every(chapter=>game.chapters.includes(chapter)),appId+'/'+id);
      assert(/^https:\/\//.test(rule.source),appId+'/'+id);
    }
  }
  const hash = file=>createHash('sha256').update(fs.readFileSync(file)).digest('hex');
  assert.equal(hash(path.join(root,'opportunity-rules.json')),hash(canonical));
});

console.log(groups+' contextual opportunity regression groups passed for '+root);
