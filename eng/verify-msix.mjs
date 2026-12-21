// Checks the rules of the Microsoft Store package that need no Windows: the version mapping, the
// manifest template's placeholders, and that every image of the package has the pixel size its
// name promises. The manifest's structure is checked by StorePackageManifestTests in the
// application's test project. No dependencies; Node is enough.
//
//   node eng/verify-msix.mjs

import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { renderManifest, storePackageVersion, templatePath } from './msix/msix.mjs';

const failures = [];
const check = (condition, message) => {
  if (!condition) failures.push(message);
};

// The application's version with a fourth part of 0; pre-release label dropped.
const versions = [
  ['1.0.0', '1.0.0.0'],
  ['1.3.0', '1.3.0.0'],
  ['1.3.1-beta.2', '1.3.1.0'],
  ['1.3.1-ci.7', '1.3.1.0'],
  ['1.4.1-feat-undo.1+3', '1.4.1.0'],
  ['1.0.0-unversioned.12', '1.0.0.0'],
  ['2.0.0', '2.0.0.0'],
  ['12.34.56', '12.34.56.0'],
];
for (const [application, expected] of versions) {
  check(storePackageVersion(application) === expected, `${application} should map to ${expected}, not ${storePackageVersion(application)}.`);
}
for (const bad of ['', '1', '1.2', '1.2.3.4', 'v1.2.3', '01.2.3', '1.2.3-', '65536.0.0', '1.65536.0', '0.3.0', '0.0.0', '0.0.0-unversioned.12']) {
  let threw = false;
  try {
    storePackageVersion(bad);
  } catch {
    threw = true;
  }
  check(threw, `"${bad}" should be rejected as an application version.`);
}
// What the Store demands of a package version, for every mapping above.
for (const [, mapped] of versions) {
  const parts = mapped.split('.').map(Number);
  check(parts.length === 4 && parts[0] > 0 && parts[3] === 0, `${mapped} must have four parts, a first part above 0 and a fourth part of 0.`);
}

const template = readFileSync(templatePath, 'utf8');
for (const architecture of ['x64', 'arm64']) {
  const manifest = renderManifest(template, '1.3.1-beta.2', architecture);
  check(manifest.includes('Version="1.3.1.0"'), `The ${architecture} manifest has no Version="1.3.1.0".`);
  check(manifest.includes(`ProcessorArchitecture="${architecture}"`), `The ${architecture} manifest has the wrong ProcessorArchitecture.`);
  check(!manifest.includes('{{'), `The ${architecture} manifest still has a placeholder.`);
}
let rejected = false;
try {
  renderManifest(template, '1.3.0', 'x86');
} catch {
  rejected = true;
}
check(rejected, 'An unknown processor architecture should be rejected.');

// Image sizes: Name.png is the base size, Name.scale-N is base * N / 100, Name.targetsize-N is N square.
const base = { StoreLogo: 50, Square150x150Logo: 150, Square44x44Logo: 44 };
const assets = new URL('./msix/Assets/', import.meta.url);
const files = readdirSync(assets).filter((file) => file.endsWith('.png'));
const expectedNames = new Set();
for (const [logo, size] of Object.entries(base)) {
  expectedNames.add(`${logo}.png`);
  for (const scale of [100, 125, 150, 200, 400]) expectedNames.add(`${logo}.scale-${scale}.png`);
}
for (const size of [16, 24, 32, 48, 256]) expectedNames.add(`Square44x44Logo.targetsize-${size}_altform-unplated.png`);
check(
  [...expectedNames].sort().join() === [...files].sort().join(),
  `eng/msix/Assets does not hold exactly the expected images (run eng/generate-app-icon.py). Missing: ${[...expectedNames].filter((n) => !files.includes(n))}; unexpected: ${files.filter((f) => !expectedNames.has(f))}.`,
);
for (const file of files) {
  const data = readFileSync(new URL(file, assets));
  const isPng = data.subarray(1, 4).toString('latin1') === 'PNG' && data.subarray(12, 16).toString('latin1') === 'IHDR';
  if (!isPng) {
    failures.push(`${file} is not a PNG.`);
    continue;
  }
  const [width, height, , colourType] = [data.readUInt32BE(16), data.readUInt32BE(20), data[24], data[25]];
  const logo = file.split('.')[0];
  const scale = /\.scale-(\d+)\./.exec(file)?.[1];
  const target = /\.targetsize-(\d+)_/.exec(file)?.[1];
  const expected = target ? Number(target) : Math.round((base[logo] * Number(scale ?? 100)) / 100);
  check(width === expected && height === expected, `${file} is ${width}x${height}, expected ${expected}x${expected}.`);
  check(colourType === 6, `${file} has no alpha channel (PNG colour type ${colourType}).`);
}

if (failures.length > 0) {
  console.error('Store package problems:\n' + failures.map((f) => `  - ${f}`).join('\n'));
  process.exit(1);
}
console.log(`Store package OK: ${versions.length} version mappings, ${files.length} images, 2 manifests render.`);
