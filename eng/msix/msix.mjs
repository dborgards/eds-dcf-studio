// The two rules of the Microsoft Store package that are code rather than markup: which package
// version an application version gets, and how the manifest template becomes a manifest.
//
// eng/package-msix.ps1 calls the command line below; eng/verify-msix.mjs imports the functions.
// Keeping them here, in one place, is what lets both the package and its tests agree.
//
//   node eng/msix/msix.mjs version 1.3.1-beta.2                       -> 1.3.1.0
//   node eng/msix/msix.mjs manifest 1.3.1 x64 path/to/AppxManifest.xml   (writes the file)

import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const architectures = ['x64', 'arm64'];

/**
 * The version a Store package gets for an application version.
 *
 * The Store accepts only `Major.Minor.Build.Revision` with a first part above 0 and a fourth part
 * of 0 (the Store reserves the fourth for itself). The application's releases start at 1.0.0 for
 * that reason, so the rule is: **the application's version with a fourth part of 0**; a
 * pre-release label is dropped. A version below 1.0.0 has no package version and is rejected.
 *
 *   1.0.0 -> 1.0.0.0    1.3.1-beta.2 -> 1.3.1.0    0.3.0 -> error
 *
 * The reasoning is in docs/decisions/0013-store-package-version.md; the tests are in
 * eng/verify-msix.mjs.
 */
export function storePackageVersion(applicationVersion) {
  const match = /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/.exec(applicationVersion);
  if (!match) {
    throw new Error(`"${applicationVersion}" is not a semantic version (Major.Minor.Patch[-label][+build]).`);
  }
  const [major, minor, patch] = match.slice(1).map(Number);
  if (major === 0) {
    throw new Error(`"${applicationVersion}" cannot be packaged for the Store: a package version must not start with 0.`);
  }
  // Each part of a package version is a 16-bit number.
  if ([major, minor, patch].some((part) => part > 65535)) {
    throw new Error(`"${applicationVersion}" does not fit into a package version (each part is at most 65535).`);
  }
  return `${major}.${minor}.${patch}.0`;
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
