'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(process.argv[2] || path.join(__dirname, '../docs'));
const engine = require(path.join(root, 'challenge-engine.js'));
const now = Date.parse('2026-12-10T18:00:00Z');
const goal = (id, kind = 'manual', target = '', limit = 0, scope = 'during-attempt') => ({ id, label: id + ' requirement', kind, target, limit, scope });
const definition = (...goals) => ({ id: 'test', title: 'Personal challenge', rules: 'The whole chosen route.', level: 'Custom', presetId: '', goals: goals.length ? goals : [goal('finish', 'finish'), goal('review')] });
const clone = x => JSON.parse(JSON.stringify(x));
function workspace(d = definition(), baseline = null) { const w = engine.createWorkspace();engine.addDefinition(w, d);engine.arm(w, d.id, '504230', now);engine.bindRun(w, '504230', 'run-1', now, baseline);return w; }
const evidence = (w, id) => engine.current(w).goals.find(g => g.goalId === id);
const observe = (w, data, at = now + 1000) => engine.observe(w, { appId: '504230', runId: 'run-1', kind: 'checkpoint', target: 'C01', source: 'adapter', at: new Date(at).toISOString(), ...data }, now + 1000);
const finish = (w, realTimeMs = 1000, outcome = 'Completed') => engine.finishRun(w, { appId: '504230', runId: 'run-1', realTimeMs, outcome }, now + 1000);
let count = 0;
function test(name, fn) { fn();count++;console.log('PASS ' + name); }

