#!/usr/bin/env bash
# Writes the CycloneDX SBOM of the application to artifacts/release/EdsDcfStudio-<version>.cdx.json.
#
#   dotnet tool restore
#   eng/generate-sbom.sh <version>
#
# One SBOM for all platforms: it lists the NuGet packages the application is built from, and
# that set is the same for every runtime identifier.
set -euo pipefail

version="${1:?usage: generate-sbom.sh <version>}"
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
