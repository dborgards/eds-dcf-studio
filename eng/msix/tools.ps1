# Helpers shared by eng/package-msix.ps1 and eng/bundle-msix.ps1 (dot-sourced).

function Find-SdkTool {
    <#
    .SYNOPSIS
        The newest copy of a Windows SDK tool (makeappx.exe, makepri.exe) for the machine's architecture.
    .DESCRIPTION
        The SDK installs one folder per version, bin\<10.0.x.y>\<arch>\. GitHub's windows-latest
        images carry the SDK; the tools are not on the PATH.
    #>
    param([Parameter(Mandatory)][string]$Name)

    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (-not (Test-Path $kits)) {
        throw "The Windows SDK is not installed ('$kits' does not exist), so $Name cannot be found."
    }

    # An ARM64 host runs the arm64 tools where the SDK has them; an x64 host (the usual runner) the x64 ones.
    $hostArchitectures = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { @('arm64', 'x64') } else { @('x64') }

    # Version folders only (10.0.26100.0); "bin\x64" and the like are not versions. Sorted as
    # versions, not as text, so that 10.0.9600.0 does not beat 10.0.26100.0.
    $versions = Get-ChildItem -Path $kits -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending

    foreach ($version in $versions) {
        foreach ($architecture in $hostArchitectures) {
            $candidate = Join-Path $version.FullName "$architecture\$Name"
            if (Test-Path $candidate) {
                return $candidate
            }
        }
    }
    throw "$Name was not found under '$kits\<version>\$($hostArchitectures -join ', ')'. Is the Windows SDK installed?"
}

function Invoke-Native {
    <# Runs a native command and fails loudly if it does not exit with 0. #>
    param([Parameter(Mandatory)][string]$FilePath, [string[]]$Arguments = @())

    Write-Host "> $FilePath $($Arguments -join ' ')"
    & $FilePath @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "$FilePath failed with exit code $LASTEXITCODE."
    }
}
