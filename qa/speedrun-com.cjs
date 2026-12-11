'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = process.argv[2] || path.join(__dirname, '../docs');
const sandbox = vm.createContext({URL, setTimeout, clearTimeout, AbortController, console});
vm.runInContext(fs.readFileSync(path.join(root, 'speedrun-com.js'), 'utf8') + '\nglobalThis.SRC = SpeedrunCom;', sandbox);
const src = sandbox.SRC;
let checks = 0;
function test(name, fn) { fn(); checks++; console.log('PASS ' + name); }
const rawGame = {
  id:'game1234', names:{international:'Fixture game'}, weblink:'https://www.speedrun.com/fixture',
  ruleset:{'run-times':['realtime','ingame'], 'default-time':'ingame', 'require-video':true},
  categories:{data:[{id:'cat12345',name:'100%',type:'per-game',rules:'Complete the chosen category.'},
    {id:'catlevel',name:'Clear',type:'per-level',rules:'Reach the level end.'}]},
  levels:{data:[{id:'level123',name:'Chapter 1'}]},
  variables:{data:[
    {id:'version1',name:'Version',scope:{type:'global'},mandatory:true,values:{values:{versionA:{label:'Current'},versionB:{label:'Legacy'}},default:'versionA'}},
    {id:'fullgame',name:'Difficulty',scope:{type:'full-game'},category:'cat12345',mandatory:true,values:{values:{hardmode:{label:'Hard',rules:'Hard only.'}}}},
    {id:'levelvar',name:'Level rules',scope:{type:'single-level',level:'level123'},category:'catlevel',mandatory:true,values:{values:{standard:{label:'Standard'}}}},
    {id:'alllevel',name:'All levels',scope:{type:'all-levels'},mandatory:false,values:{values:{optvalue:{label:'Option'}}}}
  ]}
};
const game = src.parseGame(rawGame,true);
const selection = {gameId:'game1234',gameName:'Fixture game',gameUrl:'https://www.speedrun.com/fixture',categoryId:'cat12345',categoryName:'100%',categoryType:'per-game',levelId:'',timingMethod:'ingame',variables:{version1:'versionA',fullgame:'hardmode'}};
const rawBoard = {
  game:'game1234',category:'cat12345',level:null,timing:'ingame',values:{version1:'versionA',fullgame:'hardmode'},weblink:'https://www.speedrun.com/fixture',
  players:{data:[{id:'player12',names:{international:'Example runner'}}]},
  runs:[{place:1,run:{id:'run12345',players:[{id:'player12'},{name:'Guest runner'}],times:{ingame_t:12.345,realtime_t:99,primary_t:99},weblink:'https://www.speedrun.com/fixture/runs/run12345',status:{status:'verified'},date:'2026-12-10'}}]
};
const response = (data, status=200, retry='') => ({ok:status===200,status,headers:{get:key=>key==='Retry-After'?retry:null},text:async()=>JSON.stringify({data})});

