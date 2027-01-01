# Installs, starts, updates and removes EdsDcf Studio with the Windows installer, then once more with WinGet
# from the manifests in eng/winget. Changes the machine it runs on: meant for a CI agent.
#
#   eng/windows/check-installer.ps1 -Version 1.6.0 -Directory artifacts/release
param(
  [Parameter(Mandatory)] [string] $Version,
  [string] $Directory = 'artifacts/release'
)
$ErrorActionPreference = 'Stop'

$arch = if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'arm64' } else { 'x64' }
$release = (Resolve-Path $Directory).Path
$setup = Join-Path $release "EdsDcfStudio-$Version-win-$arch-setup.exe"
$folder = Join-Path $env:LOCALAPPDATA 'Programs\EdsDcf Studio'
$application = Join-Path $folder 'EdsDcfStudio.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'EdsDcf Studio.lnk'
$log = Join-Path ([IO.Path]::GetTempPath()) 'uninstall.log'
$types = 'eds', 'dcf', 'xdd', 'xdc'

function Assert([bool] $condition, [string] $message) { if (-not $condition) { throw $message } }

function Invoke-Setup([string] $file, [string[]] $arguments) {
  Write-Host "> $file $arguments"
  $process = Start-Process $file $arguments -PassThru
  if (-not $process.WaitForExit(180000)) { throw "$file did not end within three minutes." }
  Assert ($process.ExitCode -eq 0) "$file ended with exit code $($process.ExitCode)."
}

function Get-Entry {
  Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' |
    Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'EdsDcf Studio' }
}

function Wait-Window {
  foreach ($second in 1..60) {
    Start-Sleep 1
    $window = Get-Process EdsDcfStudio -ErrorAction SilentlyContinue | Where-Object MainWindowTitle | Select-Object -First 1
    if ($window) { return $window }
  }
  throw 'EdsDcf Studio opened no window within a minute.'
}

