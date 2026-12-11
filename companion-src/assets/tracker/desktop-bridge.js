'use strict';

let desktopMessage = '';

function desktopPage() {
  const receipts = state.games.flatMap(game => (Array.isArray(game.desktopReports) ? game.desktopReports : [])
    .filter(item => item && typeof item.gameId === 'string' && item.gameId === game.id && typeof item.finishedAt === 'number')
    .map(item => ({ game, item }))).sort((a,b) => b.item.finishedAt - a.item.finishedAt);
  const recent = receipts.slice(0,10).map(({ game, item }) => `<details class="history-row"><summary><div>
    <strong>${esc(game.name)} · ${esc(item.outcome)}</strong><small>${esc(new Date(item.finishedAt).toLocaleString())}</small></div>
    <b>${esc(RunClock.format(item.total))}</b>${icon('down',16)}</summary><div class="block">
    <p>${esc(item.category)} · ${esc(item.startSource)} to ${esc(item.endSource)}</p>
    ${item.zone ? `<p>Area · ${esc(item.zone)}</p>` : ''}
    ${Array.isArray(item.flags) && item.flags.length ? `<p>Completed flags · ${esc(item.flags.join(', '))}</p>` : ''}
    ${item.fileAnalysis ? `<details><summary>Save-file analysis</summary><p style="white-space:pre-wrap;overflow-wrap:anywhere">${esc(item.fileAnalysis)}</p></details>` : ''}
    <a class="text-link" href="#speedrun/${esc(game.id)}">Open game run history</a></div></details>`).join('');
  return heading('Desktop companion') + `<div class="detail-grid speed-layout">
    <section class="panel">${sectionTitle('device','Installed companion')}<div class="block"><p>This dashboard runs on your PC. Finished and interrupted run reports load automatically while the companion is open. Campaign milestones and custom challenges stay in this browser.</p><p>In the companion, select <strong>Recording</strong> to choose the overlay corner or copy the OBS Browser Source address.</p></div></section>
    <section class="panel">${sectionTitle('upload','Import desktop data')}<div class="block">
    <p>In the companion, open <strong>Reports → Open reports folder</strong>. Choose a run report to add its times and splits, or use <strong>Achievements → Export catalog</strong> to bring in a Steam snapshot without timing a run.</p>
    <p>Matching Steam unlocks update your tracked checklist. An interrupted attempt can add unlocks and file analysis. Only completed attempts enter run history.</p>
    <button type="button" class="btn secondary" id="desktop-choose">${icon('upload',17)} Import JSON</button>
    <input type="file" id="desktop-report" accept=".json,application/json" hidden>
    <p id="desktop-import-status" role="status" style="margin-top:12px">${esc(desktopMessage)}</p>
    </div></section></div><section class="panel history">${sectionTitle('clock','Recent desktop reports')}${recent || empty('Imported run reports will appear here.')}</section>`;
}

