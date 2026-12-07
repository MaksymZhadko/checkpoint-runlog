'use strict';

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
    return text(item.title) && string(item.description) && string(item.chapter) &&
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
      if (!record(item) || !text(item.label) || !ms(item.elapsed) || !ms(item.segment)) return false;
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
      checkSplits(item.route, item.splits) && finalTime(item.route, item.splits, item.total);
  }

  function clock(item) {
    if (!record(item) || !records(item.history, run) || !ms(item.accumulated) ||
        !checkSplits(item.route, item.splits)) return false;
    if (item.status === 'running') return timestamp(item.startedAt);
    if (item.startedAt !== null) return false;
    if (item.status === 'idle') return item.accumulated === 0 && item.splits.length === 0;
    if (item.status === 'paused') return item.accumulated >= (item.splits.at(-1)?.elapsed ?? 0);
    return item.status === 'finished' && finalTime(item.route, item.splits, item.accumulated);
  }

  function game(item) {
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

  return record(value) && value.version === 1 && (value.routeLibrary === undefined || validRouteLibraryState(value.routeLibrary)) && records(value.games, game) &&
    value.games.some(item => item.id === value.active);
}
