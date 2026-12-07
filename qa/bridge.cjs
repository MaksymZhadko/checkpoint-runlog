const fs=require('fs'),vm=require('vm'),assert=require('assert/strict'),base=require('path').resolve(process.argv[2]||require('path').join(__dirname,'../companion-src/assets/tracker'))+'/';
const ctx=vm.createContext({console,document:{addEventListener(){},getElementById(){}},localStorage:{getItem(){return null}},setTimeout,clearTimeout,crypto:require('crypto').webcrypto, URL});
for(const f of ['seed.js','icons.js','timer.js','validation.js','steam-catalog.js','app.js'])vm.runInContext(fs.readFileSync(base+f,'utf8'),ctx);
vm.runInContext(fs.readFileSync(base+'desktop-bridge.js','utf8'),ctx);
const run=(code)=>vm.runInContext(code,ctx);
const original=run('fresh()');original.games[0].completed.push(0);original.games[0].unlocked.push('aurora');
const sample={format:'checkpoint.desktop/1',id:'e91151e2-796a-43e4-ac10-3a9273835e68',appId:'412020',game:'Metro Exodus',category:'Any%',startSource:'Game launch',endSource:'Manual',outcome:'Completed',startedUtc:'2026-12-06T15:00:00.1234567Z',finishedUtc:'2026-12-06T15:00:02.1234567Z',durationMs:1500,splits:[{label:'Half',elapsed:912,segment:912}],steamUnlocked:['Exodus','Aurora','Out of list'],flags:['M01'],zone:'Moscow',fileAnalysis:'2 changed'};
ctx.original=original;ctx.sample=sample;
let imported=run('mergeDesktopReport(original,sample)');assert(imported.changed);let metro=imported.workspace.games[0];assert.equal(metro.clock.history.length,1);assert.equal(metro.clock.history[0].total,1500);assert.equal(metro.clock.history[0].splits[0].elapsed,912);assert.equal(metro.completed.length,1);assert.deepEqual(Array.from(metro.unlocked),['aurora','exodus']);assert.equal(original.games[0].unlocked.length,1);assert.match(metro.clock.history[0].category,/Desktop/);
ctx.x=imported.workspace;assert.equal(run('validWorkspace(x)'),true);assert.equal(run('mergeDesktopReport(x,sample).changed'),false);assert.equal(run('mergeDesktopReport(x,{...sample,id:sample.id.replaceAll("-","")}).changed'),false);
ctx.next=run('mergeDesktopReport(x,{...sample,appId:"1449560",id:"a91151e2796a43e4ac103a9273835e68",outcome:"Interrupted"}).workspace');
assert.equal(run('next.games.length'),4);assert.equal(run('next.games[3].id'),'steam-1449560');assert.equal(run('next.games[3].clock.history.length'),0);assert.equal(run('next.games[3].desktopReports[0].outcome'),'Interrupted');assert.equal(run('validWorkspace(next)'),true);
const checks=[{format:'bad'},{id:'na'},{outcome:'Unknown'},{appId:'4294967296'},{appId:'0001'},{steamUnlocked:[{}]},{durationMs:3},{durationMs:1000000},{finishedUtc:'2026-13-06T14:12:00Z'},{splits:[{elapsed:300,segment:301,label:'x'}]}];
for(const invalid of checks){ctx.invalid=invalid;assert.throws(()=>run('readDesktopReport({...sample,...invalid})'));}
run('state=next');assert(run('desktopPage()').includes('2 changed'));console.log('PASS completed/duplicate/alternate UUID/preexisting state/enhanced edition/interrupted/strict invalid reports and page rendering');
