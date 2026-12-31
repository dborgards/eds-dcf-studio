$ErrorActionPreference = 'Stop'

$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'EdsDcf Studio.lnk'
if (Test-Path $shortcut) {
  Remove-Item $shortcut -Force
}
