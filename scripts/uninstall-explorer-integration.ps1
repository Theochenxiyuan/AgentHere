[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'

Get-Process -Name 'AgentHere.Desktop', 'ExplorerAiLauncher.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$packages = Get-AppxPackage | Where-Object {
    $_.Name -in @('AgentHere.Development', 'AgentHere', 'ExplorerAiLauncher.Development', 'ExplorerAiLauncher')
}
foreach ($package in $packages) {
    if ($PSCmdlet.ShouldProcess($package.PackageFullName, 'Remove AgentHere sparse package')) {
        Remove-AppxPackage -Package $package.PackageFullName
    }
}

$classicKeys = @(
    'HKCU:\Software\Classes\*\shell\AgentHereFile',
    'HKCU:\Software\Classes\Directory\shell\AgentHereDirectory',
    'HKCU:\Software\Classes\Drive\shell\AgentHereDirectory',
    'HKCU:\Software\Classes\Directory\Background\shell\AgentHereBackground',
    'HKCU:\Software\Classes\DesktopBackground\Shell\AgentHereBackground',
    'HKCU:\Software\Classes\CLSID\{7E4D92B1-8C35-4A6E-9F14-2B8D6C5E0A93}'
)
foreach ($key in $classicKeys) {
    if ((Test-Path -LiteralPath $key) -and $PSCmdlet.ShouldProcess($key, 'Remove classic Explorer registry key')) {
        Remove-Item -LiteralPath $key -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$aliasDir = Join-Path $env:LOCALAPPDATA 'AgentHere\bin'
$aliasFile = Join-Path $aliasDir 'agenthere.cmd'
if ((Test-Path -LiteralPath $aliasFile) -and $PSCmdlet.ShouldProcess($aliasFile, 'Remove classic CLI alias shim')) {
    Remove-Item -LiteralPath $aliasFile -Force -ErrorAction SilentlyContinue
    if ((Test-Path -LiteralPath $aliasDir) -and -not (Get-ChildItem -LiteralPath $aliasDir -Force -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $aliasDir -Force -ErrorAction SilentlyContinue
    }
}

try {
    $envKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
    if ($null -ne $envKey) {
        try {
            $rawPath = $envKey.GetValue('Path', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if ($rawPath -is [string] -and -not [string]::IsNullOrWhiteSpace($rawPath)) {
                $normalizedTarget = $aliasDir.Trim().Trim('"').Replace('/', '\').TrimEnd('\')
                $remaining = @()
                foreach ($entry in ($rawPath -split ';')) {
                    $trimmed = $entry.Trim()
                    if ($trimmed.Length -eq 0) { continue }
                    $normalizedEntry = $trimmed.Trim('"').Replace('/', '\').TrimEnd('\')
                    if ($normalizedEntry -ine $normalizedTarget) {
                        $remaining += $trimmed
                    }
                }
                $updatedPath = $remaining -join ';'
                if ($updatedPath -cne $rawPath) {
                    $kind = $envKey.GetValueKind('Path')
                    if ($kind -ne [Microsoft.Win32.RegistryValueKind]::ExpandString -and $kind -ne [Microsoft.Win32.RegistryValueKind]::String) {
                        $kind = [Microsoft.Win32.RegistryValueKind]::ExpandString
                    }
                    $envKey.SetValue('Path', $updatedPath, $kind)
                }
            }
        }
        finally {
            $envKey.Dispose()
        }
    }
}
catch { }

$sendToShortcut = Join-Path ([Environment]::GetFolderPath('SendTo')) 'AgentHere.lnk'
if ((Test-Path -LiteralPath $sendToShortcut) -and $PSCmdlet.ShouldProcess($sendToShortcut, 'Remove Send to shortcut')) {
    Remove-Item -LiteralPath $sendToShortcut -Force -ErrorAction SilentlyContinue
}

Write-Host 'AgentHere integration removed for the current user.'
Write-Host 'Restart File Explorer or sign out and back in to unload the shell extension.'
