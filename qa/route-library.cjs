// Run against a hosted web root or the extracted Visual Studio source tree.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const {webcrypto, createHash} = require('node:crypto');
const base = path.resolve(process.argv[2] || path.join(__dirname,'../companion-src/assets/tracker'));
const store = new Map(), elements = new Map(), events = {};
const el = id => {
  if(!elements.has(id))elements.set(id,{innerHTML:'',textContent:'',insertAdjacentHTML(position,html){this.innerHTML+=html;}});
  return elements.get(id);
};
let fetches=[];
const ctx = vm.createContext({
  crypto:webcrypto,URL,TextEncoder,window:{},queueMicrotask(){},console,
  localStorage:{getItem:k=>store.get(k)||null,setItem:(k,v)=>store.set(k,v)},
  document:{addEventListener:(type,cb)=>{events[type]=cb;},getElementById:el},
  fetch:async url=>{
    fetches.push(url);
    const file=[path.join(base,url),path.join(base,'..',url)].find(f=>fs.existsSync(f));
    return {ok:!!file,status:file?200:404,json:async()=>JSON.parse(fs.readFileSync(file,'utf8'))};
  }
});
for(const file of ['seed.js','timer.js','icons.js','validation.js','steam-catalog.js','route-library.js','app.js'])
  vm.runInContext(fs.readFileSync(path.join(base,file),'utf8'),ctx,{filename:file});
const run=c=>vm.runInContext(c,ctx);
const serial=c=>JSON.parse(run('JSON.stringify('+c+')'));

