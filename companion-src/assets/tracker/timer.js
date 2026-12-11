// Browser timing uses milliseconds. Native adapters provide game time on the desktop.
const RunClock = (() => {
  const MAX = 8640000000000000;
  const methods = ['Real time', 'Active time'];
  const anchors=new WeakMap();
  function clockNow(state,supplied){
    let raw=supplied;
    if(raw===undefined){
      if(typeof performance!=='undefined'&&typeof performance.now==='function'){
        let anchor=anchors.get(state);if(!anchor){anchor={epoch:Date.now(),tick:performance.now()};anchors.set(state,anchor);}
        raw=Math.floor(anchor.epoch+Math.max(0,performance.now()-anchor.tick));
      }else raw=Date.now();
    }
    state.observedAt=Math.max(state.observedAt||0,Number.isFinite(raw)?Math.floor(raw):Date.now());
    return state.observedAt;
  }
  const finite = n => Number.isSafeInteger(n) && n >= 0 && n <= MAX;
  const method = state => methods.includes(state.timingMethod) ? state.timingMethod : 'Active time';
  function initial() {
    return {status:'idle',route:[],splits:[],history:[],accumulated:0,startedAt:null,
      timingMethod:'Real time',realAccumulated:0,realStartedAt:null,pauseCount:0,contextKey:''};
  }
  function activeElapsed(state, now) {
    if(state.status==='finished'&&finite(state.finishedActiveTime))return state.finishedActiveTime;
    now=clockNow(state,now);
    const value = state.accumulated + (state.status==='running' ? Math.max(0, now-state.startedAt) : 0);
    return Math.min(MAX, Math.max(0, value));
  }
  function realElapsed(state, now) {
    now=clockNow(state,now);
    if (!finite(state.realAccumulated)) return activeElapsed(state,now);
    return Math.min(MAX,state.realAccumulated + (finite(state.realStartedAt) ? Math.max(0,now-state.realStartedAt) : 0));
  }
  function elapsed(state, now) {
    now=clockNow(state,now);
    const time=method(state)==='Real time'?realElapsed(state,now):activeElapsed(state,now);
    return Math.max(state.splits.at(-1)?.elapsed??0,time);
  }
  function reset(state) {
    Object.assign(state,{status:'idle',accumulated:0,startedAt:null,splits:[],realAccumulated:0,
      realStartedAt:null,pauseCount:0,attemptId:'',beganAt:null,attemptContextKey:'',observedAt:0,finishedActiveTime:null});
    return true;
  }
  function start(state, now) {
    if(state.status==='running')return false;
    if(state.status==='finished')reset(state);
    now=clockNow(state,now);
    if(state.status==='idle') {
      state.attemptId=globalThis.crypto?.randomUUID?.()??`${now.toString(36)}-${Math.random().toString(36).slice(2)}`;
      state.beganAt=now;state.realAccumulated=0;state.realStartedAt=now;state.pauseCount=0;
      state.attemptContextKey=state.contextKey||'';
    } else if(!finite(state.realAccumulated)) {
      // Older paused workspaces have no continuous real-time sample.
      state.realAccumulated=state.accumulated;state.realStartedAt=now;
    }
    state.startedAt=now;state.status='running';return true;
  }
  function pause(state, now) {
    if(state.status!=='running')return false;
    now=clockNow(state,now);
    state.accumulated=activeElapsed(state,now);state.status='paused';state.startedAt=null;
    state.pauseCount=(state.pauseCount||0)+1;return true;
  }
  function appendSplit(state,total,skipped=false,now) {
    const index=state.splits.length,previous=state.splits.at(-1)?.elapsed??0;
    const item={label:state.route[index]??`Split ${index+1}`,elapsed:total,segment:total-previous,realTime:realElapsed(state,now),activeTime:activeElapsed(state,now)};
    if(skipped)item.skipped=true;
    state.splits.push(item);return item;
  }
  function split(state,now) {
    if(state.status!=='running'||(state.route.length&&state.splits.length>=state.route.length))return null;
    now=clockNow(state,now);return appendSplit(state,elapsed(state,now),false,now);
  }
  function skip(state,now) {
    if(!['running','paused'].includes(state.status)||!state.route.length||state.splits.length>=state.route.length)return null;
    now=clockNow(state,now);return appendSplit(state,elapsed(state,now),true,now);
  }
  function undo(state) {
    if(!['running','paused'].includes(state.status)||!state.splits.length)return null;
    return state.splits.pop();
  }
  function finish(state,now) {
    if(!['running','paused'].includes(state.status))return null;
    now=clockNow(state,now);
    const remaining=state.route.length-state.splits.length;
    if(remaining>1)return null;
    let total=elapsed(state,now);
    if(remaining===1)appendSplit(state,total,false,now);
    if(state.route.length)total=state.splits.at(-1).elapsed;
    const last=state.route.length?state.splits.at(-1):null;
    const realTime=last&&finite(last.realTime)?last.realTime:realElapsed(state,now),activeTime=last&&finite(last.activeTime)?last.activeTime:activeElapsed(state,now);
    const entry={id:state.attemptId||globalThis.crypto?.randomUUID?.()||`${now.toString(36)}-${Math.random().toString(36).slice(2)}`,
      finishedAt:now,startedAt:state.beganAt??null,route:[...state.route],splits:state.splits.map(s=>({...s})),total,
      timingMethod:method(state),realTime,activeTime,outcome:'Completed',
      pauseCount:state.pauseCount||0,contextKey:state.attemptContextKey||'',source:'Browser manual timer',
      skippedSplits:state.splits.some(s=>s.skipped===true)};
    state.history.unshift(entry);state.history=state.history.slice(0,1000);
    state.status='finished';state.accumulated=total;state.startedAt=null;state.realAccumulated=realTime;state.finishedActiveTime=activeTime;state.realStartedAt=null;
    return entry;
  }
  function compatible(state,record,category) {
    return record.source==='Browser manual timer'&&record.outcome==='Completed'&&(record.pauseCount||0)===0&&
      method(state)!=='Active time'&&finite(record.total)&&Array.isArray(record.splits)&&
      (!state.route.length||record.splits.length===state.route.length)&&
      (record.category||'Any%')===category && (record.timingMethod||'Active time')===method(state) &&
      (record.contextKey||'')===(state.contextKey||'') && JSON.stringify(record.route)===JSON.stringify(state.route) &&
      !record.skippedSplits && !record.splits.some(s=>s.skipped===true);
  }
  function comparisons(state,category) {
    const history=state.history.filter(h=>compatible(state,h,category));
    const best=history.reduce((a,b)=>!a||b.total<a.total?b:a,null);
    const segments=state.route.map((_,i)=>history.reduce((n,h)=>Math.min(n,h.splits[i]?.segment??Infinity),Infinity));
    return {best,segments,sumOfBest:segments.length&&segments.every(Number.isFinite)?segments.reduce((a,b)=>a+b,0):null};
  }
  function format(ms,precision=true) {
    const centiseconds=Number.isFinite(ms)?Math.floor(Math.max(0,ms)/10):0,seconds=Math.floor(centiseconds/100);
    const pad=value=>String(value).padStart(2,'0');
    const time=[Math.floor(seconds/3600),Math.floor(seconds/60)%60,seconds%60].map(pad).join(':');
    return precision?`${time}.${pad(centiseconds%100)}`:time;
  }
  function xml(value){return String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&apos;'}[c]));}
  function livesplit(game,category,record) {
    if(!record||!record.splits?.length)throw Error('Record at least one split before exporting LiveSplit splits.');
    const time=ms=>format(ms,false)+'.'+String(Math.floor(ms)%1000).padStart(3,'0')+'0000';
    const realSplit=s=>finite(s.realTime)?s.realTime:record.timingMethod==='Real time'?s.elapsed:null;
    if(record.splits.some(s=>!s.skipped&&!finite(realSplit(s))))throw Error('This older attempt has no reliable per-split real time. Export its JSON evidence instead.');
    const key='RealTime';
    return '<?xml version="1.0" encoding="UTF-8"?>\n<Run version="1.7.0"><GameIcon/><GameName>'+xml(game)+'</GameName><CategoryName>'+xml(category)+'</CategoryName><Metadata><Run id=""/><Platform usesEmulator="False"/><Region/><Variables/></Metadata><Offset>00:00:00</Offset><AttemptCount>1</AttemptCount><AttemptHistory/><Segments>'+record.splits.map(s=>'<Segment><Name>'+xml(s.label)+'</Name><Icon/><SplitTimes><SplitTime name="Personal Best">'+(s.skipped?'':'<'+key+'>'+time(realSplit(s))+'</'+key+'>')+'</SplitTime></SplitTimes><BestSegmentTime/><SegmentHistory/></Segment>').join('')+'</Segments><AutoSplitterSettings/></Run>\n';
  }
  return {initial,elapsed,realElapsed,activeElapsed,method,methods,start,pause,split,skip,undo,finish,reset,format,comparisons,compatible,livesplit};
})();
