#Requires -Version 7
<#
.SYNOPSIS
    Bundles the x64 and arm64 packages of EdsDcf Studio into the file that is uploaded to Partner Center.

.EXAMPLE
    pwsh eng/bundle-msix.ps1 -Version 0.3.0

.DESCRIPTION
    Takes <OutputDirectory>/EdsDcfStudio-<Version>-win-x64.msix and ...-win-arm64.msix (from
    eng/package-msix.ps1) and writes <OutputDirectory>/EdsDcfStudio-<Version>.msixbundle. The
    bundle's own version is the package version both packages carry (eng/msix/msix.mjs).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$OutputDirectory = 'artifacts/release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'msix/tools.ps1')

$root = Split-Path -Parent $PSScriptRoot
$output = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $root $OutputDirectory }
$bundle = Join-Path $output "EdsDcfStudio-$Version.msixbundle"

$packageVersion = (& node (Join-Path $PSScriptRoot 'msix/msix.mjs') version $Version)
if ($LASTEXITCODE -ne 0 -or -not $packageVersion) { throw "Could not derive the package version from '$Version'." }

# makeappx bundles every package in the folder it is given, so it gets a folder of its own with
# exactly the two packages: nothing else that lies in the output directory ends up in the bundle.
$bundleInput = Join-Path $root "artifacts/stage/EdsDcfStudio-$Version-bundle"
if (Test-Path $bundleInput) { Remove-Item $bundleInput -Recurse -Force }
New-Item -ItemType Directory -Force -Path $bundleInput, $output | Out-Null
foreach ($rid in 'win-x64', 'win-arm64') {
    $package = Join-Path $output "EdsDcfStudio-$Version-$rid.msix"
    if (-not (Test-Path $package)) { throw "$package is missing; run eng/package-msix.ps1 for $rid first." }
    Copy-Item $package -Destination $bundleInput
}

$makeappx = Find-SdkTool 'makeappx.exe'
Write-Host "makeappx: $makeappx"
Invoke-Native $makeappx @('bundle', '/d', $bundleInput, '/p', $bundle, '/bv', $packageVersion, '/o')
if (-not (Test-Path $bundle)) { throw "makeappx reported success but wrote no $bundle." }

Write-Host "Wrote $bundle (bundle version $packageVersion)"
