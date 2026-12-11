// Public, read-only speedrun.com integration. All game mappings are chosen by the runner.
// API data: speedrun.com / CC BY-NC 4.0. No account keys or run submissions are used.
const SpeedrunCom = (() => {
  'use strict';
  const base = 'https://www.speedrun.com/api/v1/';
  const methods = ['realtime', 'realtime_noloads', 'ingame'];
  const idPattern = /^[a-zA-Z0-9]{1,32}$/;
  const validId = value => typeof value === 'string' && idPattern.test(value);
  const text = (value, max = 500) => typeof value === 'string' ? value.slice(0, max) : '';
  const object = value => value && typeof value === 'object' && !Array.isArray(value) ? value : {};
  const array = value => Array.isArray(value) ? value : [];
  const id = value => validId(value) ? value : '';
  function safeWebUrl(value) {
    try {
      const u = new URL(value);
      return u.protocol === 'https:' && ['www.speedrun.com', 'speedrun.com'].includes(u.hostname) &&
        !u.username && !u.password && !u.port && !/[\u0000-\u0020]/.test(value) ? u.href : '';
    } catch { return ''; }
  }
  function normalizeSelection(value) {
    value = object(value);
    const variables = Object.create(null);
    for (const [key, val] of Object.entries(object(value.variables))) if (validId(key) && validId(val)) variables[key] = val;
    return {gameId: id(value.gameId), gameName: text(value.gameName), gameUrl: safeWebUrl(value.gameUrl),
      categoryId: id(value.categoryId), categoryName: text(value.categoryName),
      categoryType: value.categoryType === 'per-level' ? 'per-level' : 'per-game',
      levelId: value.categoryType === 'per-level' ? id(value.levelId) : '', levelName: text(value.levelName),
      timingMethod: methods.includes(value.timingMethod) ? value.timingMethod : 'realtime', variables};
  }
  function parseGame(raw, detail = false) {
    const r = object(raw), rules = object(r.ruleset);
    if (!validId(r.id) || !text(object(r.names).international)) throw new Error('speedrun.com returned an incomplete game.');
    if (detail && ['categories', 'levels', 'variables'].some(key => !Array.isArray(object(r[key]).data)))
      throw new Error('speedrun.com did not include the game categories, levels and variables.');
    const game = {id: r.id, name: text(object(r.names).international), abbreviation: text(r.abbreviation, 200),
      weblink: safeWebUrl(r.weblink), released: Number.isInteger(r.released) ? r.released : null,
      ruleset: {timingMethods: array(rules['run-times']).filter(v => methods.includes(v)),
        defaultTiming: methods.includes(rules['default-time']) ? rules['default-time'] : '',
        requireVideo: rules['require-video'] === true, requireVerification: rules['require-verification'] === true,
        emulatorsAllowed: rules['emulators-allowed'] === true},
      categories: [], levels: [], variables: []};
    game.categories = array(object(r.categories).data).filter(c => validId(c?.id) && ['per-game','per-level'].includes(c.type))
      .slice(0, 500).map(c => ({id: c.id, name: text(c.name), type: c.type, rules: text(c.rules, 100000),
        weblink: safeWebUrl(c.weblink), miscellaneous: c.miscellaneous === true}));
    game.levels = array(object(r.levels).data).filter(l => validId(l?.id)).slice(0, 2000)
      .map(l => ({id: l.id, name: text(l.name), rules: text(l.rules, 100000), weblink: safeWebUrl(l.weblink)}));
    game.variables = array(object(r.variables).data).filter(v => validId(v?.id)).slice(0, 500).map(v => {
      const scope = object(v.scope), vv = object(v.values);
      return {id: v.id, name: text(v.name), categoryId: id(v.category), scope: text(scope.type, 32), levelId: id(scope.level),
        mandatory: v.mandatory === true, subcategory: v['is-subcategory'] === true, userDefined: v['user-defined'] === true,
        defaultValue: id(vv.default), values: Object.entries(object(vv.values)).filter(([key]) => validId(key)).slice(0, 2000)
          .map(([key, value]) => ({id: key, label: text(object(value).label), rules: text(object(value).rules, 100000)}))};
    });
    return game;
  }
  function applicableVariables(game, selection) {
    const s = normalizeSelection(selection), level = s.categoryType === 'per-level';
    return array(game?.variables).filter(v => (!v.categoryId || v.categoryId === s.categoryId) &&
      (v.scope === 'global' || v.scope === 'full-game' && !level || v.scope === 'all-levels' && level ||
        v.scope === 'single-level' && level && v.levelId === s.levelId));
  }
  function validateSelection(selection, game) {
    const s = normalizeSelection(selection), issues = [];
    if (!s.gameId || s.gameId !== game?.id) issues.push('Choose the correct speedrun.com game.');
    const category = array(game?.categories).find(c => c.id === s.categoryId);
    if (!category || category.type !== s.categoryType) issues.push('Choose a category for this game.');
    if (s.categoryType === 'per-level' && !array(game?.levels).some(l => l.id === s.levelId)) issues.push('Choose an individual level.');
    if (!array(game?.ruleset?.timingMethods).includes(s.timingMethod)) issues.push('Choose a timing method supported by this game.');
    const variables = applicableVariables(game, s);
    for (const v of variables) {
      if (!s.variables[v.id] && v.mandatory) issues.push('Choose ' + v.name + '.');
      else if (s.variables[v.id] && !v.values.some(value => value.id === s.variables[v.id])) issues.push('Choose a current value for ' + v.name + '.');
    }
    for (const key of Object.keys(s.variables)) if (!variables.some(v => v.id === key)) issues.push('Remove a variable that does not apply to this category or level.');
    return issues;
  }
  function leaderboardPath(selection) {
    const s = normalizeSelection(selection);
    if (!s.gameId || !s.categoryId || s.categoryType === 'per-level' && !s.levelId) throw new Error('Choose a game, category and any required level.');
    const route = s.categoryType === 'per-level' ? `level/${s.levelId}/${s.categoryId}` : `category/${s.categoryId}`;
    const values = Object.keys(s.variables).sort().map(key => `var-${key}=${s.variables[key]}`);
    return `leaderboards/${s.gameId}/${route}?top=10&embed=players&timing=${s.timingMethod}` + (values.length ? '&' + values.join('&') : '');
  }
  function parseLeaderboard(raw, selection) {
    const r = object(raw), s = normalizeSelection(selection);
    if (r.game !== s.gameId || r.category !== s.categoryId || (r.level || '') !== s.levelId || r.timing !== s.timingMethod || !Array.isArray(r.runs))
      throw new Error('speedrun.com returned a leaderboard for a different selection.');
    for (const [key, value] of Object.entries(s.variables)) if (object(r.values)[key] !== value)
      throw new Error('speedrun.com did not apply the selected leaderboard filters.');
    const players = new Map(array(object(r.players).data).filter(p => p && validId(p.id)).map(p => [p.id, text(object(p.names).international) || text(p.name)]));
    const runs = r.runs.slice(0, 200).map(entry => {
      const run = object(entry.run), times = object(run.times), seconds = times[s.timingMethod + '_t'];
      return {id: id(run.id), place: Number.isInteger(entry.place) && entry.place >= 0 ? entry.place : null,
        players: array(run.players).map(p => text(p?.name) || players.get(p?.id) || (validId(p?.id) ? 'Runner ' + p.id : 'Guest')).join(', '),
        timeMs: typeof seconds === 'number' && Number.isFinite(seconds) && seconds >= 0 && seconds <= 315576000 ? Math.round(seconds * 1000) : null,
        weblink: safeWebUrl(run.weblink), date: text(run.date, 30), verified: object(run.status).status === 'verified'};
    });
    return {weblink: safeWebUrl(r.weblink), gameId: s.gameId, categoryId: s.categoryId, levelId: s.levelId,
      timingMethod: s.timingMethod, variables: {...s.variables}, runs, truncated: r.runs.length > runs.length};
  }
  function createClient(options = {}) {
    const request = options.fetch || globalThis.fetch?.bind(globalThis), now = options.now || Date.now;
    let storage = options.storage;
    if (storage === undefined) { try { storage = globalThis.localStorage; } catch { storage = null; } }
    const cacheKey = 'checkpoint.speedruncom.cache.v1', cache = new Map(), inflight = new Map();
    let retryAt = 0;
    try {
      const saved = JSON.parse(storage?.getItem(cacheKey) || '[]');
      for (const row of array(saved).slice(0, 24)) if (typeof row?.path === 'string' && typeof row.body === 'string' && row.body.length <= 4 * 1024 * 1024 && Number.isFinite(row.at) && row.at <= now() + 5000 && row.at > now() - 30 * 86400000) cache.set(row.path, row);
    } catch { /* A damaged or unavailable optional cache cannot break the tracker. */ }
    function remember(row) {
      cache.delete(row.path); cache.set(row.path, row);
      while (cache.size > 24) cache.delete(cache.keys().next().value);
      let rows = [...cache.values()];
      while (rows.length && JSON.stringify(rows).length > 1800000) rows.shift();
      try { storage?.setItem(cacheKey, JSON.stringify(rows)); } catch { /* Quota or disabled storage: memory cache still works. */ }
    }
    async function get(path, age, parser, refresh) {
      const old = cache.get(path), ageNow = old ? now() - old.at : Infinity;
      const result = (row, cached, stale, message) => ({data: parser(JSON.parse(row.body).data), cached, stale, fetchedAt: row.at, message});
      if (!refresh && old && ageNow >= -5000 && ageNow < age) {
        try { return result(old, true, false, 'Cached from speedrun.com.'); } catch { cache.delete(path); }
      }
      if (inflight.has(path)) return inflight.get(path);
      const pending = (async () => {
        try {
          if (now() < retryAt) throw new Error('speedrun.com asked us to wait before refreshing. Try again after ' + new Date(retryAt).toLocaleTimeString() + '.');
          if (!request) throw new Error('This browser cannot connect to speedrun.com.');
          const controller = typeof AbortController === 'function' ? new AbortController() : null;
          const timeout = controller ? setTimeout(() => controller.abort(), 15000) : null;
          let response, body;
          try {
            response = await request(base + path, {method:'GET', credentials:'omit', redirect:'error', headers:{Accept:'application/json'}, ...(controller ? {signal:controller.signal} : {})});
            if (response.status === 420 || response.status === 429) {
              const delay = Number(response.headers?.get?.('Retry-After'));
              retryAt = now() + (Number.isFinite(delay) && delay > 0 ? Math.min(delay, 3600) : 60) * 1000;
              throw new Error('speedrun.com is rate limiting requests. Wait before refreshing.');
            }
            if (!response.ok) throw new Error('speedrun.com is unavailable (HTTP ' + response.status + ').');
            const length = Number(response.headers?.get?.('Content-Length'));
            if (length > 4 * 1024 * 1024) throw new Error('The speedrun.com response is too large.');
            body = await response.text();
            if (body.length > 4 * 1024 * 1024) throw new Error('The speedrun.com response is too large.');
          } finally { if (timeout !== null) clearTimeout(timeout); }
          const row = {path, at:now(), body};
          const parsed = result(row, false, false, 'Loaded from speedrun.com.'); remember(row); return parsed;
        } catch (error) {
          const message = error?.name === 'AbortError' ? 'speedrun.com did not respond in time.' : (error?.message || 'Could not connect to speedrun.com.');
          if (old && ageNow >= -5000 && ageNow < 30 * 86400000) {
            try { return result(old, true, true, message + ' Showing saved data; check current rules on speedrun.com.'); } catch { cache.delete(path); }
          }
          throw new Error(message + ' You can still open the official game page and use local timing.');
        }
      })();
      inflight.set(path, pending);
      try { return await pending; } finally { inflight.delete(path); }
    }
    return {
      searchGames(name, refresh = false) {
        const query = text(name, 150).trim();
        if (query.length < 2) return Promise.reject(new Error('Enter at least two characters of the game name.'));
        return get('games?name=' + encodeURIComponent(query) + '&max=20', 300000, data => {
          if (!Array.isArray(data)) throw new Error('speedrun.com returned an invalid game search.');
          return data.slice(0, 20).map(item => parseGame(item));
        }, refresh);
      },
      game(gameId, refresh = false) {
        if (!validId(gameId)) return Promise.reject(new Error('Choose a valid speedrun.com game.'));
        return get('games/' + gameId + '?embed=categories,levels,variables', 6 * 3600000, data => {
          const game = parseGame(data, true); if (game.id !== gameId) throw new Error('speedrun.com returned a different game.'); return game;
        }, refresh);
      },
      leaderboard(selection, refresh = false) {
        const captured = normalizeSelection(selection);
        return get(leaderboardPath(captured), 90000, data => parseLeaderboard(data, captured), refresh);
      },
      retryAt: () => retryAt
    };
  }
  return {methods, validId, safeWebUrl, normalizeSelection, parseGame, parseLeaderboard, applicableVariables, validateSelection, leaderboardPath, createClient};
})();