(async()=>{
  test('public URL guard rejects credentials, alternate hosts and executable schemes',()=>{
    assert.equal(src.safeWebUrl('https://www.speedrun.com/celeste'),'https://www.speedrun.com/celeste');
    for(const url of ['javascript:alert(1)','https://speedrun.com.evil.test/x','http://speedrun.com/x','https://user@speedrun.com/x','https://speedrun.com:444/x',' https://speedrun.com/x']) assert.equal(src.safeWebUrl(url),'');
  });
  test('game metadata retains official timing, rules and required variables',()=>{
    assert.equal(game.ruleset.defaultTiming,'ingame'); assert.equal(game.ruleset.requireVideo,true);
    assert.equal(game.categories[0].rules,'Complete the chosen category.'); assert.equal(game.variables[1].values[0].rules,'Hard only.');
    assert.throws(()=>src.parseGame({...rawGame,categories:{}},true),/include/);
  });
  test('variable applicability distinguishes category, full game and individual level scopes',()=>{
    assert.equal(src.applicableVariables(game,selection).map(v=>v.id).join(','),'version1,fullgame');
    const il={...selection,categoryId:'catlevel',categoryType:'per-level',levelId:'level123'};
    assert.equal(src.applicableVariables(game,il).map(v=>v.id).join(','),'version1,levelvar,alllevel');
  });
  test('required selections cannot silently inherit an API default',()=>{
    assert.equal(src.validateSelection(selection,game).length,0);
    assert.equal(src.validateSelection({...selection,variables:{}},game).length,2);
    assert(src.validateSelection({...selection,variables:{...selection.variables,levelvar:'standard'}},game).some(s=>/does not apply/.test(s)));
    assert(src.validateSelection({...selection,timingMethod:'realtime_noloads'},game).some(s=>/timing/.test(s)));
    assert(src.validateSelection({...selection,gameId:'other123'},game).length>0);
    assert(src.validateSelection({...selection,categoryId:'catlevel',categoryType:'per-level',levelId:''},game).some(s=>/level/.test(s)));
  });
  test('leaderboard routes only interpolate validated IDs and sort filter keys',()=>{
    assert.equal(src.leaderboardPath(selection),'leaderboards/game1234/category/cat12345?top=10&embed=players&timing=ingame&var-fullgame=hardmode&var-version1=versionA');
    assert.match(src.leaderboardPath({...selection,categoryType:'per-level',levelId:'level123'}),/\/level\/level123\/cat12345/);
    assert.throws(()=>src.leaderboardPath({...selection,gameId:'../users'}),/Choose/);
  });
  test('leaderboards use the chosen timing field and preserve unknown times',()=>{
    const parsed=src.parseLeaderboard(rawBoard,selection);
    assert.equal(parsed.runs[0].timeMs,12345); assert.equal(parsed.runs[0].players,'Example runner, Guest runner');
    assert.equal(parsed.runs[0].verified,true);
    const missing=structuredClone(rawBoard);delete missing.runs[0].run.times.ingame_t;
    assert.equal(src.parseLeaderboard(missing,selection).runs[0].timeMs,null);
  });
  test('mismatched category, timing or variable responses are rejected',()=>{
    assert.throws(()=>src.parseLeaderboard({...rawBoard,category:'different'},selection),/different selection/);
    assert.throws(()=>src.parseLeaderboard({...rawBoard,timing:'realtime'},selection),/different selection/);
    assert.throws(()=>src.parseLeaderboard({...rawBoard,values:{}},selection),/filters/);
  });
  let now=1700000000000,calls=0;
  const saved = new Map();const storage={getItem:key=>saved.get(key),setItem:(key,val)=>saved.set(key,val)};
  let mode='ok';
  const fetch=async(url,options)=>{
    calls++;assert.equal(options.method,'GET');assert.equal(options.credentials,'omit');assert.equal(options.redirect,'error');
    assert.match(url,/^https:\/\/www\.speedrun\.com\/api\/v1\//);
    if(mode==='offline')throw new Error('Offline');
    if(mode==='limit')return response(null,429,'60');
    return response(rawGame);
  };
  const client=src.createClient({fetch,storage,now:()=>now});
  let result=await client.game('game1234');
  test('anonymous GET succeeds and caches validated metadata',()=>{assert.equal(result.cached,false);assert.equal(result.data.id,'game1234');assert.equal(calls,1);});
  result=await client.game('game1234');
  test('fresh cache avoids duplicate API requests',()=>{assert.equal(result.cached,true);assert.equal(result.stale,false);assert.equal(calls,1);});
  now+=7*3600000;mode='offline';result=await client.game('game1234');
  test('offline fallback keeps retrieval time and explicitly marks saved rules stale',()=>{assert.equal(result.stale,true);assert.equal(result.fetchedAt,1700000000000);assert.match(result.message,/saved data/);});
  mode='limit';result=await client.game('game1234',true);const before=calls;result=await client.game('game1234',true);
  test('rate limits enforce a cooldown even with a stale cache',()=>{assert.equal(calls,before);assert.equal(result.stale,true);assert(client.retryAt()>now);});
  now+=31*86400000;mode='offline';await assert.rejects(client.game('game1234'),/Offline/);checks++;console.log('PASS expired cache never masquerades as current rules');
  const restored=src.createClient({fetch:async()=>{throw new Error('offline');},storage,now:()=>1700000000000+1000});
  result=await restored.game('game1234');
  test('persisted cache restores without a network request',()=>{assert.equal(result.cached,true);assert.equal(result.stale,false);});
  let complete;
  const capture=src.createClient({storage:null,fetch:()=>new Promise(resolve=>{complete=resolve;})});
  const mutable=structuredClone(selection);const pending=capture.leaderboard(mutable);mutable.variables.fullgame='changed';mutable.categoryId='othercat';complete(response(rawBoard));
  result=await pending;
  test('in-flight leaderboard reads capture their original selection',()=>{assert.equal(result.data.categoryId,'cat12345');assert.equal(result.data.variables.fullgame,'hardmode');});
  let concurrentCalls=0,finish;
  const dedupe=src.createClient({storage:null,fetch:()=>{concurrentCalls++;return new Promise(resolve=>{finish=resolve;});}});
  const first=dedupe.game('game1234'),second=dedupe.game('game1234');finish(response(rawGame));await Promise.all([first,second]);
  test('identical in-flight requests share one response',()=>assert.equal(concurrentCalls,1));
  await assert.rejects(client.game('../users'),/valid/);await assert.rejects(client.searchGames('x'),/two characters/);checks++;console.log('PASS invalid IDs and short searches fail before networking');
  console.log(checks+' speedrun.com browser checks passed.');
})().catch(error=>{console.error(error);process.exitCode=1;});