async function main(){
  await run('ensureRouteIndex()');
  assert.deepEqual(serial('readOwnedGames({response:{games:[{appid:400,name:"Portal"}],game_count:1}})'),[{appId:'400',name:'Portal'}]);
  assert.deepEqual(serial('readOwnedGames({rgOwnedApps:[412020,412020,490000]})'),[{appId:'412020',name:'Metro Exodus'},{appId:'490000',name:'Steam app 490000'}]);
  assert.deepEqual(serial('readOwnedGames({format:"checkpoint.library/1",games:[{appId:"400",name:"Portal"}]})'),[{appId:'400',name:'Portal'}]);
  assert.deepEqual(serial('readOwnedGames(\'appid,name\\r\\n400,"Portal, Test"\\r\\n\')'),[{appId:'400',name:'Portal, Test'}]);
  assert.deepEqual(serial('readOwnedGames([[400,"Portal"]])'),[{appId:'400',name:'Portal'}]);
  for(const input of ['{response:{}}','{response:{game_count:2,games:[{appid:400}]}}','{games:[{appId:"-3"}]}','{rgOwnedApps:["__proto__"]}'])assert.throws(()=>run('readOwnedGames('+input+')'));
  console.log('PASS owned game imports, CSV quoting, validation and incomplete-response rejection');
  const before=run('state.games.length');
  run('persistRouteChange(p=>{p.owned=mergeOwnedGames(p.owned,readOwnedGames({games:[{appId:"400",name:"Portal"}]}));})');
  run('persistRouteChange(p=>{p.owned=mergeOwnedGames(p.owned,readOwnedGames({rgOwnedApps:[400]}));})');
  assert.equal(run('state.games.length'),before);
  assert.deepEqual(serial('state.routeLibrary.owned'),[{appId:'400',name:'Portal'}]);
  assert.equal(run('validWorkspace(JSON.parse(localStorage.getItem(STORE_KEY)))'),true);
  assert.equal(run('validWorkspace({...state,routeLibrary:{...state.routeLibrary,pins:{"400":"<bad>"}}})'),false);
  console.log('PASS compact per-user inventory, idempotent merge and backup validation');
  assert.equal(await run("goalCode('412020','MÉTRO-Огонь')"),'A'+createHash('sha256').update('412020|MÉTRO-Огонь').digest('hex').slice(0,12).toUpperCase());
  for(const g of serial('routeGames()')){
    ctx.g=g;
    const rows=await run('flagsFor(g)'), expected=run('routeCoverage(g.appId)');
    assert.equal(rows.filter(r=>r.type==='authored').length,expected.authored,g.name);
    assert.equal(rows.filter(r=>r.type==='goal').length,expected.goals||0,g.name);
    assert.equal(new Set(rows.map(f=>f.code)).size,rows.length);
    for(const f of rows.filter(f=>f.type==='authored'))assert(f.requires.every(code=>rows.some(r=>r.code===code)),f.name);
  }
  console.log('PASS all authored packs and all indexed Steam schemas, UTF-8 hashes, unique flag codes, prerequisites');
  ctx.metro=await run("flagsFor({appId:'412020',name:'Metro Exodus'})");
  run("routeUi.appId='412020'; currentRouteRows=metro;");
  const chain=ctx.metro.find(f=>f.requires.length);
  assert(chain,'Expected an authored dependency chain');
  ctx.chain=chain;
  run('updateRouteFlag(chain.code,false)');
  assert.equal(run('(routePersonal().done["412020"]||[]).includes(chain.code)'),false);
  for(const parent of chain.requires){ctx.code=parent;run('updateRouteFlag(code,false)');}
  run('updateRouteFlag(chain.code,false);updateRouteFlag(chain.code,true)');
  assert(run('routePersonal().done["412020"].includes(chain.code)'));
  assert.equal(run('routePersonal().pins["412020"]'),chain.code);
  run('updateRouteFlag(chain.requires[0],false)');
  assert.equal(run('(routePersonal().done["412020"]||[]).includes(chain.code)'),false);
  run("routeUi.flagQuery=chain.code;paintRouteFlags()");
  assert(el('route-flags').innerHTML.includes(chain.code));
  assert(!el('route-flags').innerHTML.includes('Steam status unknown'));
  console.log('PASS pinning, search, prerequisites and undo cascades');
  const directory=await run('fetchTimingDirectory()');
  assert(directory.games.length>1000);
  run("routeUi.timingQuery='Celeste';paintTimingResults()");
  assert(el('route-timing-list').innerHTML.toLowerCase().includes('celeste'));
  assert(run("routeHeader({appId:'504230',name:'Celeste'})").includes('LiveSplit timing integration'));
  assert(!run("routeHeader({appId:'400',name:'missing example'})").includes('LiveSplit timing integration'));
  assert(run("routeHeader({appId:'400',name:'missing example'})").includes('steamcommunity.com/app/400/guides/'));
  console.log('PASS independent searchable timing directory and exact-name matches');
  assert(fetches.every(p=>!/^https?:/.test(p)),'No third-party calls or personal profile lookups should occur');
  run('render=()=>{}');
  ctx.bulk={format:'checkpoint.library-progress/1',games:[{appId:'400',name:'Portal'}],
    snapshots:[{format:'checkpoint.achievements/1',appId:'400',game:'Portal',checkedUtc:'2026-01-01T10:00:00Z',
      rows:[{id:'TEST',name:'An example goal',description:'Test only',status:'unlocked'}]}]};
  await run('importRouteLibrary(bulk)');
  assert.equal(run('routeWorkspaceGame("400").steamCatalog.rows[0].status'),'unlocked');
  const saved=store.get(run('STORE_KEY'));
  await assert.rejects(run('importRouteLibrary({...bulk,snapshots:[{...bulk.snapshots[0],appId:"401"}]})'));
  assert.equal(store.get(run('STORE_KEY')),saved);
  await run('importRouteLibrary({...bulk,snapshots:[{...bulk.snapshots[0],checkedUtc:"2025-01-01T10:00:00Z",rows:[{...bulk.snapshots[0].rows[0],status:"locked"}]}]})');
  assert.equal(run('routeWorkspaceGame("400").steamCatalog.rows[0].status'),'unlocked');
  console.log('PASS library progress batch, atomic rejection and preservation of newer verified results');
  if(process.argv[3]){
    ctx.privateBatch=JSON.parse(fs.readFileSync(process.argv[3],'utf8'));
    await run('importRouteLibrary(privateBatch)');
    let yes=0,no=0;
    for(const snap of ctx.privateBatch.snapshots){
      ctx.snap=snap;
      const flags=await run('flagsFor({appId:snap.appId,name:snap.game})');
      yes+=flags.filter(x=>x.type==='goal' && x.status==='unlocked').length;
      no+=flags.filter(x=>x.type==='goal' && x.status==='locked').length;
    }
    assert.equal(yes,ctx.privateBatch.snapshots.flatMap(s=>s.rows).filter(r=>r.status==='unlocked').length);
    assert.equal(no,ctx.privateBatch.snapshots.flatMap(s=>s.rows).filter(r=>r.status==='locked').length);
    console.log('PASS personal batch displays', yes, 'unlocked and', no,'locked goals');
  }
  console.log('Route library verification passed for '+base);
}
main().catch(e=>{console.error(e);process.exitCode=1;});
