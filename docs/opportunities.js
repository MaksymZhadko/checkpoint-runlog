'use strict';

// Classification and eligibility are separate: a category never proves that a
// goal is obtainable at the player's current location. This module performs no
// network requests and does not read or write the player's workspace.
const OpportunityEngine = (() => {
  const categories = Object.freeze([
    {id:'story', label:'Story & Progression', short:'Story', icon:'book', description:'Chapters, quests, missions and level progress.'},
    {id:'challenge', label:'Challenge & Difficulty', short:'Challenge', icon:'shield', description:'Difficult modes, skill tests and combat feats.'},
    {id:'playstyle', label:'Playstyle & Self-Imposed Rules', short:'Playstyle', icon:'flag', description:'Special run rules, pacifist goals and weapon restrictions.'},
    {id:'exploration', label:'Collectibles & Exploration', short:'Exploration', icon:'map', description:'Hidden items, secret areas, lore and exploration.'},
    {id:'grind', label:'Grind', short:'Grind', icon:'repeat', description:'Repeated actions, counters, currency and cumulative goals.'},
    {id:'quirky', label:'Misc & Quirky', short:'Misc', icon:'star', description:'Unusual actions and goals without a more specific category.'},
    {id:'multiplayer', label:'Multiplayer / Online', short:'Online', icon:'users', description:'Co-op tasks, online matches and playing with others.'},
    {id:'missable', label:'Missable & Timed', short:'Missable', icon:'clock', description:'Limited windows, chapter-specific actions and timed opportunities.'},
    {id:'completionist', label:'Completionist', short:'Completionist', icon:'trophy', description:'Full completion and goals earned after completing most other objectives.'}
  ].map(Object.freeze));
  const categoryIds = new Set(categories.map(category => category.id));
  const statuses = new Set(['locked','unlocked','unknown']);
  const staleAfterMs = 120000;
  const text = value => typeof value === 'string' ? value.trim() : '';
  const token = value => text(value).toLowerCase().replace(/[^a-z0-9]+/g,' ').trim();
  const own = (object, key) => object && typeof object === 'object' && Object.prototype.hasOwnProperty.call(object,key);
  const idFor = value => /^[1-9]\d{0,9}$/.test(String(value || '')) && Number(value) <= 4294967295 ? String(value) : '';
  const uniqueCategories = values => categories.map(category => category.id).filter(id => Array.isArray(values) && values.includes(id));

  function normalize(row) {
    row = row && typeof row === 'object' ? row : {};
    return {
      ...row,
      id:text(row.id || row.internal_name),
      name:text(row.name || row.title || row.localized_name || row.id || row.internal_name),
      description:text(row.description || row.localized_desc),
      status:statuses.has(row.status) ? row.status : 'unknown',
      hidden:row.hidden === true || row.hidden === 1,
      kind:row.kind === 'guide' ? 'guide' : 'steam'
    };
  }

  function gameRule(appId, rules) {
    const id = idFor(appId);
    return id && own(rules?.games,id) && typeof rules.games[id] === 'object' ? rules.games[id] : null;
  }

  function findRule(row, appId, rules) {
    const entries = gameRule(appId,rules)?.achievements;
    if (!entries || typeof entries !== 'object') return null;
    if (own(entries,row.id)) return entries[row.id];
    const lower = row.id.toLowerCase();
    const match = Object.keys(entries).find(key => key.toLowerCase() === lower ||
      Array.isArray(entries[key]?.aliases) && entries[key].aliases.some(alias => text(alias).toLowerCase() === lower));
    if (match) return entries[match];
    // Only personal guides may match a display title. Official snapshots must
    // retain their exact API identity rather than borrow another goal's rule.
    if (row.kind === 'guide') {
      const matches = Object.values(entries).filter(rule => text(rule?.name).toLowerCase() === row.name.toLowerCase());
      if (matches.length === 1) return matches[0];
    }
    return null;
  }

  function inferCategories(row) {
    const value = (row.name + ' ' + row.description).toLowerCase();
    const result = [];
    const add = (id, expression) => { if (expression.test(value)) result.push(id); };
    add('story', /\b(?:complete|finish|beat|clear)\b.{0,80}\b(?:chapter|level|campaign|game|quest|mission)\b|\b(?:defeat|rescue|reach|escape|pass)\b/);
    add('challenge', /\b(?:hardcore|difficulty|hardest|nightmare|steel soul|iron mode|b[- ]side|c[- ]sides?|trial|pantheon|boss|defeat|speedrun)\b|without (?:dying|taking.{0,20}damage)|under \d+ (?:hours?|minutes?|seconds?)/);
    add('playstyle', /\b(?:without|pacifist|no[- ]kill|one weapon|single weapon|only|stealthily|unnoticed|speedrun|steel soul|iron mode)\b|under \d+ (?:hours?|minutes?)|with (?:a |the )?(?:crossbow|tikhar|revolver|shotgun|rifle|throwing kniv|flamethrower|pneumatic weapon)|every ranged weapon/);
    add('exploration', /\b(?:collect|find|discover|explore|secret|hidden|diar(?:y|ies)|post ?cards?|stashes?|treasure|map|charms?|mask shards?|vessel fragments?|strawberr(?:y|ies)|cassette|crystal heart|grubs?|lore|upgrades?)\b/);
    add('grind', /\b(?:kill|defeat|win|stun|knock|craft|spend|use|make|earn|farm|exchange|disarm|wipe|collect|acquire|save|open)\b.{0,30}\b\d+\b|\b(?:cumulative|in total|total of|times|currency|coins)\b/);
    add('multiplayer', /\b(?:multiplayer|online|co[- ]op|cooperative|pvp|ranked|teammates?|other players?|friends? in|with (?:a |your )?friend)\b/);
    add('missable', /\b(?:missable|limited[- ]time|time[- ]limited|timed event|point of no return|before leaving|one chance|seasonal event)\b/);
    add('completionist', /(?:earn|unlock|complete|obtain|achieve).{0,35}(?:all (?:other )?achievements|all (?:other )?trophies|100\s*%|112\s*%)|\b(?:platinum|completionist|complete collection)\b/);
    if (!result.length) result.push('quirky');
    return uniqueCategories(result);
  }

  function classify(input, appId, rules) {
    const row = normalize(input), rule = findRule(row,appId,rules);
    const override = row.kind === 'guide' ? uniqueCategories(row.categoryIds) : [];
    const curated = uniqueCategories(rule?.categories);
    return {
      categoryIds:override.length ? override : curated.length ? curated : inferCategories(row),
      inferred:!override.length && !curated.length,
      rule:rule || null,
      hidden:row.hidden || rule?.hidden === true,
      classificationSource:override.length ? 'Your guide categories' : curated.length ? 'Curated from bundled definitions and guides' : 'Suggested from the achievement text'
    };
  }

  function chapters(appId, rules) {
    return (gameRule(appId,rules)?.chapters || []).filter(value => typeof value === 'string' && value.trim());
  }

  function contextChapter(context, game) {
    if (text(context.chapter)) return text(context.chapter);
    const zone = token(context.zone);
    const mapping = game?.zoneChapters || {};
    const key = Object.keys(mapping).find(name => token(name) === zone);
    return key ? text(mapping[key]) : '';
  }

  function contextEvidence(context, expectedAppId, now) {
    if (expectedAppId && idFor(context.appId) !== expectedAppId)
      return {valid:false, source:'none', reason:'This context belongs to a different game. Select your current game and chapter.'};
    const source = text(context.source).toLowerCase();
    if (source === 'manual') return {valid:true, source:'manual', reason:'Based on your selected chapter or area.'};
    if (source !== 'detected' && source !== 'live')
      return {valid:false, source:'none', reason:'Choose your current chapter or connect a supported game signal.'};
    const updated = typeof context.updatedAt === 'number' ? context.updatedAt : Date.parse(context.updatedAt);
    if (!Number.isFinite(updated) || now - updated > staleAfterMs || updated - now > 5000)
      return {valid:false, source:'stale', reason:'The last detected game signal is stale. Refresh it or choose your chapter manually.'};
    return {valid:true, source:'detected', reason:'Matched a recent game signal.'};
  }

  function evaluate(rows, context, rules, options = {}) {
    context = context && typeof context === 'object' ? context : {};
    const now = Number.isFinite(options.now) ? options.now : Date.now();
    const expectedAppId = idFor(options.appId || context.appId);
    const game = gameRule(expectedAppId,rules), chapter = contextChapter(context,game), zone = text(context.zone);
    const evidence = contextEvidence(context,expectedAppId,now);
    const completed = new Set((Array.isArray(context.completedIds) ? context.completedIds : []).map(value => text(value).toLowerCase()));
    const normalized = (Array.isArray(rows) ? rows : []).map(normalize).filter(row => row.id && row.name);
    for (const row of normalized) if (row.status === 'unlocked') completed.add(row.id.toLowerCase());
    const result = [];
    for (const row of normalized) {
      const classification = classify(row,expectedAppId,rules);
      if (classification.hidden && row.status !== 'unlocked' && !options.showHidden) continue;
      if (row.status === 'unlocked' && !options.includeCompleted) continue;
      let rule = classification.rule;
      if (row.kind === 'guide' && text(row.chapter) && !/^(?:full campaign|anywhere|any chapter)$/i.test(text(row.chapter))) {
        rule = {...(rule || {}),chapters:[text(row.chapter)],note:text(row.description),source:text(row.source) || rule?.source};
      }
      const entry = {
        ...row,
        ...classification,
        rule:rule || null,
        hidden:classification.hidden,
        appId:expectedAppId,
        availability:'context-needed',
        reason:'No chapter-specific rule is available for this goal. Check its guide before treating it as obtainable now.',
        warning:text(rule?.warning),
        source:text(rule?.source),
        note:text(rule?.note),
        partial:rule?.partial === true,
        contextSource:evidence.source,
        evidence:evidence.reason,
        chapter,
        requirements:[]
      };
      if (row.kind === 'guide') entry.evidence = 'Your personal checklist. This does not confirm a Steam unlock.';
      if (row.status === 'unlocked') {
        entry.availability = 'completed'; entry.reason = row.kind === 'guide' ? 'Completed in your checklist.' : 'Already unlocked in the supplied Steam status.';
      } else if (row.appId && idFor(row.appId) !== expectedAppId) {
        entry.reason = 'This achievement belongs to a different game.';
      } else if (!evidence.valid) {
        entry.reason = evidence.reason;
      } else if (rule) {
        const targetChapters = Array.isArray(rule.chapters) ? rule.chapters.map(text).filter(Boolean) : [];
        const targetZones = Array.isArray(rule.zones) ? rule.zones.map(text).filter(Boolean) : [];
        const chapterMatch = Boolean(token(chapter)) && targetChapters.some(value => token(value) === token(chapter));
        const zoneMatch = Boolean(token(zone)) && targetZones.some(value => token(value) === token(zone));
        const hasMapping = targetChapters.length > 0 || targetZones.length > 0;
        const matched = zoneMatch || chapterMatch;
        if (!hasMapping) {
          entry.reason = 'The category is known, but this goal has no verified chapter or area mapping. Check the full requirements in its guide.';
        } else if (!chapter && !zone) {
          entry.reason = 'Choose your current chapter or area to compare it with this goal.';
        } else if (!matched) {
          entry.availability = 'later';
          entry.reason = 'This goal is mapped to ' + (targetChapters.length ? targetChapters : targetZones).join(', ') + '. Your current context does not match; replay access is not verified.';
        } else {
          const missing = (Array.isArray(rule.requires) ? rule.requires : []).filter(id => !completed.has(text(id).toLowerCase()));
          if (missing.length) {
            entry.availability = 'needs-check';
            entry.requirements = missing.map(id => 'Confirm prerequisite ' + id);
            entry.reason = 'This chapter matches, but prerequisite completion has not been confirmed: ' + missing.join(', ') + '.';
          } else {
            const constraints = [['difficulty','difficulty'],['mode','mode']];
            let mismatch = '', unknown = '';
            for (const [key,label] of constraints) {
              const allowed = Array.isArray(rule[key]) ? rule[key].filter(value => typeof value === 'string' && value.trim()) : [];
              if (!allowed.length) continue;
              entry.requirements.push(label[0].toUpperCase() + label.slice(1) + ': ' + allowed.join(' / '));
              const current = token(context[key]);
              if (!current || current === 'unknown') unknown = 'Confirm your ' + label + ': ' + allowed.join(' / ') + '.';
              else if (!allowed.some(value => token(value) === current)) mismatch = 'Requires ' + label + ' ' + allowed.join(' / ') + '; your selected ' + label + ' is ' + text(context[key]) + '.';
            }
            const checks = Array.isArray(rule.checks) ? rule.checks.map(text).filter(Boolean) : [];
            entry.requirements.push(...checks);
            if (mismatch) { entry.availability = 'later'; entry.reason = mismatch; }
            else if (unknown) { entry.availability = 'needs-check'; entry.reason = unknown; }
            else if (checks.length) { entry.availability = 'needs-check'; entry.reason = checks.join(' '); }
            else if (row.kind === 'guide') {
              entry.availability = 'needs-check'; entry.reason = 'This personal guide matches your chapter. Check its requirements in game; checklist progress is not a verified Steam status.';
            } else if (row.status !== 'locked') {
              entry.availability = 'needs-check'; entry.reason = 'This chapter matches, but your Steam unlock status is unknown. Check progress before attempting it again.';
            } else {
              entry.availability = 'available';
              entry.reason = entry.partial ? 'You can work toward this goal in the matching chapter. This step alone does not guarantee the unlock.' :
                'Matches your current chapter or area. You can pursue the listed action; the tracker cannot confirm every in-game condition.';
            }
          }
        }
      }
      result.push(entry);
    }
    const rank = {available:0,'needs-check':1,'context-needed':2,later:3,completed:4};
    return result.sort((a,b) => rank[a.availability]-rank[b.availability] ||
      Number(b.categoryIds.includes('missable'))-Number(a.categoryIds.includes('missable')) || a.name.localeCompare(b.name));
  }

  return Object.freeze({categories,categoryIds,staleAfterMs,normalize,classify,evaluate,chapters,gameRule,contextChapter,contextEvidence});
})();

if (typeof module === 'object' && module.exports) module.exports = OpportunityEngine;
