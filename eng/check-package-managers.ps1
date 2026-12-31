# Installs, starts, upgrades and removes EdsDcf Studio with Chocolatey, and with WinGet where the release has an
# installer, from what eng/package-managers.mjs wrote. Changes the machine it runs on: meant for a CI agent.
#
#   eng/check-package-managers.ps1 -New <directory> [-Old <directory of an earlier version>]
param(
  [Parameter(Mandatory)] [string] $New,
  [string] $Old
)
$ErrorActionPreference = 'Stop'

function Invoke-Tool([string] $tool, [string[]] $arguments, [int[]] $accepted = @(0)) {
  Write-Host "> $tool $arguments"
  & $tool @arguments | Out-Host
  if ($LASTEXITCODE -notin $accepted) { throw "$tool $($arguments[0]) ended with exit code $LASTEXITCODE." }
}

# What a new terminal would have.
function Update-Path {
  $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
}

function Get-Studio { Get-Process EdsDcfStudio -ErrorAction SilentlyContinue }

# Starts the application, by default with the command a terminal finds, and expects a window. Returns the path
# of the running application.
function Test-Start([string] $version, [string] $path) {
  if (-not $path) {
    Update-Path
    $path = (Get-Command EdsDcfStudio.exe -ErrorAction Stop).Source
  }
  # Windows warns about an unsigned file with this mark when Explorer starts it, and nobody would answer here.
  $marked = [bool](Get-Item $path -Stream Zone.Identifier -ErrorAction SilentlyContinue)
  Write-Host "Starting $path; marked as downloaded from the internet: $marked"
  $start = [Diagnostics.ProcessStartInfo]::new($path)
  $start.UseShellExecute = $false
  [Diagnostics.Process]::Start($start) | Out-Null
  $window = $null
  foreach ($second in 1..60) {
    Start-Sleep 1
    $window = Get-Studio | Where-Object MainWindowTitle | Select-Object -First 1
    if ($window) { break }
  }
  if (-not $window) { throw 'EdsDcf Studio opened no window within a minute.' }
  $file = $window.Path
  $product = (Get-Item $file).VersionInfo.ProductVersion
  Write-Host "Window '$($window.MainWindowTitle)' of $file, version $product"
  Get-Studio | Stop-Process -Force
  Start-Sleep 2
  if ($product -notlike "$version*") { throw "Version $product runs, expected $version." }
  if ($file -like '*-win-*' -and $file -notlike "*-win-$arch*") { throw "$file is not the application for $arch." }
  if (-not (Get-ChildItem (Join-Path (Split-Path $file) 'Manual') -Filter *.pdf)) { throw 'The manual is not beside the application.' }
  return $file
}

function Assert-Gone([string] $file) {
  Update-Path
  if (Test-Path $file) { throw "$file is still there." }
  $command = Get-Command EdsDcfStudio.exe -ErrorAction SilentlyContinue
  if ($command) { throw "The command $($command.Source) is still there." }
}

function Get-Version([string] $directory) {
  ([xml](Get-Content (Join-Path $directory 'chocolatey/edsdcf-studio.nuspec') -Raw)).package.metadata.version
}
function Get-Manifest([string] $directory) {
  Join-Path $directory "winget/manifests/d/dborgards/EdsDcfStudio/$(Get-Version $directory)"
}

$version = Get-Version $New
$arch = if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'arm64' } else { 'x64' }

# The arm64 agent comes without WinGet for its account; the package it is part of may be there.
$family = 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe'
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
  try { Add-AppxPackage -RegisterByFamilyName -MainPackage $family } catch { Write-Host $_ }
  $env:Path += ";$env:LOCALAPPDATA\Microsoft\WindowsApps"
}
if (-not (Test-Path (Join-Path $New 'winget'))) {
  Write-Host "Version $version has no installer, so there is nothing to try with WinGet."
} elseif (Get-Command winget -ErrorAction SilentlyContinue) {
  Write-Host '::group::WinGet'
  $installed = Join-Path $env:LOCALAPPDATA 'Programs\EdsDcf Studio\EdsDcfStudio.exe'
  Invoke-Tool winget @('--version')
  Invoke-Tool winget @('settings', '--enable', 'LocalManifestFiles')
  # 0x8A150028, valid with warnings: a WinGet older than the schema of the manifests does not know its address.
  Invoke-Tool winget @('validate', '--manifest', (Get-Manifest $New), '--disable-interactivity') @(0, -1978335192)
  $agree = @('--accept-package-agreements', '--accept-source-agreements', '--disable-interactivity')
  if ($Old -and (Test-Path (Join-Path $Old 'winget'))) {
    Invoke-Tool winget (@('install', '--manifest', (Get-Manifest $Old)) + $agree)
    Test-Start (Get-Version $Old) $installed | Out-Null
    Invoke-Tool winget (@('upgrade', '--manifest', (Get-Manifest $New)) + $agree)
  } else {
    Invoke-Tool winget (@('install', '--manifest', (Get-Manifest $New)) + $agree)
  }
  $file = Test-Start $version $installed
  Invoke-Tool winget @('uninstall', '--manifest', (Get-Manifest $New), '--silent', '--accept-source-agreements', '--disable-interactivity')
  Assert-Gone $file
  Write-Host '::endgroup::'
} elseif ($arch -eq 'arm64') {
  Write-Host '::warning title=WinGet not tried::This arm64 agent has no WinGet. Only Chocolatey is tried.'
} else {
  throw 'WinGet is not on this machine.'
}

Write-Host '::group::Chocolatey'
$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'EdsDcf Studio.lnk'
foreach ($directory in @($Old, $New) | Where-Object { $_ }) {
  $source = Join-Path $directory 'chocolatey'
  Invoke-Tool choco @('pack', (Join-Path $source 'edsdcf-studio.nuspec'), '--output-directory', $source)
  Invoke-Tool choco @('upgrade', 'edsdcf-studio', '--source', $source, '--yes', '--no-progress')
  $file = Test-Start (Get-Version $directory)
  $icon = ([xml](Get-Content (Join-Path $source 'edsdcf-studio.nuspec') -Raw)).package.metadata.iconUrl
  Invoke-WebRequest $icon -UseBasicParsing | Out-Null
  $target = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath
  if ($target -ne $file) { throw "The Start menu entry leads to '$target', not to '$file'." }
}
$copies = @(Get-ChildItem (Join-Path $env:ChocolateyInstall 'lib/edsdcf-studio') -Recurse -Filter EdsDcfStudio.exe)
if ($copies.Count -ne 1) { throw "There are $($copies.Count) copies of the application after the upgrade." }
Invoke-Tool choco @('uninstall', 'edsdcf-studio', '--yes')
Assert-Gone $file
if (Test-Path $shortcut) { throw 'The Start menu entry is still there.' }
Write-Host '::endgroup::'
Write-Host "Version $version passed on $arch."
