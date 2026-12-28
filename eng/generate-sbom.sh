#!/usr/bin/env bash
# Writes the CycloneDX SBOM of the application to artifacts/release/EdsDcfStudio-<version>.cdx.json.
#
#   dotnet tool restore
#   eng/generate-sbom.sh <version> <rid>...      e.g.  eng/generate-sbom.sh 1.0.0 win-x64 linux-x64
#
# One SBOM for all platforms: the NuGet packages and the .NET runtimes inside the executables, each
# with the platforms that ship it. Run eng/package-release.sh for every <rid> first; it leaves the
# list of what it published in artifacts/sbom/<rid>/.
set -euo pipefail

version="${1:?usage: generate-sbom.sh <version> <rid>...}"
shift
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

mkdir -p "$root/artifacts/release"

dotnet CycloneDX "$root/src/EdsDcfStudio.App/EdsDcfStudio.App.csproj" \
  --recursive \
  --output "$root/artifacts/release" \
  --filename "EdsDcfStudio-$version.cdx.json" \
  --output-format Json \
  --spec-version 1.6 \
  --set-name EdsDcfStudio \
  --set-version "$version"

node "$root/eng/complete-sbom.mjs" "$root/artifacts/release/EdsDcfStudio-$version.cdx.json" "$root/artifacts/sbom" "$@"
