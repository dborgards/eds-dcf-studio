$ErrorActionPreference = 'Stop'

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
$release = 'https://github.com/dborgards/eds-dcf-studio/releases/download/v{{version}}'

if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'ARM64') {
  $name = 'EdsDcfStudio-{{version}}-win-arm64'
  $checksum = '{{sha256-arm64}}'
} else {
  $name = 'EdsDcfStudio-{{version}}-win-x64'
  $checksum = '{{sha256-x64}}'
}

# The folder has the version in its name, so an upgrade would leave the old one behind.
Get-ChildItem $toolsDir -Directory -Filter 'EdsDcfStudio-*' | Remove-Item -Recurse -Force

if (-not [Environment]::Is64BitOperatingSystem) {
  throw 'EdsDcf Studio needs a 64-bit Windows.'
}

# Chocolatey takes Windows on ARM for a 32-bit system and uses `url` there.
$packageArgs = @{
  packageName    = $env:ChocolateyPackageName
  unzipLocation  = $toolsDir
  url            = "$release/$name.zip"
  checksum       = $checksum
  checksumType   = 'sha256'
  url64bit       = "$release/$name.zip"
  checksum64     = $checksum
  checksumType64 = 'sha256'
}
Install-ChocolateyZipPackage @packageArgs

$executable = Join-Path $toolsDir "$name\EdsDcfStudio.exe"
# Tells Chocolatey that this is a windowed application, so that the command does not wait for it.
New-Item "$executable.gui" -ItemType File -Force | Out-Null

$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'EdsDcf Studio.lnk'
Install-ChocolateyShortcut -ShortcutFilePath $shortcut -TargetPath $executable
