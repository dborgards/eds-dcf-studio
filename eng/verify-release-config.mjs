// Checks that .releaserc.json still does what docs/release-process.md says it does.
//
// It loads every configured plugin and runs the commit analyser, with the repository's own rules,
// over a handful of sample commit messages. A typo in a rule, a renamed dependabot group or a
// plugin missing from package.json fails here — on the pull request that caused it — instead of
// on the day of a release. No git history and no token are needed.
//
//   npm ci --ignore-scripts
//   node eng/verify-release-config.mjs

import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { analyzeCommits } from '@semantic-release/commit-analyzer';

const config = JSON.parse(readFileSync(new URL('../.releaserc.json', import.meta.url), 'utf8'));
const failures = [];
const check = (condition, message) => {
  if (!condition) failures.push(message);
};

check(JSON.stringify(config.branches) === '["main"]', 'branches must be ["main"]: releases are cut from main only.');
check(config.tagFormat === 'v${version}', 'tagFormat must be v${version}: GitVersion and the release workflow read these tags.');

// The semantic-release command refuses to start on a Node.js older than its package asks for; the
// scripts here use its API, which does not look. So look here, where CI and the release workflow's
// first job run: a release tooling update that needs a newer Node.js fails on its pull request.
const requireFromRelease = createRequire(import.meta.resolve('semantic-release'));
const nodeRange = requireFromRelease('semantic-release/package.json').engines?.node;
check(
  !nodeRange || requireFromRelease('semver').satisfies(process.versions.node, nodeRange),
  `semantic-release needs Node.js ${nodeRange}, this is ${process.versions.node}. Raise node-version in .github/workflows/.`,
);

const plugins = (config.plugins ?? []).map((entry) => (Array.isArray(entry) ? entry : [entry, {}]));
for (const [name] of plugins) {
  try {
    await import(name);
  } catch (error) {
    failures.push(`Plugin ${name} cannot be loaded (${error.code ?? error.message}). Is it in package.json?`);
  }
}

const analyzer = plugins.find(([name]) => name === '@semantic-release/commit-analyzer');
check(analyzer, '@semantic-release/commit-analyzer is not configured.');

// A breaking change raises the major version, whatever the commit's type; the first release is
// 1.0.0 (docs/release-process.md, docs/decisions/0013-store-package-version.md).
const expectations = [
  ['feat(editor): undo and redo', 'minor'],
  ['fix(app): keep the selection when the language changes', 'patch'],
  ['perf(core): open large files faster', 'patch'],
  ['feat(core)!: store settings per workspace\n\nBREAKING CHANGE: settings moved.', 'major'],
  ['build!: drop the 32-bit Windows archive\n\nBREAKING CHANGE: win-x86 is no longer published.', 'major'],
  ['docs: describe the release process', null],
  ['refactor(presentation): split the main view model', null],
  ['test: cover the new device page', null],
  ['ci(deps): Bump actions/checkout from 7.0.1 to 7.0.2', null],
  ['chore(deps): Bump the release-tooling group with 2 updates', null],
  ['build(deps): Bump Avalonia from 12.2.2 to 12.2.3', 'patch'],
  ['build(deps): Bump the avalonia group with 4 updates', 'patch'],
  ['build(deps): Bump the test-tooling group with 3 updates', null],
  ['build(deps): Bump the test-tooling-security group with 1 update', null],
  ['build(deps): Bump the repo-tooling group with 1 update', null],
];

if (analyzer) {
  const quiet = { log() {}, error() {}, warn() {}, success() {} };
  for (const [message, expected] of expectations) {
    const actual = await analyzeCommits(analyzer[1], {
      commits: [{ hash: '0000000', message }],
      logger: quiet,
      cwd: process.cwd(),
    });
    const subject = message.split('\n')[0];
    check(
      (actual ?? null) === expected,
      `"${subject}" should release ${expected ?? 'nothing'}, but the rules release ${actual ?? 'nothing'}.`,
    );
  }
}

if (failures.length > 0) {
  console.error('Release configuration problems:\n' + failures.map((f) => `  - ${f}`).join('\n'));
  process.exit(1);
}

console.log(`Release configuration OK: ${plugins.length} plugins load, ${expectations.length} sample commits release as documented.`);
