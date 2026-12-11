'use strict';

function validTrackerState(value) {
  const record=x=>x!==null&&typeof x==='object'&&!Array.isArray(x);
  const categories=['all','story','challenge','playstyle','exploration','grind','quirky','multiplayer','missable','completionist'];
  const text=(x,max=512)=>typeof x==='string'&&x.length<=max;
  const identifier=x=>/^[a-z0-9]+(?:-[a-z0-9]+)*$/i.test(x)&&!Object.hasOwn(Object.prototype,x);
  const dictionary=(x,check)=>record(x)&&Object.keys(x).length<=50000&&Object.entries(x).every(([key,item])=>identifier(key)&&check(item));
  return record(value)&&value.version===1&&categories.includes(value.category)&&
    typeof value.alerts==='boolean'&&typeof value.spoilers==='boolean'&&
    Number.isSafeInteger(value.snoozeUntil)&&value.snoozeUntil>=0&&value.snoozeUntil<=8640000000000000&&
    dictionary(value.contexts,c=>record(c)&&['chapter','zone','difficulty','mode'].every(key=>text(c[key],256))&&
      typeof c.followDetected==='boolean'&&(c.updatedAt===''||checkedTime(c.updatedAt)))&&
    dictionary(value.pins,id=>text(id,256)&&id.trim().length>0)&&
    Array.isArray(value.notified)&&value.notified.length<=200&&value.notified.every(key=>text(key,1200));
}

