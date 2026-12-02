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

Write-Host 'AgentHere integration removed for the current user.'
Write-Host 'Restart File Explorer or sign out and back in to unload the shell extension.'
