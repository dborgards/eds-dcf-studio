// Makes the SBOM say what the released executables hold.
//
//   node eng/complete-sbom.mjs <sbom.cdx.json> <publish-lists> <rid>...
//
// The CycloneDX tool reads the project, not the published application. It therefore misses the
// .NET runtime that every self-contained executable carries, and lists packages no platform ships
// (build tools, native libraries for WebAssembly). This script corrects both from the dependency
// lists that eng/package-release.sh keeps of each publish, in <publish-lists>/<rid>/:
//
//   - adds the runtime pack of each platform, with licence and hash;
//   - removes packages that are in none of the platforms;
//   - names the platforms of every component, as `eds-dcf-studio:platform` properties.
//
// It fails if a list is missing, a platform has no runtime, or a published package is not in the
// SBOM: an SBOM that does not match the executables must not be released.

import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [sbomPath, listsDir, ...rids] = process.argv.slice(2);
if (rids.length === 0) {
  console.error('usage: complete-sbom.mjs <sbom.cdx.json> <publish-lists> <rid>...');
  process.exit(2);
}

const runtimePackPrefix = 'runtimepack.';
const keyOf = (name, version) => `${name}/${version}`.toLowerCase();

/** The shipped packages and runtime packs of one platform, from the publish's deps.json. */
function readPublishList(rid) {
  const dir = join(listsDir, rid);
  const deps = JSON.parse(readFileSync(join(dir, 'EdsDcfStudio.deps.json'), 'utf8'));
  if (!deps.runtimeTarget.name.endsWith(`/${rid}`)) {
    throw new Error(`${dir} holds the list of ${deps.runtimeTarget.name}, not of ${rid}.`);
  }

  const packages = [];
  const runtimes = [];
  for (const [id, { type }] of Object.entries(deps.libraries)) {
    const [name, version] = id.split('/');
    if (type === 'package') packages.push({ name, version });
    if (type === 'runtimepack') runtimes.push({ name: name.slice(runtimePackPrefix.length), version });
  }

  if (!runtimes.some(({ name }) => name === `Microsoft.NETCore.App.Runtime.${rid}`)) {
    throw new Error(`The publish for ${rid} names no .NET runtime. Is it still self-contained?`);
  }

  for (const runtime of runtimes) {
    const file = `${runtime.name}.${runtime.version}.nupkg.sha512`.toLowerCase();
    if (!readdirSync(dir).includes(file)) throw new Error(`${join(dir, file)} is missing.`);
    runtime.sha512 = Buffer.from(readFileSync(join(dir, file), 'utf8').trim(), 'base64').toString('hex').toUpperCase();
  }

  return { packages, runtimes };
}

const runtimeComponent = ({ name, version, sha512 }) => ({
  type: 'framework',
  'bom-ref': `pkg:nuget/${name}@${version}`,
  authors: [{ name: 'Microsoft' }],
  name,
  version,
  description: 'The .NET runtime inside the self-contained application.',
  scope: 'required',
  hashes: [{ alg: 'SHA-512', content: sha512 }],
  licenses: [{ license: { id: 'MIT' } }],
  copyright: '© Microsoft Corporation. All rights reserved.',
  purl: `pkg:nuget/${name}@${version}`,
  externalReferences: [{ url: 'https://github.com/dotnet/dotnet', type: 'vcs' }],
});

const sbom = JSON.parse(readFileSync(sbomPath, 'utf8'));
const components = new Map(sbom.components.map((c) => [keyOf(c.name, c.version), c]));
const platforms = new Map(); // component key -> the platforms that ship it
const runtimeRefs = [];

for (const rid of rids) {
  const { packages, runtimes } = readPublishList(rid);
  for (const runtime of runtimes) {
    const component = runtimeComponent(runtime);
    components.set(keyOf(runtime.name, runtime.version), component);
    runtimeRefs.push(component['bom-ref']);
  }
  for (const { name, version } of [...runtimes, ...packages]) {
    const key = keyOf(name, version);
    if (!components.has(key)) throw new Error(`${name} ${version} is published for ${rid} but missing in the SBOM.`);
    platforms.set(key, [...(platforms.get(key) ?? []), rid]);
  }
}

const dropped = [...components].filter(([key]) => !platforms.has(key)).map(([, c]) => c);
sbom.components = [...components]
  .filter(([key]) => platforms.has(key))
  .map(([key, component]) => ({
    ...component,
    properties: [
      ...(component.properties ?? []),
      ...platforms.get(key).map((rid) => ({ name: 'eds-dcf-studio:platform', value: rid })),
    ],
  }))
  .sort((a, b) => (a['bom-ref'] < b['bom-ref'] ? -1 : 1));

const droppedRefs = new Set(dropped.map((c) => c['bom-ref']));
const application = sbom.metadata.component['bom-ref'];
sbom.dependencies = [
  ...sbom.dependencies
    .filter(({ ref }) => !droppedRefs.has(ref))
    .map(({ ref, dependsOn }) => {
      const kept = (dependsOn ?? []).filter((d) => !droppedRefs.has(d));
      if (ref === application) kept.push(...runtimeRefs);
      return kept.length > 0 ? { ref, dependsOn: kept } : { ref };
    }),
  ...runtimeRefs.map((ref) => ({ ref })),
];

writeFileSync(sbomPath, `${JSON.stringify(sbom, null, 2)}\n`);
console.log(`SBOM: ${sbom.components.length} components for ${rids.join(', ')}.`);
console.log(`  Runtimes: ${runtimeRefs.join(', ')}`);
if (dropped.length > 0) console.log(`  Left out, shipped on no platform: ${dropped.map((c) => c.name).join(', ')}`);
