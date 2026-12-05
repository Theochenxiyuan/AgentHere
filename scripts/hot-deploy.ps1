# Hot-deploys the Release build of AgentHere.Desktop into the registered sparse package folder.
# Use only when ExplorerCommand.dll, Package.appxmanifest, and the .ico are unchanged;
# otherwise run install-explorer-integration.ps1.
param(
    [string]$Configuration = 'Release',
    [switch]$SkipBuild,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$deployDir = Join-Path $repoRoot "artifacts\explorer-integration\$Configuration"
$buildDir = Join-Path $repoRoot "src\AgentHere.Desktop\bin\$Configuration\net10.0-windows10.0.19041.0"

if (-not (Test-Path -LiteralPath (Join-Path $deployDir 'AgentHere.Desktop.exe'))) {
    throw "No registered deployment at $deployDir. Run scripts\install-explorer-integration.ps1 -Configuration $Configuration first."
}

if (-not $SkipBuild) {
    dotnet build (Join-Path $repoRoot 'AgentHere.slnx') --configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed with exit code $LASTEXITCODE."
    }
}

Get-Process -Name 'AgentHere.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250
Copy-Item -Path (Join-Path $buildDir '*') -Destination $deployDir -Recurse -Force
Write-Host "Deployed $Configuration build to $deployDir"

if (-not $NoLaunch) {
    Start-Process -FilePath (Join-Path $deployDir 'AgentHere.Desktop.exe') -ArgumentList '--background'
    Write-Host 'AgentHere started in the background.'
}
