[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repositoryRoot 'AgentHere.slnx'
$explorerProject = Join-Path $repositoryRoot 'src\AgentHere.ExplorerCommand\AgentHere.ExplorerCommand.vcxproj'
$dotnetCommand = (Get-Command dotnet).Source

Write-Host "Building AgentHere ($Configuration)..."

& $dotnetCommand restore $solutionPath
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE." }

& $dotnetCommand build $solutionPath --configuration $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE." }

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (!(Test-Path -LiteralPath $vswhere)) {
    throw 'Visual Studio Build Tools with the x64 C++ workload is required to build ExplorerCommand.'
}

$visualStudioPath = & $vswhere `
    -latest `
    -products '*' `
    -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
    -property installationPath
if ([string]::IsNullOrWhiteSpace($visualStudioPath)) {
    throw 'The Visual Studio x64 C++ build tools are not installed.'
}

$nativeMsBuild = Join-Path $visualStudioPath 'MSBuild\Current\Bin\MSBuild.exe'
& $nativeMsBuild $explorerProject /m /p:Configuration=$Configuration /p:Platform=x64 /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw "ExplorerCommand C++ build failed with exit code $LASTEXITCODE." }

$explorerCommandIcon = Join-Path $repositoryRoot "src\AgentHere.ExplorerCommand\bin\$Configuration\x64\AgentHere.ico"
& (Join-Path $PSScriptRoot 'new-launcher-icon.ps1') -Path $explorerCommandIcon -Size 32 -Format Ico

if (!$SkipTests) {
    & $dotnetCommand test $solutionPath --configuration $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE." }
}

Write-Host "AgentHere ($Configuration) build completed successfully."
