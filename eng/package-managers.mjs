// Writes the WinGet manifests and the source of the Chocolatey package for a published release.
//
//   node eng/package-managers.mjs <version> <release.json> <SHA256SUMS.txt> <output directory>
//
// release.json is GitHub's answer for the release (its date), SHA256SUMS.txt the file attached to it.
// The templates are in eng/winget and eng/chocolatey. docs/release-process.md, "WinGet and Chocolatey",
// says how the result is submitted.
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const [version, releaseFile, sumsFile, output] = process.argv.slice(2);
if (!output) {
  throw new Error("usage: package-managers.mjs <version> <release.json> <SHA256SUMS.txt> <output directory>");
}
if (!/^\d+\.\d+\.\d+([-+].*)?$/.test(version)) {
  throw new Error(`"${version}" is not a released version such as 1.5.0.`);
}

const release = JSON.parse(readFileSync(releaseFile, "utf8"));
if (release.tag_name !== `v${version}` || release.draft || release.prerelease) {
  throw new Error(`The release file does not describe the published release v${version}.`);
}

const sums = readFileSync(sumsFile, "utf8");
const checksum = (file) => {
  const name = `EdsDcfStudio-${version}-${file}`;
  const line = sums.split(/\r?\n/).find((l) => l.endsWith(` ${name}`) || l.endsWith(`*${name}`));
  const hash = line?.split(" ")[0] ?? "";
  if (!/^[0-9a-f]{64}$/.test(hash)) {
    throw new Error(`SHA256SUMS.txt has no checksum for ${name}.`);
  }
  return hash.toUpperCase();
};

const values = {
  version,
  date: release.published_at.slice(0, 10),
  "sha256-x64": checksum("win-x64.zip"),
  "sha256-arm64": checksum("win-arm64.zip"),
};

// Releases up to 1.5.0 have no installer, so there is nothing for WinGet in them.
const hasInstaller = sums.includes("-setup.exe");
if (hasInstaller) {
  values["sha256-setup-x64"] = checksum("win-x64-setup.exe");
  values["sha256-setup-arm64"] = checksum("win-arm64-setup.exe");
}

const fill = (from, to) => {
  mkdirSync(to, { recursive: true });
  for (const entry of readdirSync(from, { withFileTypes: true })) {
    const source = join(from, entry.name);
    const target = join(to, entry.name);
    if (entry.isDirectory()) {
      fill(source, target);
      continue;
    }
    const text = readFileSync(source, "utf8").replace(/\{\{([^}]+)\}\}/g, (_, key) => {
      if (!(key in values)) {
        throw new Error(`${source} asks for the unknown value ${key}.`);
      }
      return values[key];
    });
    writeFileSync(target, text);
  }
};

const eng = dirname(fileURLToPath(import.meta.url));
if (hasInstaller) {
  // The folder structure of microsoft/winget-pkgs, so that it can be copied into a fork as it is.
  fill(join(eng, "winget"), join(output, "winget", "manifests", "d", "dborgards", "EdsDcfStudio", version));
} else {
  console.log(`Release ${version} has no installer: only the Chocolatey package is written.`);
}
fill(join(eng, "chocolatey"), join(output, "chocolatey"));
