'use strict';

// No npm install is required. Each suite runs in its own process and receives a web root.
const fs = require('node:fs');
const path = require('node:path');
const {spawnSync} = require('node:child_process');

const repository = path.resolve(__dirname, '..');
const roots = process.argv.length > 2
  ? process.argv.slice(2).map(root => path.resolve(root))
  : [path.join(repository, 'docs'), path.join(repository, 'companion-src/assets/tracker')];
const suites = fs.readdirSync(__dirname)
  .filter(name => name.endsWith('.cjs') && name !== path.basename(__filename))
  .sort();
const failures = [];
let passed = 0;

for (const root of roots) {
  const label = path.relative(repository, root) || '.';
  if (!fs.existsSync(path.join(root, 'index.html'))) {
    failures.push(label + ': missing browser bundle');
    console.error('FAIL ' + label + ': index.html is missing');
    continue;
  }
  for (const suite of suites) {
    console.log('\n' + label + ' — ' + suite);
    const result = spawnSync(process.execPath, [path.join(__dirname, suite), root], {
      cwd: repository,
      stdio: 'inherit'
    });
    if (result.error || result.status !== 0) {
      failures.push(label + ': ' + suite);
      if (result.error) console.error(result.error.message);
    } else {
      passed++;
    }
  }
}

console.log('\n' + passed + ' browser suite runs passed; ' + failures.length + ' failed.');
if (failures.length) {
  for (const failure of failures) console.error('FAIL ' + failure);
  process.exitCode = 1;
}
