using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace AgentHere.Desktop.Shell;

internal enum ExplorerIntegrationState
{
    Registered,
    PathMismatch,
    NotRegistered,
    MissingPackageFiles,
}

internal sealed record ExplorerIntegrationStatus(
    ExplorerIntegrationState State,
    string CurrentDirectory,
    string? RegisteredPath,
    bool CanRepair,
    bool IsDeveloperModeOrSideloadEnabled,
    string? PackageFullName);

internal sealed record ExplorerIntegrationRepairResult(
    bool Success,
    string? ErrorCode,
    string? ErrorDetail,
    bool RequiresDetachedRepair = false);

internal sealed record ExplorerIntegrationProgress(
    int Percentage);

internal static partial class ExplorerIntegrationService
{
    private const int HResultDevModeRequired = unchecked((int)0x80073CFF);
    private const int HResultSideloadBlocked = unchecked((int)0x80073D10);
    private const int HResultPolicyBlocked = unchecked((int)0x80073CFD);
    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    private static readonly string[] PackageNames =
    [
        "AgentHere",
        "AgentHere.Development",
    ];

    private static readonly string[] RemovablePackageNames =
    [
        "AgentHere",
        "AgentHere.Development",
        "ExplorerAiLauncher",
        "ExplorerAiLauncher.Development",
    ];

    public static ExplorerIntegrationStatus Inspect()
    {
        var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
        var msixPath = Path.Combine(currentDir, "AgentHere.msix");
        var manifestPath = Path.Combine(currentDir, "AppxManifest.xml");
        var dllPath = Path.Combine(currentDir, "AgentHere.ExplorerCommand.dll");
        var canRepair = File.Exists(dllPath) && (File.Exists(msixPath) || File.Exists(manifestPath));
        var devModeEnabled = IsDeveloperModeOrSideloadEnabled();

        Package? matchedPackage = null;
        try
        {
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUser(string.Empty))
            {
                if (PackageNames.Contains(package.Id.Name, StringComparer.OrdinalIgnoreCase))
                {
                    matchedPackage = package;
                    break;
                }
            }
        }
        catch (Exception)
        {
        }

        if (matchedPackage is null)
        {
            return new ExplorerIntegrationStatus(
                State: canRepair
                    ? ExplorerIntegrationState.NotRegistered
                    : ExplorerIntegrationState.MissingPackageFiles,
                CurrentDirectory: currentDir,
                RegisteredPath: null,
                CanRepair: canRepair,
                IsDeveloperModeOrSideloadEnabled: devModeEnabled,
                PackageFullName: null);
        }

        var registeredPath = TryGetPackageLocation(matchedPackage);
        var pathsMatch = !string.IsNullOrWhiteSpace(registeredPath) &&
            string.Equals(
                NormalizeDirectory(registeredPath),
                currentDir,
                StringComparison.OrdinalIgnoreCase);

        if (pathsMatch && canRepair)
        {
            return new ExplorerIntegrationStatus(
                State: ExplorerIntegrationState.Registered,
                CurrentDirectory: currentDir,
                RegisteredPath: registeredPath,
                CanRepair: canRepair,
                IsDeveloperModeOrSideloadEnabled: devModeEnabled,
                PackageFullName: matchedPackage.Id.FullName);
        }