function readDesktopReport(value) {
  function fail(reason) { throw new Error('Invalid desktop report. ' + reason); }
  const object = item => !!item && typeof item === 'object' && !Array.isArray(item);
  const ms = item => Number.isSafeInteger(item) && item >= 0;
  const short = (item, limit = 256) => typeof item === 'string' && item.trim() && item.length <= limit;
  function timeStamp(value) {
    if (typeof value !== 'string') return NaN;
    const parts = /^(\d{4}-\d{2}-\d{2})T(\d\d:\d\d:\d\d)(?:\.(\d{1,7}))?Z$/.exec(value);
    if (!parts) return NaN;
    const time = Date.parse(value);
    return Number.isFinite(time) && new Date(time).toISOString().slice(0,19) === parts[1] + 'T' + parts[2] ? time : NaN;
  }
  const stringList = (list, max) => Array.isArray(list) && list.length <= max && list.every(item => short(item,1024));
  if (!object(value) || value.format !== 'checkpoint.desktop/1') fail('Choose a Checkpoint Companion run JSON.');
  const guid = /^(?:[\da-f]{32}|[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12})$/i;
  if (typeof value.id !== 'string' || !guid.test(value.id)) fail('The report ID is missing or malformed.');
  if (typeof value.appId !== 'string' || !/^[1-9]\d{0,9}$/.test(value.appId) || Number(value.appId) > 4294967295) fail('The Steam app ID is invalid.');
  if (![value.game,value.category,value.startSource,value.endSource].every(v => short(v))) fail('The game or timing description is missing.');
  const outcome = { completed:'Completed', interrupted:'Interrupted', reset:'Reset' }[String(value.outcome).toLowerCase()];
  if (!['Completed','Interrupted','Reset'].includes(outcome)) fail('The report must be completed, interrupted, or reset.');
  const startedAt = timeStamp(value.startedUtc), finishedAt = timeStamp(value.finishedUtc);
  if (!Number.isFinite(startedAt) || !Number.isFinite(finishedAt) || startedAt < 0 || finishedAt < startedAt ||
      !ms(value.durationMs) || value.durationMs > 31622400000 || (!value.timing && value.durationMs > finishedAt - startedAt + 2000)) fail('The run timestamps and elapsed duration are inconsistent.');
  let timing=null,selection=null;
  if(value.timing!=null){
    const t=value.timing;
    if(!object(t)||t.Format!=='checkpoint.timing/1'||!['Real time','Game time','Active time','Real time without loads'].includes(t.Method)||
      !ms(t.RealTimeMs)||t.RealTimeMs>finishedAt-startedAt+2000||!ms(t.ActiveTimeMs)||t.ActiveTimeMs>t.RealTimeMs||
      !Number.isInteger(t.ManualPauses)||t.ManualPauses<0||!Array.isArray(t.Splits)||t.Splits.length>20000||
      !Array.isArray(t.SplitPlan)||t.SplitPlan.some(label=>!short(label,120))||
      (t.DurationMethod!=null&&!['Real time','Game time','Active time','Real time without loads'].includes(t.DurationMethod))||
      typeof t.CompleteRoute!=='boolean'||typeof t.Practice!=='boolean'||typeof t.TimingAvailable!=='boolean')fail('The timing evidence is invalid.');
    const durationMethod=t.DurationMethod||(t.UsesRealTimeFallback?'Real time':t.Method);
    const expected=durationMethod==='Game time'?t.GameTimeMs:durationMethod==='Real time without loads'?t.LoadRemovedMs:durationMethod==='Active time'?t.ActiveTimeMs:t.RealTimeMs;
    if(!ms(expected)||expected!==value.durationMs)fail('The timing method does not match the saved duration.');
    timing=JSON.parse(JSON.stringify(t));
  }
  if(value.speedrunCom&&typeof SpeedrunCom!=='undefined'){
    const s=value.speedrunCom;
    selection=SpeedrunCom.normalizeSelection({gameId:s.GameId,gameName:s.GameName,gameUrl:s.GameUrl,categoryId:s.CategoryId,categoryName:s.CategoryName,categoryType:s.CategoryType,levelId:s.LevelId,levelName:s.LevelName,timingMethod:s.TimingMethod,variables:s.Variables});
  }
  if (!Array.isArray(value.splits) || value.splits.length > 20000) fail('The split list is invalid.');
  let last = 0;
  const splits = value.splits.map((split,index) => {
    if (!object(split) || !short(split.label) || !ms(split.elapsed) || !ms(split.segment) ||
        split.elapsed > value.durationMs || split.elapsed - last !== split.segment) fail('The split times are out of order or inconsistent.');
    last = split.elapsed;
    const skipped=timing?.Splits?.[index]?.Skipped===true;
    return {label:split.label.trim(),elapsed:split.elapsed,segment:split.segment,...(skipped?{skipped:true}:{}),...(ms(timing?.Splits?.[index]?.RealTimeMs)?{realTime:timing.Splits[index].RealTimeMs}:{}),...(ms(timing?.Splits?.[index]?.ActiveTimeMs)?{activeTime:timing.Splits[index].ActiveTimeMs}:{})};
  });
  if (value.steamUnlocked != null && !stringList(value.steamUnlocked,20000)) fail('The Steam unlock list is invalid.');
  if (value.flags != null && !stringList(value.flags,20000)) fail('The flag list is invalid.');
  if (value.zone != null && (typeof value.zone !== 'string' || value.zone.length > 1000)) fail('The route area is invalid.');
  if (value.fileAnalysis != null && (typeof value.fileAnalysis !== 'string' || value.fileAnalysis.length > 8*1024*1024)) fail('The file analysis is invalid.');
  return {id:value.id.toLowerCase().replaceAll('-',''),appId:value.appId,game:value.game.trim(),category:value.category.trim(),
    startSource:value.startSource.trim(),endSource:value.endSource.trim(),startedAt,finishedAt,total:value.durationMs,
    outcome,splits,timing,selection,flags:[...new Set(value.flags || [])],steamUnlocked:value.steamUnlocked || [],zone:value.zone || '',fileAnalysis:value.fileAnalysis || ''};
}

