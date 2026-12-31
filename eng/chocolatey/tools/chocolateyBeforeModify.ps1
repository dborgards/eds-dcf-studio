# The folder of the old version has the version in its name, so an upgrade would leave it behind.
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Get-ChildItem $toolsDir -Directory -Filter 'EdsDcfStudio-*' | Remove-Item -Recurse -Force
