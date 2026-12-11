'use strict';

// Catch stale generated catalogs and shared-code drift between the two shipped dashboards.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {createHash} = require('node:crypto');

const repository = path.resolve(__dirname, '..');
const source = path.join(repository, 'companion-src');
const assets = path.join(source, 'assets');
const tracker = path.join(assets, 'tracker');
const hosted = path.join(repository, 'docs');
const root = path.resolve(process.argv[2] || tracker);
const sharedScripts = [
  'actions.js', 'app.js', 'icons.js', 'route-library.js', 'seed.js',
  'steam-catalog.js', 'timer.js', 'validation.js', 'opportunities.js', 'tracker-ui.js', 'tracker.css',
  'speedrun-ui.js','challenge-ui.js','workbench.css','speedrun-com.js','challenge-engine.js'
];

function sameFile(expected, actual) {
  assert.ok(fs.existsSync(actual), 'Missing generated file: ' + actual);
  const hash = file => createHash('sha256').update(fs.readFileSync(file)).digest('hex');
  assert.equal(hash(actual), hash(expected), 'Stale or divergent file: ' + actual);
}

function compareDirectory(expected, actual) {
  for (const entry of fs.readdirSync(expected, {withFileTypes: true})) {
    if (entry.isDirectory()) {
      compareDirectory(path.join(expected, entry.name), path.join(actual, entry.name));
    } else if (entry.isFile()) {
      sameFile(path.join(expected, entry.name), path.join(actual, entry.name));
    }
  }
}

if (fs.existsSync(tracker) && fs.existsSync(hosted)) {
  for (const file of sharedScripts) sameFile(path.join(tracker, file), path.join(hosted, file));
  console.log('PASS shared browser scripts match across the hosted and installed dashboards');
}

const html = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
for (const match of html.matchAll(/<(?:script|link)\b[^>]*\b(?:src|href)=["']([^"']+)["']/gi)) {
  const reference = match[1];
  if (/^(?:https?:|data:|\/\/|#)/i.test(reference)) continue;
  const relative = reference.split(/[?#]/)[0];
  assert.ok(fs.existsSync(path.resolve(root, relative)), 'Missing entry-point asset: ' + reference);
}
console.log('PASS dashboard entry-point scripts, styles and icon are present');

const manifest = JSON.parse(fs.readFileSync(path.join(root, 'route-index.json'), 'utf8'));
const canonicalPacks = fs.readdirSync(path.join(source, 'routes')).filter(name => name.endsWith('.json')).sort();
assert.deepEqual(manifest.packs.map(pack => pack.file).sort(), canonicalPacks, 'Rebuild the browser route index after changing route packs');
for (const file of canonicalPacks) sameFile(path.join(source, 'routes', file), path.join(root, 'route-packs', file));
sameFile(path.join(assets, 'route-directory.json'), path.join(root, 'route-directory.json'));
sameFile(path.join(assets, 'opportunity-rules.json'), path.join(root, 'opportunity-rules.json'));
sameFile(path.join(assets,'challenge-presets.json'),path.join(root,'challenge-presets.json'));

// The installed loopback server maps catalogs and app names to assets/. Hosted copies are physical files.
if (root !== tracker) {
  compareDirectory(path.join(assets, 'steam-catalog'), path.join(root, 'steam-catalog'));
  compareDirectory(path.join(assets, 'goal-catalog'), path.join(root, 'goal-catalog'));
  sameFile(path.join(assets, 'app-names.json'), path.join(root, 'app-names.json'));
}
console.log('PASS generated route packs and public catalogs match their canonical sources');
