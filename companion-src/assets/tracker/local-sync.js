'use strict';

// Only the installed dashboard may request account snapshots from the companion.
window.checkpointLocalCatalog = true;
const skippedLocalReports = new Set();
let localSyncBusy=false;
async function syncLocalRuns(){
  if(localSyncBusy || !saveAllowed || document.hidden || document.querySelector('dialog[open]'))return;
  localSyncBusy=true;
  try {
    const opts={cache:'no-store',headers:{'X-Checkpoint-Local':'1'}};
    const list=await fetch('/run-reports',opts);
    if(!list.ok)return;
    const names=await list.json();
    const known=new Set(state.games.flatMap(g=>(g.desktopReports||[]).map(x=>x.id)));
    const pending=names.filter(name=>typeof name==='string' && /^\d{8}-\d{6}-[0-9a-f-]{36}\.json$/i.test(name) &&
      !known.has(name.slice(16,-5).replaceAll('-','').toLowerCase()) && !skippedLocalReports.has(name)).reverse().slice(0,20);
    let changed=false;
    for(const file of pending){
      const res=await fetch('/run-report/'+file,opts);if(!res.ok)continue;
      let raw;
      try{raw=await res.json();}
      catch{skippedLocalReports.add(file);continue;}
      // Reading response JSON can yield to another tab or a local edit. Merge
      // only after it has completed, using the newest saved workspace.
      const old=localStorage.getItem(STORE_KEY),base=old?JSON.parse(old):state;
      let result;
      try{result=mergeDesktopReport(base,raw);}
      catch{skippedLocalReports.add(file);continue;}
      if(result.changed){localStorage.setItem(STORE_KEY,JSON.stringify(result.workspace));state=result.workspace;changed=true;}
    }
    if(changed && !document.querySelector('dialog[open]')){render();toast('Desktop run history updated.');}
    if(skippedLocalReports.size)desktopMessage=skippedLocalReports.size+' unreadable local report(s) were skipped. Other reports continue to import.';
    if(page==='achievements' && catalogView==='steam')await loadGameCatalog(current());
  }catch(e){desktopMessage='Local sync could not finish. '+e.message;}
  finally{localSyncBusy=false;}
}
setInterval(syncLocalRuns,10000);syncLocalRuns();
