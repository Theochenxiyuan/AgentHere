[CmdletBinding()]
param(
    [string]$Version = '1.0.0',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$Publisher = 'CN=TheoChen',
    [string]$PublisherDisplayName = 'TheoChen',
    [string]$CertificatePfxPath = '',
    [string]$CertificatePassword = '',
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'

$normalizedVersion = $Version.Trim().TrimStart('v', 'V')
if ($normalizedVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version '$Version' must follow Major.Minor.Patch format (e.g. 1.0.0)."
}

$version4 = "$normalizedVersion.0"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repositoryRoot 'AgentHere.slnx'
$desktopProject = Join-Path $repositoryRoot 'src\AgentHere.Desktop\AgentHere.Desktop.csproj'
$shimProject = Join-Path $repositoryRoot 'src\AgentHere.Shim\AgentHere.Shim.csproj'
$explorerProject = Join-Path $repositoryRoot 'src\AgentHere.ExplorerCommand\AgentHere.ExplorerCommand.vcxproj'
$manifestSource = Join-Path $repositoryRoot 'src\AgentHere.Packaging\Package.appxmanifest'
$issScriptPath = Join-Path $PSScriptRoot 'installer\AgentHere.iss'
$iconScript = Join-Path $PSScriptRoot 'new-launcher-icon.ps1'

$releaseRoot = Join-Path $repositoryRoot 'artifacts\release'
$stagingDir = Join-Path $releaseRoot 'staging'
$msixWorkDir = Join-Path $releaseRoot 'msix-work'
$msixOutPath = Join-Path $stagingDir 'AgentHere.msix'
$cerOutPath = Join-Path $stagingDir 'AgentHere.cer'
$desktopIconPath = Join-Path $repositoryRoot 'src\AgentHere.Desktop\Assets\AgentHere.ico'

$dotnetCommand = (Get-Command dotnet).Source

function Find-WindowsSdkTool {
    param([Parameter(Mandatory)][string]$ToolName)

    $windowsKitBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem -LiteralPath $windowsKitBin -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
        Sort-Object { [Version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\$ToolName" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1

    if ([string]::IsNullOrWhiteSpace($tool)) {
        throw "Windows SDK tool '$ToolName' was not found under '$windowsKitBin'."
    }

    return $tool
}

function Find-InnoSetupCompiler {
    $cmd = Get-Command 'iscc' -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if (![string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return $candidate
        }
    }

    return $null
}

Write-Host "Packaging AgentHere v$normalizedVersion ($Configuration)..."

# 1. Generate desktop app icon before build/publish
& $iconScript -Path $desktopIconPath -Size 128 -Format Ico

# 2. Run unit tests
if (!$SkipTests) {
    & $dotnetCommand test $solutionPath --configuration $Configuration `
        "-p:Version=$normalizedVersion" `
        "-p:AssemblyVersion=$version4" `
        "-p:FileVersion=$version4"
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE." }
}

# 3. Build native C++ ExplorerCommand DLL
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

$nativeOutputDir = Join-Path $repositoryRoot "src\AgentHere.ExplorerCommand\bin\$Configuration\x64"
$nativeDllPath = Join-Path $nativeOutputDir 'AgentHere.ExplorerCommand.dll'
if (!(Test-Path -LiteralPath $nativeDllPath -PathType Leaf)) {
    throw "ExplorerCommand DLL is missing: $nativeDllPath"
}

$nativeIconPath = Join-Path $nativeOutputDir 'AgentHere.ico'
& $iconScript -Path $nativeIconPath -Size 32 -Format Ico

# 4. Prepare clean staging directory
if (Test-Path -LiteralPath $stagingDir) {
    Remove-Item -LiteralPath $stagingDir -Recurse -Force
}
if (Test-Path -LiteralPath $msixWorkDir) {
    Remove-Item -LiteralPath $msixWorkDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stagingDir 'Assets') -Force | Out-Null

# 5. Publish self-contained Desktop + Shim into staging directory
& $dotnetCommand publish $desktopProject `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    "-p:PublishSingleFile=false" `
    "-p:Version=$normalizedVersion" `
    "-p:AssemblyVersion=$version4" `
    "-p:FileVersion=$version4" `
    "-p:Company=$PublisherDisplayName" `
    "-p:Authors=$PublisherDisplayName" `
    --output $stagingDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Desktop) failed with exit code $LASTEXITCODE." }

& $dotnetCommand publish $shimProject `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    "-p:PublishSingleFile=false" `
    "-p:Version=$normalizedVersion" `
    "-p:AssemblyVersion=$version4" `
    "-p:FileVersion=$version4" `
    "-p:Company=$PublisherDisplayName" `
    "-p:Authors=$PublisherDisplayName" `
    --output $stagingDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Shim) failed with exit code $LASTEXITCODE." }

# Strip debug symbols to keep release installer compact
Get-ChildItem -LiteralPath $stagingDir -Filter '*.pdb' -Recurse -File | Remove-Item -Force

# 6. Stage native ExplorerCommand files & MSIX visual assets
Copy-Item -LiteralPath $nativeDllPath -Destination $stagingDir -Force
Copy-Item -LiteralPath $nativeIconPath -Destination $stagingDir -Force
& $iconScript -Path (Join-Path $stagingDir 'Assets\Square44x44Logo.png') -Size 44 -Format Png
& $iconScript -Path (Join-Path $stagingDir 'Assets\Square150x150Logo.png') -Size 150 -Format Png
& $iconScript -Path (Join-Path $stagingDir 'Assets\StoreLogo.png') -Size 50 -Format Png

# 7. Write version-synced AppxManifest.xml
[xml]$manifestXml = Get-Content -LiteralPath $manifestSource -Encoding UTF8
$manifestXml.Package.Identity.Name = 'AgentHere'
$manifestXml.Package.Identity.Publisher = $Publisher
$manifestXml.Package.Identity.Version = $version4
$manifestXml.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$stagedManifestPath = Join-Path $stagingDir 'AppxManifest.xml'
$manifestXml.Save($stagedManifestPath)

# 8. Build minimal Sparse MSIX (manifest + assets + apphost + ExplorerCommand.dll)
New-Item -ItemType Directory -Path (Join-Path $msixWorkDir 'Assets') -Force | Out-Null
Copy-Item -LiteralPath $stagedManifestPath -Destination (Join-Path $msixWorkDir 'AppxManifest.xml') -Force
Copy-Item -Path (Join-Path $stagingDir 'Assets\*') -Destination (Join-Path $msixWorkDir 'Assets') -Force
Copy-Item -LiteralPath (Join-Path $stagingDir 'AgentHere.Desktop.exe') -Destination $msixWorkDir -Force
Copy-Item -LiteralPath (Join-Path $stagingDir 'AgentHere.ExplorerCommand.dll') -Destination $msixWorkDir -Force

$makeAppx = Find-WindowsSdkTool -ToolName 'makeappx.exe'
$signTool = Find-WindowsSdkTool -ToolName 'signtool.exe'

& $makeAppx pack /d $msixWorkDir /p $msixOutPath /o | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed with exit code $LASTEXITCODE." }
Remove-Item -LiteralPath $msixWorkDir -Recurse -Force

# 9. Sign Sparse MSIX and export public .cer for installer
if (![string]::IsNullOrWhiteSpace($CertificatePfxPath)) {
    if (!(Test-Path -LiteralPath $CertificatePfxPath -PathType Leaf)) {
        throw "Certificate PFX not found: $CertificatePfxPath"
    }

    $signArgs = @('sign', '/fd', 'SHA256', '/f', $CertificatePfxPath)
    if (![string]::IsNullOrWhiteSpace($CertificatePassword)) {
        $signArgs += @('/p', $CertificatePassword)
    }
    $signArgs += $msixOutPath
    & $signTool @signArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE." }

    $pfxCert = [System.Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadPkcs12FromFile(
        $CertificatePfxPath,
        $CertificatePassword)
    try {
        [System.IO.File]::WriteAllBytes(
            $cerOutPath,
            $pfxCert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
    }
    finally {
        $pfxCert.Dispose()
    }
}
else {
    $tempPfxPath = Join-Path $releaseRoot 'temp-signing.pfx'
    $tempPassword = [Guid]::NewGuid().ToString('N')
    $securePassword = ConvertTo-SecureString -String $tempPassword -AsPlainText -Force
    $cert = New-SelfSignedCertificate `
        -Type Custom `
        -Subject $Publisher `
        -KeyUsage DigitalSignature `
        -FriendlyName 'AgentHere Release Signing' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -NotAfter (Get-Date).AddYears(10)

    try {
        Export-Certificate -Cert $cert -FilePath $cerOutPath -Force | Out-Null
        Export-PfxCertificate -Cert $cert -FilePath $tempPfxPath -Password $securePassword -Force | Out-Null

        & $signTool sign /fd SHA256 /f $tempPfxPath /p $tempPassword $msixOutPath | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE." }
    }
    finally {
        Remove-Item -LiteralPath $tempPfxPath -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "Staged self-contained release files and signed MSIX at: $stagingDir"

# 10. Compile Inno Setup installer
if ($SkipInstaller) {
    Write-Host 'Skipped Inno Setup compilation (-SkipInstaller).'
    return
}

$iscc = Find-InnoSetupCompiler
if ([string]::IsNullOrWhiteSpace($iscc)) {
    Write-Warning 'Inno Setup 6 (ISCC.exe) was not found. Install Inno Setup 6 (e.g. winget install JRSoftware.InnoSetup) to build the .exe installer.'
    return
}

& $iscc `
    "/DAppVersion=$normalizedVersion" `
    "/DAppPublisher=$PublisherDisplayName" `
    "/DStagingDir=$stagingDir" `
    "/DOutputDir=$releaseRoot" `
    "/DIconPath=$desktopIconPath" `
    $issScriptPath | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed with exit code $LASTEXITCODE." }

$installerExe = Join-Path $releaseRoot "AgentHere-Setup-$normalizedVersion-win-x64.exe"
Write-Host "Release installer created: $installerExe"
