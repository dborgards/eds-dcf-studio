// Prints the version semantic-release would publish from this commit, or nothing if there is
// no release pending. The release workflow's `verify` job uses it to build and package at that
// version *before* the job that holds the release token starts. (Whether the configuration
// itself is sound is checked separately, by eng/verify-release-config.mjs.)
//
// This is not a full `semantic-release --dry-run`. That loads the GitHub and git plugins, which
// check push permission and want a write token. The version is decided by the commit analyser
// alone, so that is the only plugin invoked. No token, no tag, no push.
//
// One check is not a plugin's, though: before any plugin runs, semantic-release itself runs
// `git push --dry-run` against the repository URL and aborts with EGITNOPERMISSION if that
// fails. The calling job deliberately has no credentials, so the URL given below is this
// checkout rather than GitHub: pushing HEAD to the branch it already is needs no network and
// changes nothing.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import semanticRelease from 'semantic-release';

const config = JSON.parse(readFileSync(new URL('../.releaserc.json', import.meta.url), 'utf8'));

const versionPlugins = (config.plugins ?? []).filter((entry) => {
  const name = Array.isArray(entry) ? entry[0] : entry;
  return name === '@semantic-release/commit-analyzer';
});

if (versionPlugins.length !== 1) {
  throw new Error('.releaserc.json must configure @semantic-release/commit-analyzer exactly once.');
}

const result = await semanticRelease(
  {
    dryRun: true,
    // GitHub Actions sets CI=true; without this the library demands a write token even though
    // nothing here publishes. The analyser only needs the git history.
    ci: false,
    repositoryUrl: fileURLToPath(new URL('..', import.meta.url)),
    branches: config.branches,
    tagFormat: config.tagFormat,
    plugins: versionPlugins,
  },
  // semantic-release logs to stdout by default. The workflow captures stdout as the version,
  // so the chatter has to go to stderr.
  { stdout: process.stderr, stderr: process.stderr },
);

process.stdout.write(result?.nextRelease?.version ?? '');
