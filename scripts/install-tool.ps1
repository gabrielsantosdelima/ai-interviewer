<#
.SYNOPSIS
  Packs the interviewer CLI and installs (or updates) it as a local dotnet tool for this repository.

.DESCRIPTION
  1. dotnet pack src/Interviewer.Cli -c Release -o artifacts/nupkg
  2. removes the package from the global NuGet cache, so a rebuild with the same version is not shadowed
  3. dotnet tool restore (reads .config/dotnet-tools.json, source: artifacts/nupkg via nuget.config)
  4. dotnet interviewer --version

  Safe to run repeatedly. Run it from anywhere; it always works on the repository that contains this script.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Invoke-Step {
    param(
        [Parameter(Mandatory)][string]$Description,
        [Parameter(Mandatory)][scriptblock]$Command
    )
    Write-Host "==> $Description"
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "Step failed (exit code $LASTEXITCODE): $Description"
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The 'dotnet' command was not found. Install the .NET 10 SDK from https://dotnet.microsoft.com/download and open a new terminal."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $repoRoot 'ai-interviewer.slnx'))) {
    throw "Cannot find ai-interviewer.slnx in '$repoRoot'. Keep this script inside the repository's scripts folder."
}

Push-Location $repoRoot
try {
    $nupkgDir = Join-Path $repoRoot 'artifacts/nupkg'
    New-Item -ItemType Directory -Force -Path $nupkgDir | Out-Null

    Invoke-Step 'Pack src/Interviewer.Cli into artifacts/nupkg' {
        dotnet pack src/Interviewer.Cli -c Release -o artifacts/nupkg --nologo
    }

    $packagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
    $cached = Join-Path $packagesRoot 'aiinterviewer.cli'
    if (Test-Path $cached) {
        Write-Host "==> Remove stale package from the NuGet cache: $cached"
        Remove-Item -Recurse -Force $cached
    }

    Invoke-Step 'Restore the local tool (dotnet tool restore)' {
        dotnet tool restore
    }

    Invoke-Step 'Check the installed tool (dotnet interviewer --version)' {
        dotnet interviewer --version
    }

    Write-Host ''
    Write-Host 'Done. Next: dotnet interviewer init'
}
catch {
    [Console]::Error.WriteLine("install-tool failed: $($_.Exception.Message)")
    exit 1
}
finally {
    Pop-Location
}
