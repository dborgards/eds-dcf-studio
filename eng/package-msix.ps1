#Requires -Version 7
<#
.SYNOPSIS
    Builds the Microsoft Store package (MSIX) of EdsDcf Studio for one Windows architecture.

.EXAMPLE
    pwsh eng/package-msix.ps1 -Version 1.3.0 -Rid win-x64

.DESCRIPTION
    Output: <OutputDirectory>/EdsDcfStudio-<Version>-<Rid>.msix. The file name carries the
    application's version; the manifest inside carries the Store's package version, which
    eng/msix/msix.mjs derives from it (1.3.0 -> 1.3.0.0, docs/release-process.md).

    The package is unsigned on purpose: the Store signs what is uploaded. Nobody can install it
    from the file. Use eng/bundle-msix.ps1 afterwards to bundle both architectures for upload.

    Runs on Windows (needs makeappx.exe and makepri.exe from the Windows SDK, and Node for the
    version rule). With -StageOnly it stops before the SDK tools, which is how the script is
    exercised on other systems.

    Self-contained, not single-file: inside a package the files are installed once and need no
    extraction at start, and a loose runtime starts faster.
#>
[CmdletBinding()]
param(
    # The application version, e.g. 1.3.0 or 1.3.1-ci.7. Not below 1.0.0: a package version cannot start with 0.
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Rid,
    [string]$OutputDirectory = 'artifacts/release',
    # Prepare the package folder and stop; do not look for the SDK tools.
    [switch]$StageOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'msix/tools.ps1')

$root = Split-Path -Parent $PSScriptRoot
$architecture = $Rid -replace '^win-', ''
$name = "EdsDcfStudio-$Version-$Rid"
$publishDirectory = Join-Path $root "artifacts/publish/msix-$Rid"
$stage = Join-Path $root "artifacts/stage/$name-msix"
$priWork = Join-Path $root "artifacts/stage/$name-pri"
$output = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $root $OutputDirectory }
$package = Join-Path $output "$name.msix"

# The version rule is in one place (eng/msix/msix.mjs); a version it rejects fails the script here, first.
$packageVersion = (& node (Join-Path $PSScriptRoot 'msix/msix.mjs') version $Version)
if ($LASTEXITCODE -ne 0 -or -not $packageVersion) { throw "Could not derive the package version from '$Version'." }
Write-Host "Application version $Version -> package version $packageVersion ($architecture)"

foreach ($directory in $publishDirectory, $stage, $priWork) {
    if (Test-Path $directory) { Remove-Item $directory -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $output, $stage, $priWork | Out-Null

Invoke-Native 'dotnet' @(
    'publish', (Join-Path $root 'src/EdsDcfStudio.App/EdsDcfStudio.App.csproj'),
    '--configuration', 'Release',
    '--runtime', $Rid,
    '--self-contained', 'true',
    '-p:PublishSingleFile=false',
    '-p:PublishReadyToRun=true',
    '-p:DebugType=none',
    "-p:Version=$Version",
    '--output', $publishDirectory)

# Everything the publish produced is the application, except debug symbols of dependencies.
Copy-Item -Path (Join-Path $publishDirectory '*') -Destination $stage -Recurse -Force
Get-ChildItem -Path $stage -Recurse -File -Filter '*.pdb' | Remove-Item -Force
if (-not (Test-Path (Join-Path $stage 'EdsDcfStudio.exe'))) {
    throw "The publish output has no EdsDcfStudio.exe; the manifest's Executable would point nowhere."
}
if (@(Get-ChildItem (Join-Path $stage 'Manual') -Filter '*.pdf').Count -ne 2) {
    throw "The publish output lacks the two PDFs of the user manual."
}
if (-not (Test-Path (Join-Path $stage 'Licenses/SkiaSharp.NativeAssets.Win32'))) {
    throw "The publish output lacks the license texts of the packages."
}
if (Test-Path (Join-Path $stage 'Assets')) {
    throw "The publish output already has an 'Assets' folder; it would collide with the package's logos."
}

Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $stage
Copy-Item (Join-Path $PSScriptRoot 'msix/Assets') -Destination (Join-Path $stage 'Assets') -Recurse

$manifest = Join-Path $stage 'AppxManifest.xml'
Invoke-Native 'node' @((Join-Path $PSScriptRoot 'msix/msix.mjs'), 'manifest', $Version, $architecture, $manifest)
# Fails here, with a line number, if the generated manifest is not XML at all.
$null = [xml](Get-Content -Raw $manifest)

if ($StageOnly) {
    Write-Host "Staged (no package built): $stage"
    return
}

$makeappx = Find-SdkTool 'makeappx.exe'
$makepri = Find-SdkTool 'makepri.exe'
Write-Host "makeappx: $makeappx"
Write-Host "makepri:  $makepri"

# Logos exist in several scales and sizes (Square44x44Logo.scale-200.png, ...targetsize-32_altform-unplated.png).
# The manifest names only the plain file; Windows picks the variant through resources.pri.
# The index is built from a folder holding nothing but the logos and the manifest: indexing the
# whole publish output (thousands of runtime files) would only make the .pri large and slow.
Copy-Item (Join-Path $PSScriptRoot 'msix/Assets') -Destination (Join-Path $priWork 'Assets') -Recurse
Copy-Item $manifest -Destination $priWork
$priConfig = Join-Path $priWork 'priconfig.xml'
$priOutput = Join-Path $priWork 'resources.pri'
Invoke-Native $makepri @('createconfig', '/cf', $priConfig, '/dq', 'en-US', '/pv', '10.0.0', '/o')
# The generated configuration splits the scales and languages into resource packs
# (resources.scale-200.pri, ...), which only a bundle of resource packages can use. Without the
# <packaging> section every variant is indexed in the one resources.pri that ships.
$priXml = [xml](Get-Content -Raw $priConfig)
foreach ($packaging in @($priXml.SelectNodes('//packaging'))) { $null = $packaging.ParentNode.RemoveChild($packaging) }
$priXml.Save($priConfig)
Invoke-Native $makepri @('new', '/pr', $priWork, '/cf', $priConfig, '/mn', (Join-Path $priWork 'AppxManifest.xml'), '/of', $priOutput, '/o')
if (-not (Test-Path $priOutput)) { throw 'makepri reported success but wrote no resources.pri.' }
Copy-Item $priOutput -Destination $stage

Invoke-Native $makeappx @('pack', '/d', $stage, '/p', $package, '/o')
if (-not (Test-Path $package)) { throw "makeappx reported success but wrote no $package." }

Write-Host "Wrote $package"
