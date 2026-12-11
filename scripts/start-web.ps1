<#
.SYNOPSIS
  Builds the web front end and starts the local web app on 127.0.0.1 (default port 5080).
.EXAMPLE
  ./scripts/start-web.ps1 -Port 5090
#>
param([ValidateRange(1024, 65535)][int]$Port = 5080)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw "Node.js 22 or newer is required (https://nodejs.org). 'node' was not found."
}
$nodeVersion = (node -v).TrimStart('v')
if ([int]($nodeVersion.Split('.')[0]) -lt 22) {
    throw "Node.js 22 or newer is required (found v$nodeVersion)."
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The .NET 10 SDK is required (https://dotnet.microsoft.com/download). 'dotnet' was not found."
}
$dotnetVersion = (dotnet --version).Trim()
if ([int]($dotnetVersion.Split('.')[0]) -lt 10) {
    throw "The .NET 10 SDK is required (found $dotnetVersion)."
}

Push-Location (Join-Path $repo 'web')
try {
    if (-not (Test-Path 'node_modules')) {
        npm ci
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }
    }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'npm run build failed' }
}
finally {
    Pop-Location
}

Push-Location $repo
try {
    Write-Host "Starting ai-interviewer at http://127.0.0.1:$Port (Ctrl+C stops it)"
    dotnet run --project src/Interviewer.Web -c Release -- --port $Port
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}
