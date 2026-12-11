// Exercise persistence failures and asynchronous imports against either dashboard.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const {webcrypto} = require('node:crypto');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../companion-src/assets/tracker'));

function dashboard() {
  const stored = new Map(), elements = new Map(), messages = [];
  let rejectWrites = false, fetchHandler = async url => { throw Error('Unexpected request: ' + url); };
  function element(id) {
    if (!elements.has(id)) elements.set(id, {
      innerHTML:'', textContent:'', open:false, dataset:{},
      classList:{add(){},remove(){}}, addEventListener(){}, setAttribute(){},
      close(){this.open=false;}, showModal(){this.open=true;}, querySelector(){return null;}
    });
    return elements.get(id);
  }
  const ctx = vm.createContext({
    console, URL, TextEncoder, crypto:webcrypto, messages,
    document:{hidden:false, addEventListener(){}, getElementById:element, querySelector(){return null;}},
    window:{addEventListener(){},scrollTo(){}},
    location:{hash:'#dashboard'}, history:{replaceState(){}},
    localStorage:{
      getItem:key=>stored.get(key)??null,
      setItem(key,value){if(rejectWrites)throw Error('QuotaExceededError');stored.set(key,value);}
    },
    setTimeout(){return 0;}, clearTimeout(){}, setInterval(){return 0;}, queueMicrotask(){},
    fetch:(...args)=>fetchHandler(...args)
  });
  const run = code=>vm.runInContext(code,ctx);
  for (const name of ['seed.js','timer.js','icons.js','validation.js','steam-catalog.js','route-library.js','app.js','desktop-bridge.js']) {
    vm.runInContext(fs.readFileSync(path.join(root,name),'utf8'),ctx,{filename:name});
  }
  run('render=()=>{};syncRoute=()=>{};go=()=>{};toast=message=>messages.push(message)');
  vm.runInContext(fs.readFileSync(path.join(root,'actions.js'),'utf8'),ctx,{filename:'actions.js'});
  run('save()');
  return {ctx, run, stored, messages, element,
    rejectWrites(value){rejectWrites=value;}, setFetch(handler){fetchHandler=handler;}};
}

const snapshot = {
  format:'checkpoint.achievements/1', appId:'400', game:'Portal',
  checkedUtc:'2026-12-06T15:00:00.1234567Z',
  rows:[{id:'GOAL',name:'A test goal',description:'A test condition',status:'unlocked'}]
};
const report = {
  format:'checkpoint.desktop/1',id:'e91151e2-796a-43e4-ac10-3a9273835e68',
  appId:'412020',game:'Metro Exodus',category:'Any%',startSource:'Game launch',endSource:'Manual',
  outcome:'Completed',startedUtc:'2026-12-06T15:00:00.1234567Z',finishedUtc:'2026-12-06T15:00:02.1234567Z',
  durationMs:1500,splits:[],steamUnlocked:[],flags:[]
};

let failures=0;
async function test(name,check) {
  try {await check();console.log('PASS '+name);}
  catch(error){failures++;console.error('FAIL '+name+'\n'+error.stack);}
}

