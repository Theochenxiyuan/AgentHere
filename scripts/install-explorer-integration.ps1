[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [ValidateSet('Auto', 'Modern', 'Classic')]
    [string]$Mode = 'Auto',
    [switch]$NoBuild,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'

$osBuild = [Environment]::OSVersion.Version.Build
$supportsModern = $osBuild -ge 22000

$effectiveMode = $Mode
if ($effectiveMode -eq 'Auto') {
    if (!$supportsModern) {
        $effectiveMode = 'Classic'
    }
    else {
        $classicOverridePath = 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'
        $isClassicOverride = $false
        if (Test-Path -LiteralPath $classicOverridePath) {
            try {
                $defaultVal = (Get-ItemProperty -LiteralPath $classicOverridePath -ErrorAction SilentlyContinue).'(default)'
                if ($null -ne $defaultVal -and $defaultVal -eq '') {
                    $isClassicOverride = $true
                }
            }
            catch { }
        }
        $effectiveMode = if ($isClassicOverride) { 'Classic' } else { 'Modern' }
    }
}
elseif ($effectiveMode -eq 'Modern' -and !$supportsModern) {
    throw "Windows build $osBuild does not support Windows 11 modern context menu registration. Use -Mode Classic or -Mode Auto."
}

if ($effectiveMode -eq 'Modern') {
    $developerPolicy = Get-ItemProperty `
        -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' `
        -ErrorAction SilentlyContinue
    if ($developerPolicy.AllowDevelopmentWithoutDevLicense -ne 1 -and
        $developerPolicy.AllowAllTrustedApps -ne 1) {
        throw 'The unsigned sparse development package requires Windows Developer Mode or sideloading. Use -Mode Classic to register the classic context menu instead.'
    }
}

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$artifactsRoot = Join-Path $repositoryRoot 'artifacts'
$stagingDirectory = Join-Path $artifactsRoot "explorer-integration\$Configuration"
$desktopOutput = Join-Path $repositoryRoot "src\AgentHere.Desktop\bin\$Configuration\net10.0-windows10.0.19041.0"
$nativeOutput = Join-Path $repositoryRoot "src\AgentHere.ExplorerCommand\bin\$Configuration\x64"
$manifestSource = Join-Path $repositoryRoot 'src\AgentHere.Packaging\Package.appxmanifest'

if (!$NoBuild) {
    & (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
}

$requiredFiles = @(
    (Join-Path $desktopOutput 'AgentHere.Desktop.exe'),
    (Join-Path $desktopOutput 'AgentHere.Shim.exe'),
    (Join-Path $nativeOutput 'AgentHere.ExplorerCommand.dll'),
    (Join-Path $nativeOutput 'AgentHere.ico'),
    $manifestSource
)
foreach ($requiredFile in $requiredFiles) {
    if (!(Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
        throw "Required Explorer integration artifact is missing: $requiredFile"
    }
}

# Stop any running AgentHere.Desktop (or legacy ExplorerAiLauncher.Desktop) process before replacing staged files
Get-Process -Name 'AgentHere.Desktop', 'ExplorerAiLauncher.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 200

if ($supportsModern) {
    # Remove existing AgentHere (and legacy ExplorerAiLauncher) sparse packages only
    $existingPackages = Get-AppxPackage | Where-Object {
        $_.Name -in @('AgentHere.Development', 'AgentHere', 'ExplorerAiLauncher.Development', 'ExplorerAiLauncher')
    }
    foreach ($package in $existingPackages) {
        Remove-AppxPackage -Package $package.PackageFullName
    }
}

New-Item -ItemType Directory -Path $artifactsRoot -Force | Out-Null
if (Test-Path -LiteralPath $stagingDirectory) {
    Get-ChildItem -LiteralPath $stagingDirectory -Force | Remove-Item -Recurse -Force
}
else {
    New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
}
Copy-Item -Path (Join-Path $desktopOutput '*') -Destination $stagingDirectory -Recurse -Force
Copy-Item -LiteralPath (Join-Path $nativeOutput 'AgentHere.ExplorerCommand.dll') -Destination $stagingDirectory -Force
Copy-Item -LiteralPath (Join-Path $nativeOutput 'AgentHere.ico') -Destination $stagingDirectory -Force
Copy-Item -LiteralPath $manifestSource -Destination (Join-Path $stagingDirectory 'AppxManifest.xml') -Force
# Marks this folder as a development deployment; ExplorerCommand.dll appends " (Dev)" to the menu title.
Set-Content -LiteralPath (Join-Path $stagingDirectory 'AgentHere.dev') -Value 'development' -Encoding ASCII

$assetDirectory = Join-Path $stagingDirectory 'Assets'
New-Item -ItemType Directory -Path $assetDirectory -Force | Out-Null
$iconScript = Join-Path $PSScriptRoot 'new-launcher-icon.ps1'
& $iconScript -Path (Join-Path $assetDirectory 'Square44x44Logo.png') -Size 44 -Format Png
& $iconScript -Path (Join-Path $assetDirectory 'Square150x150Logo.png') -Size 150 -Format Png
& $iconScript -Path (Join-Path $assetDirectory 'StoreLogo.png') -Size 50 -Format Png

$desktopExe = Join-Path $stagingDirectory 'AgentHere.Desktop.exe'

if ($effectiveMode -eq 'Modern') {
    # Clear any classic registry entries to avoid duplicate items in Windows 11
    & $desktopExe --unregister-explorer | Out-Null

    # Validate manifest using Windows SDK makeappx.exe if available
    $windowsKitBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $makeAppx = Get-ChildItem -LiteralPath $windowsKitBin -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
        Sort-Object { [Version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
    if (![string]::IsNullOrWhiteSpace($makeAppx)) {
        $packagePath = Join-Path $artifactsRoot 'AgentHere.Development.msix'
        & $makeAppx pack /d $stagingDirectory /p $packagePath /o | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "makeappx validation failed with exit code $LASTEXITCODE." }
    }

    $manifestPath = Join-Path $stagingDirectory 'AppxManifest.xml'
    Add-AppxPackage `
        -Register $manifestPath `
        -ExternalLocation $stagingDirectory `
        -ForceApplicationShutdown
}
else {
    $regProc = Start-Process -FilePath $desktopExe -ArgumentList @('--register-explorer', '--explorer-mode=classic') -PassThru -Wait -WindowStyle Hidden
    if ($regProc.ExitCode -ne 0) {
        throw "Classic Explorer registration failed with exit code $($regProc.ExitCode)."
    }
}

Write-Host "AgentHere registered ($effectiveMode mode) from: $stagingDirectory"
Write-Host 'Note: Restart File Explorer (or sign out/in) if the new context menu item does not appear immediately.'

if (!$NoLaunch) {
    Start-Process -FilePath $desktopExe -ArgumentList '--background'
    Write-Host "Started AgentHere in the background: $desktopExe"
}
