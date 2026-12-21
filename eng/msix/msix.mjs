// The two rules of the Microsoft Store package that are code rather than markup: which package
// version an application version gets, and how the manifest template becomes a manifest.
//
// eng/package-msix.ps1 calls the command line below; eng/verify-msix.mjs imports the functions.
// Keeping them here, in one place, is what lets both the package and its tests agree.
//
//   node eng/msix/msix.mjs version 0.3.1-beta.2                       -> 1.3.1.0
//   node eng/msix/msix.mjs manifest 0.3.1 x64 path/to/AppxManifest.xml   (writes the file)

import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const architectures = ['x64', 'arm64'];

/**
 * The version a Store package gets for an application version.
 *
 * The Store accepts only `Major.Minor.Build.Revision` with a first part above 0 and a fourth part
 * of 0 (the Store reserves the fourth for itself). The application is in the 0.x range, so the
 * application's version cannot be used as it is. Rule: **package major = application major + 1**;
 * minor and patch are copied; the fourth part is 0; a pre-release label is dropped.
 *
 *   0.3.0 -> 1.3.0.0    0.3.1-beta.2 -> 1.3.1.0    1.0.0 -> 2.0.0.0
 *
 * The result increases whenever the application version does, which is all the Store asks of it.
 * To choose differently, change this function and the examples in docs/release-process.md and
 * docs/decisions/0013-store-package-version.md; the tests in eng/verify-msix.mjs follow.
 */
export function storePackageVersion(applicationVersion) {
  const match = /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/.exec(applicationVersion);
  if (!match) {
    throw new Error(`"${applicationVersion}" is not a semantic version (Major.Minor.Patch[-label][+build]).`);
  }
  const [major, minor, patch] = match.slice(1).map(Number);
  // Each part of a package version is a 16-bit number.
  if ([major + 1, minor, patch].some((part) => part > 65535)) {
    throw new Error(`"${applicationVersion}" does not fit into a package version (each part is at most 65535).`);
  }
  return `${major + 1}.${minor}.${patch}.0`;
}

/** The manifest template with the package version and the processor architecture filled in. */
export function renderManifest(template, applicationVersion, architecture) {
  if (!architectures.includes(architecture)) {
    throw new Error(`Unknown processor architecture "${architecture}" (expected ${architectures.join(' or ')}).`);
  }
  const rendered = template
    .replaceAll('{{PackageVersion}}', storePackageVersion(applicationVersion))
    .replaceAll('{{ProcessorArchitecture}}', architecture);
  const left = rendered.match(/\{\{[^}]*\}\}/g);
  if (left) {
    throw new Error(`The manifest template has placeholders this script does not know: ${left.join(', ')}`);
  }
  return rendered;
}

export const templatePath = fileURLToPath(new URL('./AppxManifest.xml', import.meta.url));

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const [command, ...args] = process.argv.slice(2);
  try {
    if (command === 'version' && args.length === 1) {
      process.stdout.write(storePackageVersion(args[0]) + '\n');
    } else if (command === 'manifest' && args.length === 3) {
      const [version, architecture, output] = args;
      // The file is written as UTF-8 without a byte-order mark, which makeappx reads.
      writeFileSync(output, renderManifest(readFileSync(templatePath, 'utf8'), version, architecture), 'utf8');
    } else {
      console.error('usage: msix.mjs version <semver> | msix.mjs manifest <semver> <x64|arm64> <output file>');
      process.exit(2);
    }
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}