function Assert-Installed {
  Assert (Test-Path $application) "$application is missing."
  Assert ((Get-Item $application).VersionInfo.ProductVersion.StartsWith($Version.Split('+')[0])) 'Another version is installed.'
  Assert (@(Get-ChildItem (Join-Path $folder 'Manual') -Filter *.pdf).Count -eq 2) 'The manual is missing.'
  Assert ((New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath -eq $application) 'The Start menu entry is wrong.'
  $entries = @(Get-Entry)
  Assert ($entries.Count -eq 1) "There are $($entries.Count) entries among the installed applications."
  Assert ($entries[0].DisplayVersion -eq $Version) "Windows lists version $($entries[0].DisplayVersion)."
  foreach ($type in $types) {
    $command = (Get-Item "HKCU:\Software\Classes\EdsDcfStudio.$type\shell\open\command").GetValue('')
    Assert ($command -eq "`"$application`" `"%1`"") ".$type is opened with $command."
    Assert ((Get-Item "HKCU:\Software\Classes\.$type\OpenWithProgids").Property -contains "EdsDcfStudio.$type") ".$type is not offered."
  }
}

function Assert-Removed {
  foreach ($second in 1..30) {
    if (-not (Test-Path $folder)) { break }
    Start-Sleep 1
  }
  if (Test-Path $folder) {
    Get-ChildItem $folder -Recurse -File | ForEach-Object { Write-Host "Left behind: $($_.FullName)" }
    if (Test-Path $log) { Get-Content $log | Write-Host }
    throw "$folder is still there."
  }
  Assert (-not (Test-Path $shortcut)) 'The Start menu entry is still there.'
  Assert (@(Get-Entry).Count -eq 0) 'Windows still lists the application.'
  Assert (-not (Test-Path 'HKCU:\Software\EdsDcfStudio')) 'The registration is still there.'
  foreach ($type in $types) {
    Assert (-not (Test-Path "HKCU:\Software\Classes\EdsDcfStudio.$type")) "The file type .$type is still there."
    $offered = Get-Item "HKCU:\Software\Classes\.$type\OpenWithProgids" -ErrorAction SilentlyContinue
    Assert (-not ($offered -and $offered.Property -contains "EdsDcfStudio.$type")) ".$type is still offered."
  }
}

$silent = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
Write-Host '::group::Installer'
Invoke-Setup $setup $silent
Assert-Installed
Start-Process $shortcut
$window = Wait-Window
Write-Host "Window '$($window.MainWindowTitle)' of $($window.Path)"
# An update while the application runs.
Invoke-Setup $setup $silent
Assert ($window.WaitForExit(5000)) 'The update left the old application running.'
Assert-Installed
# An update while the application is still starting and has no window yet.
$starting = Start-Process $application -PassThru
Invoke-Setup $setup $silent
Assert ($starting.WaitForExit(5000)) 'The update left the starting application running.'
Assert-Installed
# As Windows starts it for a double-clicked file.
$sample = (Resolve-Path (Join-Path $PSScriptRoot '../../tests/EdsDcfStudio.Core.Tests/TestData/sample-node.dcf')).Path
Start-Process $application "`"$sample`""
$window = Wait-Window
Write-Host "Window '$($window.MainWindowTitle)' with a file"
# An application that does not close keeps its version. Here the file is held open, and no window answers.
$window | Stop-Process -Force
Assert ($window.WaitForExit(10000)) 'The application did not end.'
$held = [IO.File]::Open($application, 'Open', 'Read', 'Read')
$refused = Start-Process $setup $silent -PassThru
$ended = $refused.WaitForExit(90000)
$held.Dispose()
Assert $ended 'The installer did not end although the application stayed open.'
Assert ($refused.ExitCode -ne 0) 'The installer did not notice that the application stayed open.'
Assert-Installed
Start-Process $application
$window = Wait-Window
# While the application runs, a silent uninstallation refuses instead of leaving half of it.
$uninstaller = Join-Path $folder 'unins000.exe'
$refused = Start-Process $uninstaller $silent -PassThru
Assert ($refused.WaitForExit(60000)) 'The uninstaller did not end within a minute.'
Assert ($refused.ExitCode -ne 0) 'The uninstaller did not notice the running application.'
Assert-Installed
$window | Stop-Process -Force
Assert ($window.WaitForExit(10000)) 'The application did not end.'
Invoke-Setup $uninstaller ($silent + "/LOG=`"$log`"")
Assert-Removed
Write-Host '::endgroup::'

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
  try { Add-AppxPackage -RegisterByFamilyName -MainPackage 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' } catch { Write-Host $_ }
  $env:Path += ";$env:LOCALAPPDATA\Microsoft\WindowsApps"
}

if ($arch -eq 'arm64' -and -not (Get-Command winget -ErrorAction SilentlyContinue)) {
  # The image brings WinGet, but not always ready to use. The installer itself has passed by now.
  Write-Host '::warning::WinGet is not available on this agent, so the installer was tried without it.'
  exit 0
}

# The manifests as they will be submitted, only with the files served from here: they are not released yet.
Write-Host '::group::WinGet'
$work = Join-Path ([IO.Path]::GetTempPath()) 'winget-check'
New-Item $work -ItemType Directory -Force | Out-Null
@{ tag_name = "v$Version"; draft = $false; prerelease = $false; published_at = '2026-01-01T00:00:00Z' } | ConvertTo-Json | Set-Content "$work/release.json"
# Both architectures are named; the file of the other one is not needed here and may be missing.
$sums = foreach ($rid in 'win-x64', 'win-arm64') {
  foreach ($suffix in '.zip', '-setup.exe') {
    $file = "EdsDcfStudio-$Version-$rid$suffix"
    $path = Join-Path $release $file
    $hash = if (Test-Path $path) { (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant() } else { '0' * 64 }
    "$hash  $file"
  }
}
$sums | Set-Content "$work/SHA256SUMS.txt"
node (Join-Path $PSScriptRoot '../package-managers.mjs') $Version "$work/release.json" "$work/SHA256SUMS.txt" "$work/out"
Assert ($LASTEXITCODE -eq 0) 'The manifests could not be written.'
$manifests = Join-Path $work "out/winget/manifests/d/dborgards/EdsDcfStudio/$Version"
$installer = Join-Path $manifests 'dborgards.EdsDcfStudio.installer.yaml'
(Get-Content $installer -Raw).Replace("https://github.com/dborgards/eds-dcf-studio/releases/download/v$Version/", 'http://localhost:8123/') | Set-Content $installer -NoNewline

# WinGet trusts files named in its own source and starts them without a question. It marks those of a local
# manifest as downloaded from the internet, and Windows then asks on arm64, where nobody answers. These two
# take the question away.
$env:SEE_MASK_NOZONECHECKS = '1'
$zone = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings\ZoneMap\Domains\localhost'
New-Item $zone -Force | Out-Null
New-ItemProperty $zone -Name http -Value 2 -PropertyType DWord -Force | Out-Null

$server = Start-Process python @('-m', 'http.server', '8123', '--bind', 'localhost', '--directory', "`"$release`"") -PassThru -WindowStyle Hidden
try {
  Start-Sleep 3
  winget settings --enable LocalManifestFiles | Out-Host
  winget validate --manifest $manifests --disable-interactivity | Out-Host
  # 0x8A150028: valid with warnings, see eng/check-package-managers.ps1.
  Assert ($LASTEXITCODE -in 0, -1978335192) "WinGet refuses the manifests ($LASTEXITCODE)."
  winget install --manifest $manifests --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Host
  Assert ($LASTEXITCODE -eq 0) "WinGet ended with exit code $LASTEXITCODE."
  Assert-Installed
  winget uninstall --manifest $manifests --silent --accept-source-agreements --disable-interactivity | Out-Host
  Assert ($LASTEXITCODE -eq 0) "WinGet ended with exit code $LASTEXITCODE."
  Assert-Removed
} finally {
  $server | Stop-Process -Force
}
Write-Host '::endgroup::'
Write-Host "The installer of $Version passed on $arch."