// Accept only the workspace shape consumed by the application. The check never
// modifies the candidate, so the caller can verify a restore before replacing data.
function validWorkspace(value) {
  const record = item => item !== null && typeof item === 'object' && !Array.isArray(item);
  const string = item => typeof item === 'string';
  const text = item => string(item) && item.trim().length > 0;
  const list = (items, check) => Array.isArray(items) && items.every(check);
  const distinct = items => new Set(items).size === items.length;
  const identifier = item => string(item) && /^[a-z0-9]+(?:-[a-z0-9]+)*$/i.test(item) &&
    !Object.hasOwn(Object.prototype, item);
  const ms = time => Number.isSafeInteger(time) && time >= 0;
  const timestamp = time => ms(time) && time <= 8640000000000000;

  function records(items, check) {
    return list(items, item => record(item) && identifier(item.id) && check(item)) &&
      distinct(items.map(item => item.id));
  }

  function externalLink(link) {
    if (link === '') return true;
    if (!string(link) || !/^https:\/\//i.test(link) || /[\s\\]/.test(link)) return false;
    try {
      const url = new URL(link);
      return url.protocol === 'https:' && !!url.hostname && !url.username && !url.password;
    } catch {
      return false;
    }
  }

  function artwork(path) {
    return externalLink(path) || (string(path) && /^assets\/[a-z0-9-]+\.(?:jpg|webp|png)$/i.test(path));
  }

  function achievement(item) {
    const categories=['story','challenge','playstyle','exploration','grind','quirky','multiplayer','missable','completionist'];
    return (item.categoryIds===undefined||(list(item.categoryIds,id=>categories.includes(id))&&distinct(item.categoryIds)))&&
      (item.hidden===undefined||typeof item.hidden==='boolean')&&
      text(item.title) && string(item.description) && string(item.chapter) &&
      identifier(item.icon) && list(item.steps, text) && externalLink(item.source);
  }

  function challenge(item) {
    return text(item.title) && text(item.rules) && text(item.level) &&
      ['Ready', 'Active', 'Completed'].includes(item.status);
  }

  function checkSplits(route, splits) {
    if (!list(route, text) || !Array.isArray(splits)) return false;
    if (route.length && splits.length > route.length) return false;
    let previous = 0;
    return splits.every((item, index) => {
      if (!record(item) || !text(item.label) || !ms(item.elapsed) || !ms(item.segment) || (item.skipped!==undefined&&typeof item.skipped!=='boolean')) return false;
      if (route.length && route[index] !== item.label) return false;
      if (item.elapsed - previous !== item.segment) return false;
      previous = item.elapsed;
      return true;
    });
  }

  function finalTime(route, splits, total) {
    if (!ms(total)) return false;
    const last = splits.at(-1)?.elapsed ?? 0;
    return route.length ? route.length === splits.length && total === last : total >= last;
  }

  function run(item) {
    return timestamp(item.finishedAt) && (item.category === undefined || text(item.category)) &&
      (item.timingMethod===undefined||['Real time','Active time','Game time','Real time without loads'].includes(item.timingMethod))&&
      (item.contextKey===undefined||string(item.contextKey)&&item.contextKey.length<=100000)&&
      (item.pauseCount===undefined||ms(item.pauseCount))&&
      (item.realTime===undefined||ms(item.realTime))&&
      (item.skippedSplits===undefined||typeof item.skippedSplits==='boolean')&&
      checkSplits(item.route, item.splits) && finalTime(item.route, item.splits, item.total);
  }

  function clock(item) {
    if (!record(item) || !records(item.history, run) || !ms(item.accumulated) ||
        !checkSplits(item.route, item.splits)) return false;
    if(item.observedAt!==undefined&&!timestamp(item.observedAt))return false;
    if(item.finishedActiveTime!==undefined&&item.finishedActiveTime!==null&&!ms(item.finishedActiveTime))return false;
    if(item.timingMethod!==undefined&&!['Real time','Active time'].includes(item.timingMethod))return false;
    if(item.realAccumulated!==undefined&&!ms(item.realAccumulated))return false;
    if(item.realStartedAt!==undefined&&item.realStartedAt!==null&&!timestamp(item.realStartedAt))return false;
    if(item.contextKey!==undefined&&(!string(item.contextKey)||item.contextKey.length>100000))return false;
    if(item.timingMethod==='Real time'&&(!ms(item.realAccumulated)||(['running','paused'].includes(item.status)&&!timestamp(item.realStartedAt))))return false;
    if (item.status === 'running') return timestamp(item.startedAt);
    if (item.startedAt !== null) return false;
    if (item.status === 'idle') return item.accumulated === 0 && item.splits.length === 0;
    if (item.status === 'paused') return item.timingMethod==='Real time'||item.accumulated >= (item.splits.at(-1)?.elapsed ?? 0);
    return item.status === 'finished' && finalTime(item.route, item.splits, item.accumulated);
  }

  function game(item) {
    if(item.challengeWorkspace!==undefined&&(typeof ChallengeEngine==='undefined'||!ChallengeEngine.validateWorkspace(item.challengeWorkspace)))return false;
    if(item.speedrunCom!==undefined){
      const s=item.speedrunCom;
      if(typeof SpeedrunCom==='undefined'||!record(s)||!string(s.gameId)||s.gameId!==''&&!SpeedrunCom.validId(s.gameId)||!string(s.categoryId)||s.categoryId!==''&&!SpeedrunCom.validId(s.categoryId)||!string(s.gameName)||!string(s.categoryName)||!string(s.gameUrl)||s.gameUrl!==''&&!SpeedrunCom.safeWebUrl(s.gameUrl)||!['per-game','per-level'].includes(s.categoryType)||!string(s.levelId)||s.levelId!==''&&!SpeedrunCom.validId(s.levelId)||!string(s.levelName)||!SpeedrunCom.methods.includes(s.timingMethod)||!record(s.variables)||Object.keys(s.variables).length>500||!Object.entries(s.variables).every(([key,value])=>SpeedrunCom.validId(key)&&SpeedrunCom.validId(value)))return false;
    }
    if(item.steamCatalog!=null){
      try{if(readCatalogSnapshot(item.steamCatalog).appId!==appIdFor(item))return false;}catch{return false;}
    }
    if(item.steamObservation!=null){
      const o=item.steamObservation;
      if(!record(o) || !checkedTime(o.checkedUtc) || !list(o.unlocked,text) || !list(o.locked,text))return false;
    }
    if(item.desktopReports!=null && (!Array.isArray(item.desktopReports)||item.desktopReports.some(r=>!record(r)||!text(r.id))))return false;
    if (!text(item.name) || !string(item.genre) || !text(item.platform) ||
        !string(item.routeLabel) || !artwork(item.art) || !externalLink(item.listing) ||
        !text(item.category) || !list(item.chapters, text) ||
        !records(item.achievements, achievement) || !records(item.challenges, challenge) ||
        !clock(item.clock)) return false;
    const ids = new Set(item.achievements.map(a => a.id));
    return list(item.unlocked, id => ids.has(id)) && distinct(item.unlocked) &&
      list(item.completed, index => Number.isInteger(index) && index >= 0 && index < item.chapters.length) &&
      distinct(item.completed);
  }

  return record(value) && value.version === 1 && (value.tracker === undefined || validTrackerState(value.tracker)) &&
    (value.routeLibrary === undefined || validRouteLibraryState(value.routeLibrary)) && records(value.games, game) &&
    value.games.some(item => item.id === value.active);
}
