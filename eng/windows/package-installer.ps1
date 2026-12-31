# Makes the Windows installer from the zip archive of the same version and architecture, so that both hold
# the same files.
#
#   eng/windows/package-installer.ps1 -Version 1.6.0 -Rid win-x64 [-Directory artifacts/release]
#
# Reads <Directory>/EdsDcfStudio-<Version>-<Rid>.zip, writes EdsDcfStudio-<Version>-<Rid>-setup.exe beside it.
# Needs Inno Setup 6, which GitHub's windows-latest image has. The installer is not signed.
param(
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [ValidateSet('win-x64', 'win-arm64')] [string] $Rid,
  [string] $Directory = 'artifacts/release'
)
$ErrorActionPreference = 'Stop'

$name = "EdsDcfStudio-$Version-$Rid"
$release = (Resolve-Path $Directory).Path
$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path $compiler)) { throw "Inno Setup 6 is not installed ('$compiler')." }

$stage = Join-Path ([IO.Path]::GetTempPath()) "installer-$([Guid]::NewGuid())"
Expand-Archive (Join-Path $release "$name.zip") $stage
$source = Join-Path $stage $name
foreach ($needed in 'EdsDcfStudio.exe', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'Licenses', 'Manual') {
  if (-not (Test-Path (Join-Path $source $needed))) { throw "The archive has no $needed." }
}

$architecture = if ($Rid -eq 'win-arm64') { 'arm64' } else { 'x64compatible' }
$numeric = [regex]::Match($Version, '^\d+(\.\d+){0,3}').Value
& $compiler /Qp "/DAppVersion=$Version" "/DNumericVersion=$numeric" "/DArchitecture=$architecture" `
  "/DSource=$source" "/DOutput=$release" "/DOutputName=$name-setup" (Join-Path $PSScriptRoot 'installer.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup ended with exit code $LASTEXITCODE." }
Remove-Item $stage -Recurse -Force
Get-Item (Join-Path $release "$name-setup.exe")
