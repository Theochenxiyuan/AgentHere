[CmdletBinding()]
param(
    [string]$Version = '1.0.0',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$Publisher = 'CN=TheoChen',
    [string]$PublisherDisplayName = 'TheoChen',
    [string]$CertificatePfxPath = '',
    [string]$CertificatePassword = '',
    # Extra installer signer thumbprints the app should trust (";" or "," separated), e.g. during a certificate rotation.
    [string]$AdditionalTrustedThumbprints = '',
    # Fail instead of falling back to a temporary self-signed certificate when no PFX is given.
    [switch]$RequireSigningCertificate,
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
$checksumsPath = Join-Path $releaseRoot 'SHA256SUMS.txt'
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

function Read-PfxCertificate {
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Password
    )

    $loaderType = 'System.Security.Cryptography.X509Certificates.X509CertificateLoader' -as [type]
    if ($loaderType) {
        return $loaderType::LoadPkcs12FromFile($Path, $Password)
    }

    return New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(
        $Path,
        $Password,
        [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
}

function ConvertTo-TrustedThumbprintList {
    param([string[]]$Values)

    $result = New-Object System.Collections.Generic.List[string]
    foreach ($value in $Values) {
        if ([string]::IsNullOrWhiteSpace($value)) {
            continue
        }

        foreach ($entry in ($value -split '[;,\r\n]+')) {
            $compact = ($entry -replace '[\s:\u200E]', '').ToUpperInvariant()
            if ($compact.Length -eq 0) {
                continue
            }

            if ($compact -notmatch '^[0-9A-F]{40}$') {
                throw "Trusted thumbprint '$entry' is not a 40-character SHA-1 hex string."
            }

            if (!$result.Contains($compact)) {
                $result.Add($compact)
            }
        }
    }

    return $result.ToArray()
}

function Invoke-SignTool {
    param(
        [Parameter(Mandatory)][string]$SignToolPath,
        [Parameter(Mandatory)][string]$PfxPath,
        [string]$Password,
        [Parameter(Mandatory)][string]$TargetPath
    )

    $signArgs = @('sign', '/fd', 'SHA256', '/f', $PfxPath)
    if (![string]::IsNullOrWhiteSpace($Password)) {
        $signArgs += @('/p', $Password)
    }
    $signArgs += $TargetPath
    & $SignToolPath @signArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "signtool failed for '$TargetPath' with exit code $LASTEXITCODE." }
}

Write-Host "Packaging AgentHere v$normalizedVersion ($Configuration)..."

$signTool = Find-WindowsSdkTool -ToolName 'signtool.exe'
$makeAppx = Find-WindowsSdkTool -ToolName 'makeappx.exe'
New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null

# 1. Resolve the signing certificate first: its thumbprint is compiled into the app for update verification.
$temporaryCertificate = $null
$signingPfxPath = $null
$signingPassword = $null
if (![string]::IsNullOrWhiteSpace($CertificatePfxPath)) {
    if (!(Test-Path -LiteralPath $CertificatePfxPath -PathType Leaf)) {
        throw "Certificate PFX not found: $CertificatePfxPath"
    }

    $signingPfxPath = (Resolve-Path -LiteralPath $CertificatePfxPath).Path
    $signingPassword = $CertificatePassword
}
elseif ($RequireSigningCertificate) {
    throw 'A signing certificate is required (-CertificatePfxPath) but none was provided.'
}
else {
    Write-Warning 'No signing certificate provided; using a temporary self-signed certificate for this local build.'
    $signingPfxPath = Join-Path $releaseRoot 'temp-signing.pfx'
    $signingPassword = [Guid]::NewGuid().ToString('N')
    $temporaryCertificate = New-SelfSignedCertificate `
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
    $securePassword = ConvertTo-SecureString -String $signingPassword -AsPlainText -Force
    Export-PfxCertificate -Cert $temporaryCertificate -FilePath $signingPfxPath -Password $securePassword -Force | Out-Null
}

try {
    $signingCertificate = Read-PfxCertificate -Path $signingPfxPath -Password $signingPassword
    try {
        $signerThumbprint = $signingCertificate.Thumbprint.ToUpperInvariant()
        $signerCertificateBytes = $signingCertificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
        if ($signingCertificate.Subject -ne $Publisher) {
            Write-Warning "Signing certificate subject '$($signingCertificate.Subject)' differs from publisher '$Publisher'."
        }
    }
    finally {
        $signingCertificate.Dispose()
    }

    $trustedThumbprints = ConvertTo-TrustedThumbprintList -Values @($signerThumbprint, $AdditionalTrustedThumbprints)
    # MSBuild treats a bare ";" in -p values as a property separator.
    $trustedThumbprintsProperty = $trustedThumbprints -join '%3B'
    Write-Host "Signing certificate thumbprint: $signerThumbprint"
    Write-Host "Trusted update signers: $($trustedThumbprints -join ', ')"

    # 2. Generate desktop app icon before build/publish
    & $iconScript -Path $desktopIconPath -Size 128 -Format Ico

    # 3. Run unit tests
    if (!$SkipTests) {
        & $dotnetCommand test $solutionPath --configuration $Configuration `
            "-p:Version=$normalizedVersion" `
            "-p:AssemblyVersion=$version4" `
            "-p:FileVersion=$version4"
        if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE." }
    }

    # 4. Build native C++ ExplorerCommand DLL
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

    # 5. Prepare clean staging directory
    if (Test-Path -LiteralPath $stagingDir) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force
    }
    if (Test-Path -LiteralPath $msixWorkDir) {
        Remove-Item -LiteralPath $msixWorkDir -Recurse -Force
    }
    if (Test-Path -LiteralPath $checksumsPath) {
        Remove-Item -LiteralPath $checksumsPath -Force
    }
    New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $stagingDir 'Assets') -Force | Out-Null

    # 6. Publish self-contained Desktop + Shim into staging directory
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
        "-p:UpdateSignerThumbprints=$trustedThumbprintsProperty" `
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

    # 7. Stage native ExplorerCommand files & MSIX visual assets
    Copy-Item -LiteralPath $nativeDllPath -Destination $stagingDir -Force
    Copy-Item -LiteralPath $nativeIconPath -Destination $stagingDir -Force
    & $iconScript -Path (Join-Path $stagingDir 'Assets\Square44x44Logo.png') -Size 44 -Format Png
    & $iconScript -Path (Join-Path $stagingDir 'Assets\Square150x150Logo.png') -Size 150 -Format Png
    & $iconScript -Path (Join-Path $stagingDir 'Assets\StoreLogo.png') -Size 50 -Format Png

    # 8. Write version-synced AppxManifest.xml
    [xml]$manifestXml = Get-Content -LiteralPath $manifestSource -Encoding UTF8
    $manifestXml.Package.Identity.Name = 'AgentHere'
    $manifestXml.Package.Identity.Publisher = $Publisher
    $manifestXml.Package.Identity.Version = $version4
    $manifestXml.Package.Properties.PublisherDisplayName = $PublisherDisplayName
    $stagedManifestPath = Join-Path $stagingDir 'AppxManifest.xml'
    $manifestXml.Save($stagedManifestPath)

    # 9. Build minimal Sparse MSIX (manifest + assets + apphost + ExplorerCommand.dll)
    New-Item -ItemType Directory -Path (Join-Path $msixWorkDir 'Assets') -Force | Out-Null
    Copy-Item -LiteralPath $stagedManifestPath -Destination (Join-Path $msixWorkDir 'AppxManifest.xml') -Force
    Copy-Item -Path (Join-Path $stagingDir 'Assets\*') -Destination (Join-Path $msixWorkDir 'Assets') -Force
    Copy-Item -LiteralPath (Join-Path $stagingDir 'AgentHere.Desktop.exe') -Destination $msixWorkDir -Force
    Copy-Item -LiteralPath (Join-Path $stagingDir 'AgentHere.ExplorerCommand.dll') -Destination $msixWorkDir -Force

    & $makeAppx pack /d $msixWorkDir /p $msixOutPath /o | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed with exit code $LASTEXITCODE." }
    Remove-Item -LiteralPath $msixWorkDir -Recurse -Force

    # 10. Sign Sparse MSIX and export public .cer for installer
    Invoke-SignTool -SignToolPath $signTool -PfxPath $signingPfxPath -Password $signingPassword -TargetPath $msixOutPath
    [System.IO.File]::WriteAllBytes($cerOutPath, $signerCertificateBytes)

    Write-Host "Staged self-contained release files and signed MSIX at: $stagingDir"

    # 11. Compile Inno Setup installer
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
        "/DCertificateSubject=$Publisher" `
        "/DSignerThumbprint=$signerThumbprint" `
        "/DStagingDir=$stagingDir" `
        "/DOutputDir=$releaseRoot" `
        "/DIconPath=$desktopIconPath" `
        $issScriptPath | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed with exit code $LASTEXITCODE." }

    # 12. Sign the installer with the same certificate, then publish checksums of the signed file
    $installerName = "AgentHere-Setup-$normalizedVersion-win-x64.exe"
    $installerExe = Join-Path $releaseRoot $installerName
    Invoke-SignTool -SignToolPath $signTool -PfxPath $signingPfxPath -Password $signingPassword -TargetPath $installerExe

    $installerHash = (Get-FileHash -LiteralPath $installerExe -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText(
        $checksumsPath,
        "$installerHash  $installerName`n",
        (New-Object System.Text.UTF8Encoding($false)))

    Write-Host "Release installer created: $installerExe"
    Write-Host "Checksums written: $checksumsPath"
}
finally {
    if ($temporaryCertificate) {
        Remove-Item -LiteralPath $signingPfxPath -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($temporaryCertificate.Thumbprint)" -Force -ErrorAction SilentlyContinue
    }
}
