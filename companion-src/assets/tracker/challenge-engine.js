/* Personal challenge evidence. This module never treats a checklist as leaderboard verification. */
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.ChallengeEngine = api;
})(typeof globalThis === 'object' ? globalThis : this, function () {
  'use strict';
  const kinds = ['manual', 'checkpoint', 'achievement', 'finish', 'time', 'deaths'];
  const limit = 31536000000;
  const copy = value => JSON.parse(JSON.stringify(value));
  const stamp = now => new Date(now).toISOString();
  const uuid = () => globalThis.crypto?.randomUUID?.() || 'challenge-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2);
  const same = (a, b) => String(a).toLowerCase() === String(b).toLowerCase();
  const cleanIds = values => [...new Map((Array.isArray(values) ? values : []).filter(x => typeof x === 'string' && x.trim() && x.length <= 200).map(x => [x.toLowerCase(), x])).values()].slice(0, 10000);
  const current = workspace => workspace?.attempts?.find(a => a?.id === workspace.activeAttemptId) || null;
  const isOpen = attempt => !!attempt && ['Armed', 'Active', 'Needs review'].includes(attempt.status);
  const createWorkspace = () => ({ definitions: [], attempts: [], activeAttemptId: '' });

  function validateDefinition(definition) {
    const d = definition;
    if (!d || typeof d.id !== 'string' || !d.id.trim() || d.id.length > 80 || typeof d.title !== 'string' || !d.title.trim() || d.title.length > 200 ||
      typeof d.rules !== 'string' || d.rules.length > 8000 || typeof d.level !== 'string' || d.level.length > 100 ||
      !Array.isArray(d.goals) || !d.goals.length || d.goals.length > 100) return false;
    const ids = new Set();
    for (const g of d.goals) {
      if (!g || typeof g.id !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(g.id) || ids.has(g.id) || typeof g.label !== 'string' || !g.label.trim() || g.label.length > 500 ||
        !kinds.includes(g.kind) || typeof g.target !== 'string' || g.target.length > 200 || ['checkpoint', 'achievement'].includes(g.kind) && !g.target.trim() ||
        !Number.isSafeInteger(g.limit) || g.limit < 0 || g.limit > limit || g.kind === 'time' && g.limit === 0 || g.kind === 'deaths' && g.limit > 1000000 ||
        !['during-attempt', 'owned'].includes(g.scope)) return false;
      ids.add(g.id);
    }
    return true;
  }

  function cloneDefinition(d) {
    if (!validateDefinition(d)) throw new Error('A challenge needs a name and valid goals. Time limits are milliseconds; death limits are whole counts.');
    return { id: d.id, title: d.title.trim(), rules: d.rules.trim(), level: d.level.trim(), presetId: d.presetId || '',
      goals: d.goals.map(g => ({ id: g.id, label: g.label.trim(), kind: g.kind, target: g.target.trim(), limit: g.limit, scope: g.scope })) };
  }
  function validAttempt(a) {
    const short = (s, maximum = 100) => typeof s === 'string' && s.length <= maximum;
    const date = s => typeof s === 'string' && s.length <= 64 && Number.isFinite(Date.parse(s));
    const ids = (list, maximum = 10000) => Array.isArray(list) && list.length <= maximum && list.every(x => short(x, 200) && x.trim());
    if (!a || !short(a.id, 100) || !a.id || !short(a.definitionId, 80) || !short(a.appId, 100) || !a.appId || !short(a.runId, 100) ||
      !['Armed', 'Active', 'Needs review', 'Completed', 'Failed', 'Cancelled'].includes(a.status) || !date(a.startedUtc) ||
      !(a.finishedUtc === '' || date(a.finishedUtc)) || !short(a.outcome) || !short(a.note, 1000) || !validateDefinition(a.definition) ||
      a.definitionId !== a.definition.id || !Array.isArray(a.goals) || a.goals.length !== a.definition.goals.length ||
      !ids(a.baselineAchievements) || typeof a.baselineKnown !== 'boolean' || !ids(a.seenEvents) ||
      !(a.realTimeMs === null || Number.isSafeInteger(a.realTimeMs) && a.realTimeMs >= 0 && a.realTimeMs <= limit) ||
      !Number.isSafeInteger(a.deathCount) || a.deathCount < 0 || a.deathCount > 10000) return false;
    const keys = new Set(a.definition.goals.map(g => g.id));
    for (const e of a.goals) {
      if (!e || !keys.delete(e.goalId) || !['pending', 'pass', 'fail'].includes(e.result) || !['none', 'automatic', 'manual'].includes(e.evidence) ||
        !short(e.detail, 1000) || !(e.checkedUtc === '' || date(e.checkedUtc)) || !Number.isSafeInteger(e.observedNumber) || e.observedNumber < 0 || e.observedNumber > limit ||
        e.result !== 'pending' && (e.evidence === 'none' || !date(e.checkedUtc))) return false;
    }
    if (['Active', 'Needs review', 'Completed'].includes(a.status) && !a.runId) return false;
    if (['Needs review', 'Completed'].includes(a.status) && (a.outcome !== 'Completed' || !Number.isSafeInteger(a.realTimeMs) || !date(a.finishedUtc))) return false;
    if (a.status === 'Completed' && a.goals.some(e => e.result !== 'pass')) return false;
    if (a.status === 'Needs review' && (!a.goals.some(e => e.result === 'pending') || a.goals.some(e => e.result === 'fail'))) return false;
    return true;
  }
  function validateWorkspace(w) {
    if (!w || !Array.isArray(w.definitions) || w.definitions.length > 100 || !w.definitions.every(validateDefinition) ||
      new Set(w.definitions.map(d => d.id)).size !== w.definitions.length || !Array.isArray(w.attempts) || w.attempts.length > 500 || !w.attempts.every(validAttempt) ||
      new Set(w.attempts.map(a => a.id)).size !== w.attempts.length || typeof w.activeAttemptId !== 'string' ||
      w.activeAttemptId !== '' && !w.attempts.some(a => a.id === w.activeAttemptId)) return false;
    return w.attempts.every(a => !isOpen(a) || a.id === w.activeAttemptId);
  }
  function addDefinition(workspace, definition) {
    const d = cloneDefinition(definition), active = current(workspace);
    if (isOpen(active) && active.definitionId === d.id) throw new Error('Finish or cancel this attempt before changing its rules.');
    if (!Array.isArray(workspace.definitions)) workspace.definitions = [];
    const i = workspace.definitions.findIndex(item => item.id === d.id);
    if (i < 0) {
      if (workspace.definitions.length >= 100) throw new Error('This game already has 100 challenge definitions.');
      workspace.definitions.push(d);
    } else workspace.definitions[i] = d;
    return d;
  }
  function duplicateDefinition(workspace, id) {
    const original = workspace.definitions.find(d => d.id === id);
    if (!original) throw new Error('Challenge not found.');
    const d = cloneDefinition(original);d.id = uuid();d.title = d.title.slice(0, 192) + ' (copy)';
    return addDefinition(workspace, d);
  }
  function removeDefinition(workspace, id) {
    const a = current(workspace);
    if (isOpen(a) && a.definitionId === id) throw new Error('Finish or cancel this attempt before deleting its definition.');
    const before = workspace.definitions.length;
    workspace.definitions = workspace.definitions.filter(d => d.id !== id);
    return workspace.definitions.length !== before;
  }
  function presetsFor(catalog, appId) {
    return (catalog?.presets || []).filter(p => p && Array.isArray(p.appIds) && (p.appIds.includes('*') || p.appIds.includes(String(appId))) && validateDefinition(p.definition)).map(copy);
  }
  function arm(workspace, id, appId, now = Date.now()) {
    if (!String(appId || '').trim()) throw new Error('Select a game first.');
    if (isOpen(current(workspace))) throw new Error('Finish or cancel the current challenge attempt first.');
    const definition = cloneDefinition(workspace.definitions.find(d => d.id === id));
    const a = { id: uuid(), definitionId: id, appId: String(appId), runId: '', status: 'Armed', startedUtc: stamp(now), finishedUtc: '', outcome: '', note: '', definition,
      goals: definition.goals.map(g => ({ goalId: g.id, result: 'pending', evidence: 'none', detail: '', checkedUtc: '', observedNumber: 0 })),
      baselineAchievements: [], baselineKnown: false, seenEvents: [], realTimeMs: null, deathCount: 0 };
    if (!Array.isArray(workspace.attempts)) workspace.attempts = [];
    workspace.attempts.unshift(a);workspace.attempts.length = Math.min(workspace.attempts.length, 500);workspace.activeAttemptId = a.id;
    return a;
  }
  function set(e, result, evidence, detail, now, observedNumber = 0) {
    Object.assign(e, { result, evidence, detail, checkedUtc: stamp(now), observedNumber });
  }
  function applyAchievements(a, ids, now, baselineOnly) {
    for (const g of a.definition.goals.filter(g => g.kind === 'achievement')) {
      const e = a.goals.find(e => e.goalId === g.id);
      if (e.result === 'fail' || !ids.some(id => same(id, g.target))) continue;
      if (g.scope === 'owned') set(e, 'pass', 'automatic', 'Owned achievement confirmed by a fresh Steam snapshot; this is account progress.', now);
      else if (!baselineOnly && a.baselineKnown && !a.baselineAchievements.some(id => same(id, g.target)))
        set(e, 'pass', 'automatic', "Achievement changed from locked to unlocked after this attempt's baseline.", now);
    }
  }
  function bindRun(workspace, appId, runId, now = Date.now(), baselineAchievements = null) {
    const a = current(workspace);
    if (!a || a.status !== 'Armed' || a.appId !== String(appId) || !String(runId || '').trim()) return false;
    a.runId = String(runId);a.status = 'Active';a.startedUtc = stamp(now);a.baselineKnown = Array.isArray(baselineAchievements);a.baselineAchievements = cleanIds(baselineAchievements);
    if (a.baselineKnown) applyAchievements(a, a.baselineAchievements, now, true);
    return true;
  }
  function observe(workspace, ev, now = Date.now()) {
    const a = current(workspace), at = Date.parse(ev?.at), start = Date.parse(a?.startedUtc);
    if (!a || a.status !== 'Active' || !ev || String(ev.appId) !== a.appId || !ev.runId || String(ev.runId) !== a.runId ||
      !Number.isFinite(at) || !Number.isFinite(start) || at < start || at > now + 5000 || now - at > 120000) return false;
    let changed = false;
    if (ev.kind === 'achievements' && ev.source === 'steam' && Array.isArray(ev.ids)) {
      const ids = cleanIds(ev.ids);applyAchievements(a, ids, now, !a.baselineKnown);
      if (!a.baselineKnown) { a.baselineAchievements = ids;a.baselineKnown = true; }
      changed = true;
    } else if (ev.kind === 'checkpoint' && ['adapter', 'save', 'manual'].includes(ev.source)) {
      for (const g of a.definition.goals.filter(g => g.kind === 'checkpoint' && same(g.target, ev.target))) {
        const e = a.goals.find(e => e.goalId === g.id);if (e.result === 'pass') continue;
        set(e, 'pass', ev.source === 'manual' ? 'manual' : 'automatic', 'Checkpoint recorded by ' + ev.source + ' during this attempt.', now);changed = true;
      }
    } else if (ev.kind === 'death' && ['adapter', 'manual'].includes(ev.source) && typeof ev.eventId === 'string' && /^[A-Za-z0-9_-]{1,64}$/.test(ev.eventId)) {
      const key = 'death:' + ev.eventId;if (a.seenEvents.includes(key) || a.seenEvents.length >= 10000) return false;
      a.seenEvents.push(key);a.deathCount++;changed = true;
      for (const g of a.definition.goals.filter(g => g.kind === 'deaths')) {
        const e = a.goals.find(e => e.goalId === g.id), failed = a.deathCount > g.limit;
        set(e, failed ? 'fail' : 'pending', ev.source === 'manual' ? 'manual' : 'automatic', failed ? 'Observed death count exceeded the allowed maximum.' : 'Observed deaths remain within the limit. Confirm full-run coverage after finishing.', now, a.deathCount);
      }
    }
    evaluate(a);return changed;
  }
  function confirmGoal(workspace, goalId, passed, detail = '', now = Date.now()) {
    const a = current(workspace);
    if (!a || !['Active', 'Needs review'].includes(a.status)) return false;
    const g = a.definition.goals.find(g => g.id === goalId);
    if (!g || ['time', 'finish'].includes(g.kind) || ['manual', 'deaths'].includes(g.kind) && a.status !== 'Needs review') return false;
    const e = a.goals.find(e => e.goalId === goalId);
    if (e.result === 'fail' || g.kind === 'deaths' && a.deathCount > g.limit) return false;
    set(e, passed ? 'pass' : 'fail', 'manual', String(detail || 'Confirmed by the runner.').slice(0, 1000), now, a.deathCount);
    evaluate(a);return true;
  }
  function finishRun(workspace, report, now = Date.now()) {
    const a = current(workspace), r = report;
    if (!a || !r?.runId || String(r.appId) !== a.appId || r.runId !== a.runId || !['Active', 'Failed'].includes(a.status) ||
      !Number.isSafeInteger(r.realTimeMs) || r.realTimeMs < 0 || r.realTimeMs > limit) return false;
    a.realTimeMs = r.realTimeMs;a.finishedUtc = stamp(now);a.outcome = r.outcome || '';
    for (const g of a.definition.goals) {
      const e = a.goals.find(e => e.goalId === g.id);
      if (g.kind === 'finish') set(e, r.outcome === 'Completed' ? 'pass' : 'fail', 'automatic', 'Matching timer run ended as ' + r.outcome + '; game completion still follows your chosen finish condition.', now);
      if (g.kind === 'time') set(e, r.realTimeMs <= g.limit ? 'pass' : 'fail', 'automatic', 'Continuous real time, including manual pauses, checked against the limit.', now, r.realTimeMs);
    }
    if (r.outcome !== 'Completed') { a.status = 'Failed';a.note = 'The linked run ended as ' + r.outcome + '.'; }
    evaluate(a);return true;
  }
  function withdrawCheckpoint(workspace, target, now = Date.now()) {
    const a = current(workspace);if (!a || a.status !== 'Active') return false;
    let changed = false;
    for (const g of a.definition.goals.filter(g => g.kind === 'checkpoint' && same(g.target, target))) {
      const e = a.goals.find(e => e.goalId === g.id);if (e.result !== 'pass') continue;
      set(e, 'pending', 'none', 'The matching checkpoint was undone; record it again.', now);changed = true;
    }
    return changed;
  }
  function evaluate(a) {
    if (!a) return '';
    if (['Cancelled', 'Failed'].includes(a.status)) return a.status;
    if (a.goals.some(g => g.result === 'fail')) { a.status = 'Failed';a.note = 'One or more challenge rules failed.';return a.status; }
    if (Number.isSafeInteger(a.realTimeMs) && a.outcome === 'Completed') a.status = a.goals.length && a.goals.every(g => g.result === 'pass') ? 'Completed' : 'Needs review';
    return a.status;
  }
  function fail(workspace, reason = '', now = Date.now()) {
    const a = current(workspace);if (!isOpen(a)) return false;
    a.status = 'Failed';a.note = String(reason || 'Marked failed by the runner.').slice(0, 1000);a.finishedUtc = stamp(now);return true;
  }
  function cancel(workspace, now = Date.now()) {
    const a = current(workspace);if (!isOpen(a)) return false;
    a.status = 'Cancelled';a.note = 'Attempt cancelled; its evidence remains in history.';a.finishedUtc = stamp(now);return true;
  }
  return { kinds, createWorkspace, current, isOpen, validateDefinition, validateWorkspace, cloneDefinition, addDefinition, duplicateDefinition, removeDefinition, presetsFor,
    arm, bindRun, observe, confirmGoal, finishRun, withdrawCheckpoint, evaluate, fail, cancel };
});