        return new ExplorerIntegrationStatus(
            State: canRepair
                ? ExplorerIntegrationState.PathMismatch
                : ExplorerIntegrationState.MissingPackageFiles,
            CurrentDirectory: currentDir,
            RegisteredPath: registeredPath,
            CanRepair: canRepair,
            IsDeveloperModeOrSideloadEnabled: devModeEnabled,
            PackageFullName: matchedPackage.Id.FullName);
    }

    public static async Task<ExplorerIntegrationRepairResult> RepairAsync(
        bool allowInProcessPackageRemoval = true,
        IProgress<ExplorerIntegrationProgress>? progress = null)
    {
        return await Task.Run(async () =>
        {
            var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
            var msixPath = Path.Combine(currentDir, "AgentHere.msix");
            var manifestPath = Path.Combine(currentDir, "AppxManifest.xml");
            var dllPath = Path.Combine(currentDir, "AgentHere.ExplorerCommand.dll");
            var hasMsix = File.Exists(msixPath);
            var hasManifest = File.Exists(manifestPath);
            if (!File.Exists(dllPath) || (!hasMsix && !hasManifest))
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "missing-files",
                    ErrorDetail: null);
            }

            if (!hasMsix && !IsDeveloperModeOrSideloadEnabled())
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "dev-mode-required",
                    ErrorDetail: null);
            }

            try
            {
                var manager = new PackageManager();
                var existing = FindRemovablePackages(manager);
                var needsCleanRemoval = RequiresCleanRemoval(existing, currentDir);

                if (!needsCleanRemoval)
                {
                    var inPlaceResult = await RegisterInPlaceAsync(
                        manager,
                        currentDir,
                        msixPath,
                        manifestPath,
                        hasMsix,
                        progress);
                    if (inPlaceResult.Success ||
                        string.Equals(inPlaceResult.ErrorCode, "dev-mode-required", StringComparison.Ordinal))
                    {
                        if (inPlaceResult.Success)
                        {
                            NotifyShellAssociationChanged();
                        }

                        return inPlaceResult;
                    }

                    if (!allowInProcessPackageRemoval)
                    {
                        return new ExplorerIntegrationRepairResult(
                            Success: false,
                            ErrorCode: "detached-repair-required",
                            ErrorDetail: inPlaceResult.ErrorDetail,
                            RequiresDetachedRepair: true);
                    }
                }
                else if (!allowInProcessPackageRemoval)
                {
                    return new ExplorerIntegrationRepairResult(
                        Success: false,
                        ErrorCode: "detached-repair-required",
                        ErrorDetail: null,
                        RequiresDetachedRepair: true);
                }

                var removeError = await RemoveExistingPackagesAsync(manager, existing);
                if (removeError is not null)
                {
                    return removeError;
                }

                var cleanInstallResult = await RegisterInPlaceAsync(
                    manager,
                    currentDir,
                    msixPath,
                    manifestPath,
                    hasMsix,
                    progress);
                if (cleanInstallResult.Success)
                {
                    NotifyShellAssociationChanged();
                }

                return cleanInstallResult;
            }
            catch (Exception exception)
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "exception",
                    ErrorDetail: exception.Message);
            }
        });
    }

    public static bool TryLaunchDetachedRepair(out string? errorDetail)
    {
        errorDetail = null;
        try
        {
            var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
            var msixPath = Path.Combine(currentDir, "AgentHere.msix");
            var manifestPath = Path.Combine(currentDir, "AppxManifest.xml");
            var hasMsix = File.Exists(msixPath);
            var packageSource = hasMsix ? msixPath : manifestPath;
            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                processPath = Path.Combine(currentDir, "AgentHere.Desktop.exe");
            }

            var repairDir = Path.Combine(Path.GetTempPath(), "AgentHere", "repair");
            Directory.CreateDirectory(repairDir);

            var id = Guid.NewGuid().ToString("N");
            var scriptPath = Path.Combine(repairDir, $"repair-{id}.ps1");
            var resultPath = Path.Combine(repairDir, $"repair-result-{id}.txt");

            var script = BuildDetachedRepairScript(
                targetPid: Environment.ProcessId,
                processPath: processPath,
                currentDir: currentDir,
                packageSource: packageSource,
                useMsix: hasMsix,
                resultPath: resultPath);

            // PowerShell 5.1 requires UTF-8 BOM to decode non-ASCII paths reliably.
            File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var powershellPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(powershellPath))
            {
                powershellPath = "powershell.exe";
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = powershellPath,
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch (Exception exception)
        {
            errorDetail = exception.Message;
            return false;
        }
    }

    public static ExplorerIntegrationRepairResult? TryConsumeDetachedRepairResult(string? resultPath)
    {
        if (string.IsNullOrWhiteSpace(resultPath) || !File.Exists(resultPath))
        {
            return null;
        }

        string raw;
        try
        {
            raw = File.ReadAllText(resultPath, Encoding.UTF8).Trim();
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            try
            {
                File.Delete(resultPath);
            }
            catch (Exception)
            {
            }
        }

        if (string.Equals(raw, "ok", StringComparison.OrdinalIgnoreCase))
        {
            NotifyShellAssociationChanged();
            return new ExplorerIntegrationRepairResult(true, null, null);
        }

        if (raw.StartsWith("dev-mode-required", StringComparison.OrdinalIgnoreCase))
        {
            return new ExplorerIntegrationRepairResult(false, "dev-mode-required", null);
        }

        const string errorPrefix = "error:";
        var detail = raw.StartsWith(errorPrefix, StringComparison.OrdinalIgnoreCase)
            ? raw[errorPrefix.Length..].Trim()
            : raw;
        return new ExplorerIntegrationRepairResult(false, "register-failed", detail);
    }

    public static async Task<ExplorerIntegrationRepairResult> UnregisterAsync()
    {
        return await Task.Run(async () =>
        {
            try
            {
                var manager = new PackageManager();
                var existing = FindRemovablePackages(manager);
                var removeError = await RemoveExistingPackagesAsync(manager, existing);
                return removeError ?? new ExplorerIntegrationRepairResult(true, null, null);
            }
            catch (Exception exception)
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "exception",
                    ErrorDetail: exception.Message);
            }
        });
    }

    private static Package[] FindRemovablePackages(PackageManager manager)
    {
        return manager.FindPackagesForUser(string.Empty)
            .Where(p => RemovablePackageNames.Contains(p.Id.Name, StringComparer.OrdinalIgnoreCase))
            .ToArray();
    }

    private static bool RequiresCleanRemoval(Package[] existing, string currentDir)
    {
        if (existing.Length == 0)
        {
            return false;
        }

        foreach (var pkg in existing)
        {
            if (!string.Equals(pkg.Id.Name, "AgentHere", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var registeredPath = TryGetPackageLocation(pkg);
            if (string.IsNullOrWhiteSpace(registeredPath) ||
                !string.Equals(NormalizeDirectory(registeredPath), currentDir, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<ExplorerIntegrationRepairResult> RegisterInPlaceAsync(
        PackageManager manager,
        string currentDir,
        string msixPath,
        string manifestPath,
        bool hasMsix,
        IProgress<ExplorerIntegrationProgress>? progress)
    {
        var operation = hasMsix
            ? manager.AddPackageByUriAsync(
                new Uri(msixPath),
                new AddPackageOptions
                {
                    ExternalLocationUri = new Uri(currentDir),
                    ForceUpdateFromAnyVersion = true,
                    ForceAppShutdown = false,
                    ForceTargetAppShutdown = false,
                })
            : manager.RegisterPackageByUriAsync(
                new Uri(manifestPath),
                new RegisterPackageOptions
                {
                    ExternalLocationUri = new Uri(currentDir),
                    ForceUpdateFromAnyVersion = true,
                    ForceAppShutdown = false,
                    ForceTargetAppShutdown = false,
                });

        if (progress is not null)
        {
            var lastReported = -1;
            operation.Progress = (_, info) =>
            {
                var percent = Math.Clamp((int)info.percentage, 0, 100);
                if (percent != lastReported)
                {
                    lastReported = percent;
                    progress.Report(new ExplorerIntegrationProgress(percent));
                }
            };
        }

        var deployResult = await operation.AsTask();
        if (deployResult.ExtendedErrorCode is not null &&
            deployResult.ExtendedErrorCode.HResult != 0)
        {
            var hr = deployResult.ExtendedErrorCode.HResult;
            if (hr is HResultDevModeRequired or HResultSideloadBlocked or HResultPolicyBlocked)
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "dev-mode-required",
                    ErrorDetail: null);
            }

            return new ExplorerIntegrationRepairResult(
                Success: false,
                ErrorCode: "register-failed",
                ErrorDetail: string.IsNullOrWhiteSpace(deployResult.ErrorText)
                    ? deployResult.ExtendedErrorCode.Message
                    : deployResult.ErrorText);
        }

        return new ExplorerIntegrationRepairResult(true, null, null);
    }

    private static async Task<ExplorerIntegrationRepairResult?> RemoveExistingPackagesAsync(
        PackageManager manager,
        Package[] existing)
    {
        foreach (var pkg in existing)
        {
            var removeResult = await manager.RemovePackageAsync(pkg.Id.FullName).AsTask();
            if (removeResult.ExtendedErrorCode is not null &&
                removeResult.ExtendedErrorCode.HResult != 0)
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "remove-failed",
                    ErrorDetail: string.IsNullOrWhiteSpace(removeResult.ErrorText)
                        ? removeResult.ExtendedErrorCode.Message
                        : removeResult.ErrorText);
            }
        }

        return null;
    }

    private static string BuildDetachedRepairScript(
        int targetPid,
        string processPath,
        string currentDir,
        string packageSource,
        bool useMsix,
        string resultPath)
    {
        static string PsQuote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$targetPid = {targetPid}");
        sb.AppendLine($"$processPath = {PsQuote(processPath)}");
        sb.AppendLine($"$currentDir = {PsQuote(currentDir)}");
        sb.AppendLine($"$packageSource = {PsQuote(packageSource)}");
        sb.AppendLine($"$useMsix = {(useMsix ? "$true" : "$false")}");
        sb.AppendLine($"$resultPath = {PsQuote(resultPath)}");
        sb.AppendLine("$scriptPath = $MyInvocation.MyCommand.Path");
        sb.AppendLine("$removableNames = @('AgentHere', 'AgentHere.Development', 'ExplorerAiLauncher', 'ExplorerAiLauncher.Development')");
        sb.AppendLine();
        sb.AppendLine("try {");
        sb.AppendLine("    try {");
        sb.AppendLine("        $proc = Get-Process -Id $targetPid -ErrorAction SilentlyContinue");
        sb.AppendLine("        if ($proc) { $proc.WaitForExit(15000) | Out-Null }");
        sb.AppendLine("    } catch { }");
        sb.AppendLine("    Start-Sleep -Milliseconds 250");
        sb.AppendLine();
        sb.AppendLine("    $existing = Get-AppxPackage | Where-Object { $removableNames -contains $_.Name }");
        sb.AppendLine("    foreach ($pkg in $existing) {");
        sb.AppendLine("        Remove-AppxPackage -Package $pkg.PackageFullName");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    if ($useMsix) {");
        sb.AppendLine("        Add-AppxPackage -Path $packageSource -ExternalLocation $currentDir -ForceUpdateFromAnyVersion -ForceApplicationShutdown");
        sb.AppendLine("    } else {");
        sb.AppendLine("        Add-AppxPackage -Register $packageSource -ExternalLocation $currentDir -ForceUpdateFromAnyVersion -ForceApplicationShutdown");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    Set-Content -LiteralPath $resultPath -Value 'ok' -Encoding UTF8");
        sb.AppendLine("}");
        sb.AppendLine("catch {");
        sb.AppendLine("    $msg = $_.Exception.Message");
        sb.AppendLine("    if ([string]::IsNullOrWhiteSpace($msg)) { $msg = $_.ToString() }");
        sb.AppendLine("    $msg = ($msg -replace \"[\\r\\n]+\", ' ').Trim()");
        sb.AppendLine("    if ($msg -match '0x80073CFF|0x80073D10|0x80073CFD') {");
        sb.AppendLine("        Set-Content -LiteralPath $resultPath -Value 'dev-mode-required' -Encoding UTF8");
        sb.AppendLine("    } else {");
        sb.AppendLine("        Set-Content -LiteralPath $resultPath -Value \"error:$msg\" -Encoding UTF8");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine("finally {");
        sb.AppendLine("    if (Test-Path -LiteralPath $processPath -PathType Leaf) {");
        sb.AppendLine("        $relaunchArgs = @('--background', '--open-settings=general', ('--explorer-repair-result=\"' + $resultPath + '\"'))");
        sb.AppendLine("        Start-Process -FilePath $processPath -ArgumentList $relaunchArgs | Out-Null");
        sb.AppendLine("    }");
        sb.AppendLine("    Remove-Item -LiteralPath $scriptPath -Force -ErrorAction SilentlyContinue");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void NotifyShellAssociationChanged()
    {
        try
        {
            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception)
        {
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static Task RestartExplorerAsync()
    {
        return Task.Run(async () =>
        {
            var explorers = Process.GetProcessesByName("explorer");
            foreach (var process in explorers)
            {
                try
                {
                    process.Kill(entireProcessTree: false);
                }
                catch (Exception)
                {
                }
                finally
                {
                    process.Dispose();
                }
            }

            await Task.Delay(900);

            var running = Process.GetProcessesByName("explorer");
            var alreadyRestarted = running.Length > 0;
            foreach (var process in running)
            {
                process.Dispose();
            }

            if (!alreadyRestarted)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    UseShellExecute = true,
                });
            }
        });
    }

    private static bool IsDeveloperModeOrSideloadEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock",
                writable: false);
            if (key is null)
            {
                return false;
            }

            var devLicense = key.GetValue("AllowDevelopmentWithoutDevLicense") as int?;
            var allTrusted = key.GetValue("AllowAllTrustedApps") as int?;
            return devLicense == 1 || allTrusted == 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? TryGetPackageLocation(Package package)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(package.EffectiveExternalPath))
            {
                return package.EffectiveExternalPath;
            }
        }
        catch (Exception)
        {
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(package.EffectivePath))
            {
                return package.EffectivePath;
            }
        }
        catch (Exception)
        {
        }

        try
        {
            return package.InstalledPath;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string NormalizeDirectory(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }
}