async function main() {
  await test('a failed backup restore preserves the active workspace and can be retried',()=>{
    const d=dashboard();
    const prior=d.run('JSON.stringify(state)'), saved=d.stored.get(d.run('STORE_KEY'));
    d.run('pendingBackup=clone(state);pendingBackup.games[0].name="Restored title";dialog.open=true;dialog.dataset.game=current().id');
    d.rejectWrites(true);
    d.run('doAction("confirm-restore")');
    assert.ok(d.run('JSON.stringify(state)')===prior,'Failed restore must not replace the active session');
    assert.equal(d.stored.get(d.run('STORE_KEY')),saved,'Existing saved data must survive a storage failure');
    assert.equal(d.run('pendingBackup.games[0].name'),'Restored title');
    assert.equal(d.element('modal').open,true);
    assert(!d.messages.includes('Workspace restored.'));
    d.rejectWrites(false);
    d.run('doAction("confirm-restore")');
    assert.equal(d.run('current().name'),'Restored title');
    assert.equal(JSON.parse(d.stored.get(d.run('STORE_KEY'))).games[0].name,'Restored title');
    assert.equal(d.run('pendingBackup'),null);
    assert.equal(d.element('modal').open,false);
    assert(d.messages.includes('Workspace restored.'));
  });

  await test('library-progress imports save resolved names and preserve edits made during lookup',async()=>{
    const d=dashboard();
    let finishLookup, startedLookup;
    const lookupStarted=new Promise(resolve=>{startedLookup=resolve;});
    d.setFetch(async url=>{
      assert.equal(url,'app-names.json');
      return {ok:true,json:()=>{startedLookup();return new Promise(resolve=>{finishLookup=resolve;});}};
    });
    d.ctx.batch={format:'checkpoint.library-progress/1',games:[{appId:'400'}],snapshots:[snapshot]};
    const job=d.run('importRouteLibrary(batch)');
    await lookupStarted;
    d.run('current().completed.push(0);save()');
    finishLookup({'400':'Portal'});
    await job;
    const saved=JSON.parse(d.stored.get(d.run('STORE_KEY')));
    assert.equal(saved.routeLibrary.owned[0].name,'Portal');
    assert.equal(d.run('state.routeLibrary.owned[0].name'),'Portal');
    assert.deepEqual(saved.games[0].completed,[0]);
    assert.equal(saved.games.find(g=>g.id==='steam-400').steamCatalog.rows[0].status,'unlocked');
  });

  await test('invalid progress batches are rejected before lookup or persistence',async()=>{
    const d=dashboard(), prior=d.run('JSON.stringify(state)'), saved=d.stored.get(d.run('STORE_KEY'));
    d.ctx.batch={format:'checkpoint.library-progress/1',games:[{appId:'401'}],snapshots:[snapshot]};
    await assert.rejects(d.run('importRouteLibrary(batch)'),/Each snapshot must belong/);
    assert.equal(d.run('JSON.stringify(state)'),prior);
    assert.equal(d.stored.get(d.run('STORE_KEY')),saved);
  });

  await test('snapshot timestamps reject impossible dates and accept .NET UTC precision',()=>{
    const d=dashboard();d.ctx.snapshot=snapshot;
    assert.equal(d.run('readCatalogSnapshot(snapshot).checkedUtc'),snapshot.checkedUtc);
    assert.equal(d.run('checkedTime("2024-02-29T23:59:59Z")'),true);
    for(const value of ['2026-02-30T10:00:00Z','2026-12-01T24:00:00Z','December 1, 2026 10:00:00Z','2026-12-01Z']) {
      d.ctx.badTime=value;
      assert.equal(d.run('checkedTime(badTime)'),false,value);
      assert.throws(()=>d.run('readCatalogSnapshot({...snapshot,checkedUtc:badTime})'),undefined,value);
    }
  });

  await test('Valve library envelopes require an exact nonnegative integer game count',()=>{
    const d=dashboard();
    for(const count of [-1,'1',null,0,2,50001]) {
      d.ctx.badLibrary={response:{game_count:count,games:[{appid:400,name:'Portal'}]}};
      assert.throws(()=>d.run('readOwnedGames(badLibrary)'),undefined,'Invalid game count: '+String(count));
    }
    assert.throws(()=>d.run('readOwnedGames({response:{games:[{appid:400}]}})'));
    assert.equal(d.run('readOwnedGames({response:{game_count:0}}).length'),0);
    assert.equal(d.run('readOwnedGames({response:{game_count:1,games:[{appid:400}]}}).length'),1);
    assert.equal(d.run('readOwnedGames({games:[{appId:400}]}).length'),1);
  });

  const syncPath=path.join(root,'local-sync.js');
  if(fs.existsSync(syncPath))await test('local report sync preserves progress saved while response JSON is loading',async()=>{
    const d=dashboard();let finishReport, startedReport;
    const reportStarted=new Promise(resolve=>{startedReport=resolve;});
    const name='20261206-150002-'+report.id+'.json';
    d.setFetch(async url=>{
      if(url==='/run-reports')return {ok:true,json:async()=>[name]};
      assert.equal(url,'/run-report/'+name);
      return {ok:true,json:()=>{startedReport();return new Promise(resolve=>{finishReport=resolve;});}};
    });
    const job=vm.runInContext(fs.readFileSync(syncPath,'utf8'),d.ctx,{filename:'local-sync.js'});
    await reportStarted;
    d.run('current().completed.push(0);save()');
    finishReport(report);
    await job;
    assert.deepEqual(Array.from(d.run('current().completed')),[0]);
    const saved=JSON.parse(d.stored.get(d.run('STORE_KEY')));
    assert.deepEqual(saved.games[0].completed,[0]);
    assert.equal(saved.games[0].clock.history.length,1);
  });

  if(failures)process.exitCode=1;
  else console.log('Workspace persistence verification passed for '+root);
}
main().catch(error=>{console.error(error);process.exitCode=1;});
