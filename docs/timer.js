// All clock values are milliseconds. The caller owns persistence and route selection.
const RunClock = (() => {
  function initial() {
    return { status: 'idle', route: [], splits: [], history: [], accumulated: 0, startedAt: null };
  }

  function elapsed(state, now = Date.now()) {
    if (state.status !== 'running') return state.accumulated;
    const lastSplit = state.splits.at(-1)?.elapsed ?? 0;
    // Epoch time lets a run continue across a reload. Keep split durations nonnegative
    // if a device's system clock moves backward during the run.
    return Math.max(lastSplit, state.accumulated + Math.max(0, now - state.startedAt));
  }

  function reset(state) {
    state.status = 'idle';
    state.accumulated = 0;
    state.startedAt = null;
    state.splits = [];
    return true;
  }

  function start(state, now = Date.now()) {
    if (state.status === 'running') return false;
    if (state.status === 'finished') reset(state);
    state.startedAt = now;
    state.status = 'running';
    return true;
  }

  function pause(state, now = Date.now()) {
    if (state.status !== 'running') return false;
    state.accumulated = elapsed(state, now);
    state.status = 'paused';
    state.startedAt = null;
    return true;
  }

  function appendSplit(state, total) {
    const index = state.splits.length;
    const previous = state.splits.at(-1)?.elapsed ?? 0;
    const splitTime = { label: state.route[index] ?? `Split ${index + 1}`, elapsed: total, segment: total - previous };
    state.splits.push(splitTime);
    return splitTime;
  }

  function split(state, now = Date.now()) {
    if (state.status !== 'running') return null;
    if (state.route.length && state.splits.length >= state.route.length) return null;
    return appendSplit(state, elapsed(state, now));
  }

  function finish(state, now = Date.now()) {
    if (state.status !== 'running' && state.status !== 'paused') return null;
    const remaining = state.route.length - state.splits.length;
    if (remaining > 1) return null;
    let total = elapsed(state, now);
    if (remaining === 1) appendSplit(state, total);
    // A runner may hit the last checkpoint, then click Finish to save the attempt.
    if (state.route.length) total = state.splits.at(-1).elapsed;
    const entry = {
      id: globalThis.crypto?.randomUUID?.() ?? `${now.toString(36)}-${Math.random().toString(36).slice(2)}`,
      finishedAt: now,
      route: [...state.route],
      splits: state.splits.map(item => ({ ...item })),
      total
    };
    state.history.unshift(entry);
    state.status = 'finished';
    state.accumulated = total;
    state.startedAt = null;
    return entry;
  }

  function format(ms, precision = true) {
    const centiseconds = Number.isFinite(ms) ? Math.floor(Math.max(0, ms) / 10) : 0;
    const seconds = Math.floor(centiseconds / 100);
    const pad = value => String(value).padStart(2, '0');
    const clock = [Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60].map(pad).join(':');
    return precision ? `${clock}.${pad(centiseconds % 100)}` : clock;
  }

  return { initial, elapsed, start, pause, split, finish, reset, format };
})();
