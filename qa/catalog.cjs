// Run with Node, e.g. node qa/catalog.cjs /path/to/hosted/dist
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const {webcrypto} = require('node:crypto');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../companion-src/assets/tracker'));
const catalogRoot = [path.join(root, 'steam-catalog'), path.resolve(root, '../steam-catalog')].find(p => fs.existsSync(p));
assert.ok(catalogRoot, 'Expected the deployed steam-catalog/ data directory');
const elements = new Map();
function element(id) {
  if (!elements.has(id)) elements.set(id, {innerHTML:'', textContent:''});
  return elements.get(id);
}
const events = {};
const context = vm.createContext({
  URL, crypto:webcrypto, localStorage:{getItem:()=>null},
  document:{addEventListener:(name,callback)=>{ events[name] = callback; }, getElementById:element},
  window:{}, queueMicrotask:()=>{},
  async fetch(url) {
    const match = /^steam-catalog\/(\d+)\.json$/.exec(url);
    assert.ok(match, 'Unexpected network dependency: '+url);
    return {ok:true,json:async()=>JSON.parse(fs.readFileSync(path.join(catalogRoot,match[1]+'.json'),'utf8'))};
  }
});
for (const file of ['seed.js','timer.js','validation.js','icons.js','app.js','steam-catalog.js']) {
  vm.runInContext(fs.readFileSync(path.join(root,file),'utf8'),context,{filename:file});
}
const run = code=>vm.runInContext(code,context);
const sample = {
  format:'checkpoint.achievements/1', appId:'412020', game:'Metro Exodus',
  checkedUtc:'2026-12-01T13:30:00.1234567Z', rows:[
    {id:'exodus',name:'Exodus',description:'Leave Moscow.',status:'unlocked',percent:70.1},
    {id:'aurora',name:'Aurora',description:'Name the locomotive.',status:'locked',percent:68.9},
    {id:'hidden-3',name:'A hidden challenge',description:'Unique collectible',status:'unknown',percent:null}
  ]
};
const checks = [];
async function test(name,fn) {await fn();checks.push(name);console.log('PASS '+name);}
async function main(){
  await test('four complete bundled catalogs, valid art, and unknown personal statuses',async()=>{
    for(const [gameId,id,count] of [['metro','412020',68],['steam-1449560','1449560',68],['hollow','367520',63],['celeste','504230',32]]) {
      context.gameId=gameId;
      await run('loadGameCatalog({id:gameId},true)');
      const rows=run('collectionFor({id:gameId}).rows');
      assert.equal(rows.length,count);
      assert(rows.every(row=>row.status==='unknown'));
      assert.equal(new Set(rows.map(row=>row.id)).size,count);
      for(const row of rows){
        assert.ok(row.icon.startsWith('steam-catalog/icons/'),id+'/'+row.name);
        assert.ok(fs.existsSync(path.join(catalogRoot,row.icon.replace('steam-catalog/',''))),row.icon);
      }
    }
  });
  context.sample=sample;
  await test('import adds matching checklist unlocks and preserves guides and campaign state',()=>{
    run("state.games[0].completed.push(0); state.games[0].unlocked.push('regatta')");
    const guides=run('JSON.stringify(current().achievements)');
    const next=run('mergeAchievementSnapshot(state,sample)');
    assert.equal(next.changed,true);context.next=next.workspace;
    assert.equal(run('validWorkspace(next)'),true);
    assert.deepEqual(Array.from(next.workspace.games[0].unlocked),['regatta','exodus']);
    assert.deepEqual(Array.from(next.workspace.games[0].completed),[0]);
    assert.equal(JSON.stringify(next.workspace.games[0].achievements),guides);
    assert.equal(run('current().unlocked.length'),1);
    run('state=next');
  });
  await test('duplicate, older and undated personal snapshots preserve the newer results',()=>{
    assert.equal(run('mergeAchievementSnapshot(state,sample).changed'),false);
    assert.equal(run("mergeAchievementSnapshot(state,{...sample,checkedUtc:'2025-01-01T00:00:00Z'}).changed"),false);
    assert.equal(run("mergeAchievementSnapshot(state,{...sample,checkedUtc:null,rows:sample.rows.map(a=>({...a,status:'unknown'}))}).changed"),false);
  });
  await test('actual source maps Enhanced Edition to a separate game while retaining its guides',()=>{
    const enhanced=run("mergeAchievementSnapshot(state,{...sample,appId:'1449560',game:'Metro Exodus Enhanced Edition'})");
    const added=enhanced.workspace.games.find(item=>item.id==='steam-1449560');
    assert(added); assert(added.achievements.length>=8);assert.equal(added.steamCatalog.appId,'1449560');
    assert.equal(enhanced.workspace.games[0].name,'Metro Exodus');
  });
  await test('catalog snapshot validates IDs, duplicate achievements, personal provenance and numeric rates',()=>{
    const invalid=[
      {...sample,appId:412020},{...sample,appId:'4294967296'},{...sample,game:''},{...sample,checkedUtc:'date'},
      {...sample,rows:[]},{...sample,rows:[sample.rows[0],sample.rows[0]]},
      {...sample,rows:[{...sample.rows[0],id:' '}]},{...sample,rows:[{...sample.rows[0],status:'pinned'}]},
      {...sample,checkedUtc:null},{...sample,rows:[{...sample.rows[0],percent:'73'}]},
      {...sample,rows:[{...sample.rows[0],percent:-1}]},{...sample,rows:[{...sample.rows[0],percent:101}]},
    ];
    for(const bad of invalid){ context.bad=bad; assert.throws(()=>run('readCatalogSnapshot(bad)')); }
    context.badIcon={...sample,rows:[{...sample.rows[0],icon:'https://other.example/icon.jpg'}]};
    assert.equal(run('readCatalogSnapshot(badIcon).rows[0].icon'),'');
  });
  await test('newer and older report observations follow their timestamps',()=>{
    run("observeReportCatalog(current(),{steamCheckedUtc:'2025-01-01T00:00:00Z',steamUnlocked:['Aurora'],lockedAchievements:['Exodus']})");
    assert.equal(run("collectionFor(current()).rows.find(r=>r.name==='Exodus').status"),'unlocked');
    run("observeReportCatalog(current(),{steamCheckedUtc:'2026-12-02T00:00:00Z',steamUnlocked:['Aurora'],lockedAchievements:['Exodus']})");
    assert.equal(run("collectionFor(current()).rows.find(r=>r.name==='Exodus').status"),'locked');
    assert.equal(run("collectionFor(current()).rows.find(r=>r.name==='Aurora').status"),'unlocked');
    assert.equal(run("collectionFor(current()).rows.find(r=>r.id==='hidden-3').status"),'unknown');
  });
  await test('an active local account with unknown results never inherits previously imported unlocks',()=>{
    run("catalogCache.get('412020').live=readCatalogSnapshot({...sample,checkedUtc:null,rows:sample.rows.map(r=>({...r,status:'unknown'}))})");
    assert.equal(run('collectionFor(current()).rows.every(r=>r.status==="unknown")'),true);
    assert.equal(run('collectionFor(current()).checkedUtc'),null);
  });
  await test('rendered catalog uses actual status and search filters, including its empty state',()=>{
    run("catalogCache.get('412020').live=readCatalogSnapshot(sample);catalogQuery='';catalogFilter='locked';paintCatalog()");
    assert.match(element('catalog-list').innerHTML,/<strong>Aurora<\/strong>/);
    assert.doesNotMatch(element('catalog-list').innerHTML,/<strong>Exodus<\/strong>/);
    run("catalogFilter='all';catalogQuery='unique COLLECTIBLE';paintCatalog()");
    assert.match(element('catalog-list').innerHTML,/<strong>A hidden challenge<\/strong>/);
    assert.doesNotMatch(element('catalog-list').innerHTML,/<strong>Aurora<\/strong>/);
    run("catalogFilter='unlocked';paintCatalog()");
    assert.match(element('catalog-list').innerHTML,/No achievements match this filter/);
    assert.match(element('catalog-summary').textContent,/1 unlocked.*1 locked.*1 unknown/);
  });
  await test('database and guide views coexist and keep distinct controls',()=>{
    run("catalogView='steam'"); const db=run('achievementPage(current())');assert.match(db,/Steam achievement database/);assert.match(db,/My guides/);
    run("catalogView='guides'"); const guides=run('achievementPage(current())');assert.match(guides,/Add achievement/);assert.match(guides,/My guides/);assert.doesNotMatch(guides,/id="catalog-search"/);
    assert.equal(run("appIdFor({id:'unrelated-custom-game'})"),null);
  });
  console.log(checks.length+' catalog regression groups passed for '+root);
}
main().catch(error=>{console.error(error);process.exitCode=1;});