test('definitions require explicit unique measurable goals and bounded values', () => {
  assert(engine.validateDefinition(definition()));
  for (const d of [definition(), definition(goal('same'), goal('same')), definition(goal('time', 'time')), definition(goal('checkpoint', 'checkpoint')), definition(goal('death', 'deaths', '', 0.5))]) {
    if (d.goals.length === 2 && d.goals[0].id === 'finish') d.goals = [];
    assert.equal(engine.validateDefinition(d), false);
  }
  assert.equal(engine.validateDefinition({ ...definition(), title: ' '.repeat(4) }), false);
});
test('arming and binding are explicit and tied to one game and one run', () => {
  const w = engine.createWorkspace();engine.addDefinition(w, definition());
  engine.arm(w, 'test', '504230', now);
  assert.equal(engine.bindRun(w, '367520', 'run-1', now), false);
  assert.equal(engine.bindRun(w, '504230', '', now), false);
  assert.equal(engine.current(w).status, 'Armed');
  assert(engine.bindRun(w, '504230', 'run-1', now));
  assert.equal(engine.bindRun(w, '504230', 'run-2', now), false);
  assert.throws(() => engine.arm(w, 'test', '504230', now), /current challenge/);
});
test('finishing the timer never confirms unobserved full-run rules', () => {
  const w = workspace();
  assert.equal(engine.confirmGoal(w, 'review', true, 'Too early', now), false);
  finish(w);assert.equal(engine.current(w).status, 'Needs review');
  assert.equal(evidence(w, 'finish').evidence, 'automatic');
  assert.equal(evidence(w, 'review').result, 'pending');
  assert(engine.confirmGoal(w, 'review', true, 'Checked the whole replay.', now + 1001));
  assert.equal(engine.current(w).status, 'Completed');
  assert.equal(evidence(w, 'review').evidence, 'manual');
  assert(engine.validateWorkspace(w));
});
test('checkpoint progress rejects unrelated, pre-run, stale and future telemetry', () => {
  const w = workspace(definition(goal('chapter', 'checkpoint', 'C01')));
  for (const change of [{ appId: '367520' }, { runId: 'old-run' }, { runId: '' }, { source: 'guessed' }, { at: new Date(now - 1).toISOString() }, { at: new Date(now + 10000).toISOString() }]) assert.equal(observe(w, change), false);
  assert.equal(engine.observe(w, { appId: '504230', runId: 'run-1', kind: 'checkpoint', source: 'adapter', target: 'C01', at: new Date(now).toISOString() }, now + 120001), false);
  assert.equal(evidence(w, 'chapter').result, 'pending');
  assert(observe(w, {}));assert.equal(evidence(w, 'chapter').evidence, 'automatic');
});
test('manual checkpoint evidence is labeled and undo revokes its completion', () => {
  const w = workspace(definition(goal('chapter', 'checkpoint', 'C01')));
  assert(observe(w, { source: 'manual' }));assert.equal(evidence(w, 'chapter').evidence, 'manual');
  assert(engine.withdrawCheckpoint(w, 'c01', now + 1001));assert.equal(evidence(w, 'chapter').result, 'pending');
  finish(w);assert.equal(engine.current(w).status, 'Needs review');
});
test('time limits use supplied continuous real time and cannot be manually overridden', () => {
  const w = workspace(definition(goal('time', 'time', '', 1000)));
  assert.equal(engine.confirmGoal(w, 'time', true, 'Pause should not help', now), false);
  finish(w, 1001);assert.equal(engine.current(w).status, 'Failed');assert.equal(evidence(w, 'time').observedNumber, 1001);
  assert.equal(engine.confirmGoal(w, 'time', true, '', now + 2000), false);
  const exact = workspace(definition(goal('time', 'time', '', 1000)));finish(exact, 1000);assert.equal(engine.current(exact).status, 'Completed');
});
test('no-death silence remains unverified until the runner checks complete coverage', () => {
  const w = workspace(definition(goal('deaths', 'deaths')));finish(w);
  assert.equal(engine.current(w).status, 'Needs review');
  assert.equal(evidence(w, 'deaths').evidence, 'none');
  assert(engine.confirmGoal(w, 'deaths', true, 'Reviewed the whole attempt.', now + 1001));
  assert.equal(engine.current(w).status, 'Completed');
});
test('death events are bounded, deduplicated and permanently fail exceeded limits', () => {
  const w = workspace(definition(goal('deaths', 'deaths', '', 1)));
  assert(observe(w, { kind: 'death', eventId: 'life-1' }));assert.equal(engine.current(w).deathCount, 1);
  assert.equal(observe(w, { kind: 'death', eventId: 'life-1' }), false);
  assert.equal(observe(w, { kind: 'death', eventId: '' }), false);
  assert(observe(w, { kind: 'death', eventId: 'life-2' }));assert.equal(engine.current(w).status, 'Failed');
  finish(w);assert.equal(engine.current(w).status, 'Failed');
  assert.equal(engine.confirmGoal(w, 'deaths', true, 'Cannot erase failures', now + 2000), false);
});
test('already owned achievements do not count as new attempt unlocks', () => {
  const w = workspace(definition(goal('fresh', 'achievement', 'OLD'), goal('owned', 'achievement', 'OLD', 0, 'owned')), ['OLD']);
  assert.equal(evidence(w, 'owned').result, 'pass');assert.equal(evidence(w, 'fresh').result, 'pending');
  observe(w, { kind: 'achievements', source: 'steam', ids: ['OLD'] });
  assert.equal(evidence(w, 'fresh').result, 'pending');
});
test('a first late Steam snapshot sets a baseline instead of inventing a new unlock', () => {
  const w = workspace(definition(goal('old', 'achievement', 'OLD'), goal('new', 'achievement', 'NEW')));
  assert.equal(observe(w, { kind: 'achievements', source: 'manual', ids: ['OLD'] }), false);
  observe(w, { kind: 'achievements', source: 'steam', ids: ['OLD'] });assert.equal(evidence(w, 'old').result, 'pending');
  observe(w, { kind: 'achievements', source: 'steam', ids: ['OLD', 'NEW'] });assert.equal(evidence(w, 'new').result, 'pass');
});
test('interruption and wrong-run finish cannot silently complete a challenge', () => {
  const w = workspace(definition(goal('finish', 'finish')));
  assert.equal(engine.finishRun(w, { appId: '504230', runId: 'old-run', realTimeMs: 1, outcome: 'Completed' }, now), false);
  assert.equal(engine.finishRun(w, { appId: '504230', runId: 'run-1', realTimeMs: -1, outcome: 'Completed' }, now), false);
  finish(w, 1000, 'Interrupted');assert.equal(engine.current(w).status, 'Failed');
});
test('active definitions are immutable and attempt snapshots survive edits and deletion', () => {
  const d = definition(), w = workspace(d);d.title = 'Changed elsewhere';assert.equal(engine.current(w).definition.title, 'Personal challenge');
  assert.throws(() => engine.addDefinition(w, { ...definition(), title: 'Cheaper goal' }), /Finish or cancel/);
  assert.throws(() => engine.removeDefinition(w, 'test'), /Finish or cancel/);
  const duplicate = engine.duplicateDefinition(w, 'test');assert.notEqual(duplicate.id, 'test');
  engine.cancel(w, now + 1000);assert(engine.removeDefinition(w, 'test'));assert.equal(w.attempts.length, 1);
  assert.equal(w.attempts[0].definition.title, 'Personal challenge');assert(engine.validateWorkspace(w));
});
test('retry uses a fresh evidence set and retains previous failed attempt', () => {
  const w = workspace();const old = engine.current(w).id;engine.fail(w, 'Bad route', now + 1);engine.arm(w, 'test', '504230', now + 2);engine.bindRun(w, '504230', 'run-2', now + 2);
  assert.notEqual(engine.current(w).id, old);assert.equal(w.attempts[1].status, 'Failed');assert(engine.current(w).goals.every(e => e.result === 'pending'));
});
test('backup validation rejects malformed evidence and invented completion states', () => {
  const w = workspace();assert(engine.validateWorkspace(w));
  for (const mutate of [x => x.attempts[0].status = 'Verified', x => x.attempts[0].status = 'Completed', x => x.attempts[0].goals[1].goalId = 'missing', x => x.attempts[0].goals[0].result = 'pass', x => x.attempts[0].realTimeMs = Infinity, x => x.activeAttemptId = 'missing']) {
    const broken = clone(w);mutate(broken);assert.equal(engine.validateWorkspace(broken), false);
  }
});
test('presets cover supported games and always state their personal, editable scope', () => {
  const canonical = JSON.parse(fs.readFileSync(path.join(__dirname, '../companion-src/assets/challenge-presets.json'), 'utf8'));
  const shipped = JSON.parse(fs.readFileSync(path.join(root, 'challenge-presets.json'), 'utf8'));assert.deepEqual(shipped, canonical);
  assert(canonical.presets.every(p => engine.validateDefinition(p.definition)));
  assert.match(canonical.notice, /not official/i);
  for (const id of ['412020', '1449560', '286690', '504230', '367520']) assert(engine.presetsFor(canonical, id).length >= 4);
  assert.equal(engine.presetsFor(canonical, 'unknown').length, 3);
  for (const p of canonical.presets) assert.match(p.definition.rules, /Personal/);
});
test('game presets reference real achievement IDs and preserve manual full-run review', () => {
  const catalog = JSON.parse(fs.readFileSync(path.join(root, 'challenge-presets.json'), 'utf8'));
  const games = catalog.presets.filter(p => !p.appIds.includes('*'));
  assert.equal(games.length, 9);
  for (const preset of games) {
    const goals = preset.definition.goals, targets = goals.filter(g => g.kind === 'achievement').map(g => g.target);
    assert(goals.some(g => g.kind === 'manual'), preset.id + ' needs final run review');
    assert(targets.length > 0, preset.id + ' must contain concrete achievement tasks');
    assert(goals.filter(g => g.kind === 'achievement').every(g => g.scope === 'during-attempt'), preset.id + ' must not borrow old account unlocks');
    assert.match(preset.definition.rules, /already unlocked/);
    for (const appId of preset.appIds) {
      const files = ['steam-catalog', 'goal-catalog'].map(folder => path.join(__dirname, '../companion-src/assets', folder, appId + '.json'));
      const file = files.find(file => fs.existsSync(file));assert(file, appId);
      const raw = JSON.parse(fs.readFileSync(file, 'utf8')), rows = raw.response?.achievements || raw.achievements;
      const ids = new Set(rows.map(row => row.internal_name || row.id));
      for (const target of targets) assert(ids.has(target), preset.id + ' unknown achievement ' + appId + '/' + target);
      const source = preset.sources.find(source => source.appId === appId);
      assert.deepEqual(source.achievementIds, targets);assert.equal(source.url, 'https://steamcommunity.com/stats/' + appId + '/achievements');
    }
    for (const incompatible of [['all_bad', 'all_good'], ['2033_survival', '2033_spartan'], ['NAILSMITH_KILL', 'NAILSMITH_SPARE'], ['NIGHTMARE_GRIMM', 'BANISHMENT']])
      assert(!incompatible.every(id => targets.includes(id)), preset.id + ' combines mutually exclusive tasks');
  }
});
test('Metro diary and hard completion scopes match the bundled routes and catalog conditions', () => {
  const presets = JSON.parse(fs.readFileSync(path.join(root, 'challenge-presets.json'), 'utf8')).presets;
  const get = id => presets.find(p => p.id === id);
  const route = JSON.parse(fs.readFileSync(path.join(__dirname, '../companion-src/routes/metro-2033-redux.json'), 'utf8'));
  const diaries = get('metro2033-hard-completion').definition.goals.filter(g => g.kind === 'checkpoint');
  assert.equal(diaries.length, 51);
  assert.deepEqual(diaries.map(g => g.target), Array.from({length: 51}, (_, i) => 'D' + String(i + 1).padStart(2, '0')));
  for (const goal of diaries) assert(route.Flags.some(flag => flag.Code === goal.target), goal.target);
  const exodus = get('exodus-hard-completion');
  assert.deepEqual(exodus.definition.goals.filter(g => g.kind === 'achievement').map(g => g.target), ['hardcore', 'librarian', 'old_world_pictures', 'full_armor_set']);
  assert.match(exodus.definition.rules, /70 diary pages/);assert.match(exodus.definition.rules, /21 postcards/);
  assert.match(get('exodus-two-colonels').definition.rules, /9 diary pages/);
  assert(get('hollow-knight-completion').definition.goals.some(g => g.target === 'STEELSOUL_COMPLETION'));
  assert(get('hollow-knight-112').definition.goals.some(g => g.target === 'COMPLETIONGG'));
  assert(!get('hollow-knight-112').definition.goals.some(g => g.target === 'ENDINGD'), '112% checklist must not silently require the fifth Pantheon');
  assert(get('celeste-completion').definition.goals.some(g => g.target === 'STRB3'));
  assert.equal(get('celeste-bc-sides').definition.goals.filter(g => /^BSIDE[1-8]$/.test(g.target)).length, 8);
  assert.deepEqual(get('celeste-farewell').definition.goals.filter(g => g.kind === 'achievement').map(g => g.target), ['FAREWELL', 'WOW']);
});
console.log(count + ' personal challenge regression groups passed for ' + root);