function mergeDesktopReport(workspace, raw) {
  const report = readDesktopReport(raw);
  const historyId = 'desktop-' + report.id;
  const duplicate = workspace.games.some(g => (Array.isArray(g.desktopReports) && g.desktopReports.some(r => r && r.id === report.id)) ||
    g.clock.history.some(h => h.id === historyId));
  if (duplicate) {
    const next=clone(workspace), g=next.games.find(x=>x.id===catalogGameId(report.appId));
    if(g){
      const prior=JSON.stringify(g.steamObservation);
      observeReportCatalog(g,raw);
      if(prior!==JSON.stringify(g.steamObservation)&&validWorkspace(next))return {workspace:next,changed:true,message:'Existing run updated with its Steam achievement snapshot.'};
    }
    return {workspace,changed:false,message:'This report has already been imported.'};
  }
  const next = clone(workspace);
  const known = { '412020':'metro','367520':'hollow','504230':'celeste' };
  const gameId = known[report.appId] || 'steam-' + report.appId;
  let game = next.games.find(item => item.id === gameId);
  if (!game) {
    const seed = SEEDS.find(s => s.id === (report.appId==='1449560'?'metro':gameId));
    game = prepare(seed ? clone(seed) : {id:gameId,name:report.game,genre:'',platform:'PC',art:'',
      listing:'https://steamcommunity.com/achievements/'+report.appId,routeLabel:'Campaign milestones',chapters:[],achievements:[],challenges:[]});
    if(report.appId==='1449560'){game.id=gameId;game.name=report.game;game.listing='https://steamcommunity.com/achievements/1449560';}
    next.games.push(game);
  }
  observeReportCatalog(game,raw);
  const earned = new Set(report.steamUnlocked.map(s => s.trim().toLowerCase()));
  let added = 0;
  for (const a of game.achievements) {
    if (!game.unlocked.includes(a.id) && earned.has(a.title.trim().toLowerCase())) { game.unlocked.push(a.id); added++; }
  }
  if (report.outcome === 'Completed') {
    // Preserve freely recorded split timestamps. A finish can fall after the last manual split.
    game.clock.history.push({id:historyId,finishedAt:report.finishedAt,category:report.category+' · Desktop · '+report.startSource+' → '+report.endSource,
      total:report.total,route:[],splits:report.splits,timingMethod:report.timing?.DurationMethod||report.timing?.Method||'Active time',
      realTime:report.timing?.RealTimeMs??report.total,pauseCount:report.timing?.ManualPauses||0,skippedSplits:report.splits.some(s=>s.skipped),
      source:'Desktop companion · '+report.startSource,speedrunCom:report.selection,timingEvidence:report.timing});
    game.clock.history.sort((a,b) => b.finishedAt - a.finishedAt);
  }
  if (!Array.isArray(game.desktopReports)) game.desktopReports = [];
  game.desktopReports.unshift({id:report.id,gameId:game.id,finishedAt:report.finishedAt,total:report.total,outcome:report.outcome,
    category:report.category,startSource:report.startSource,endSource:report.endSource,zone:report.zone,flags:report.flags,fileAnalysis:report.fileAnalysis,timing:report.timing,speedrunCom:report.selection});
  if (!validWorkspace(next)) throw new Error('The report could not be merged into this workspace.');
  const action = report.outcome === 'Completed' ? 'Added completed run' : 'Imported interrupted attempt';
  return {workspace:next,changed:true,message:action+' for '+game.name+'. '+added+' newly matched achievement'+(added===1?'':'s')+'.'};
}

document.addEventListener('click', event => {
  if (event.target.closest('#desktop-choose')) document.getElementById('desktop-report')?.click();
});
document.addEventListener('change', async event => {
  if (event.target.id !== 'desktop-report') return;
  const file = event.target.files?.[0]; if (!file) return;
  event.target.value = '';
  try {
    if (file.size > 16 * 1024 * 1024) throw new Error('Choose a report smaller than 16 MB.');
    const report = JSON.parse(await file.text());
    if (!saveAllowed) throw new Error('Browser storage is unavailable. Export your current workspace from Backup before restoring storage.');
    // Read the newest saved state after the asynchronous file read so changes from another tab are retained.
    const saved = localStorage.getItem(STORE_KEY);
    const base = saved ? JSON.parse(saved) : state;
    if (!validWorkspace(base)) throw new Error('The current workspace could not be read. Export your existing stored data from Backup.');
    const imported = report.format==='checkpoint.achievements/1' ? mergeAchievementSnapshot(base,report) : mergeDesktopReport(base,report);
    if (imported.changed) {
      try {localStorage.setItem(STORE_KEY,JSON.stringify(imported.workspace));}
      catch {throw new Error('There is not enough browser storage to save the report. Your existing workspace is still intact.');}
    }
    state = imported.workspace;
    storeError = '';
    desktopMessage = imported.message;
  } catch (error) { desktopMessage = error instanceof SyntaxError ? 'The file does not contain valid JSON.' : error.message; }
  if (page === 'desktop') render();
});
