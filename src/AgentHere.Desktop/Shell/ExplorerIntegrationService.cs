using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Activation;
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

internal enum ExplorerIntegrationAction
{
    Register = 0,
    Unregister = 1,
}

internal sealed record ExplorerIntegrationStatus(
    ExplorerIntegrationState State,
    ExplorerIntegrationMode ActiveMode,
    bool SupportsSparsePackage,
    bool IsWindowsClassicMenuEnabled,
    bool HasBothModesRegistered,
    bool HasAnyRegistration,
    string CurrentDirectory,
    string? RegisteredPath,
    bool CanRepair,
    bool CanRegisterSparse,
    bool CanRegisterClassic,
    bool IsDeveloperModeOrSideloadEnabled,
    string? PackageFullName);

internal sealed record ExplorerIntegrationRepairResult(
    bool Success,
    string? ErrorCode,
    string? ErrorDetail,
    bool RequiresDetachedRepair = false,
    ExplorerIntegrationMode? AppliedMode = null,
    bool UsedClassicFallback = false,
    ExplorerIntegrationAction Action = ExplorerIntegrationAction.Register);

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

    public static bool SupportsSparsePackage() =>
        ExplorerIntegrationPolicy.SupportsSparsePackage(Environment.OSVersion.Version);

    public static ExplorerIntegrationStatus Inspect()
    {
        var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
        var msixPath = Path.Combine(currentDir, "AgentHere.msix");
        var manifestPath = Path.Combine(currentDir, "AppxManifest.xml");
        var dllPath = Path.Combine(currentDir, "AgentHere.ExplorerCommand.dll");
        var iconPath = Path.Combine(currentDir, "AgentHere.ico");

        var supportsSparse = SupportsSparsePackage();
        var isClassicMenuEnabled = supportsSparse && ClassicExplorerIntegration.IsWindows11ClassicMenuOverrideEnabled();
        var hasDll = File.Exists(dllPath);
        var hasIcon = File.Exists(iconPath);
        var canRegisterClassic = hasDll && hasIcon;
        var canRegisterSparse = supportsSparse && hasDll && (File.Exists(msixPath) || File.Exists(manifestPath));
        var devModeEnabled = supportsSparse && IsDeveloperModeOrSideloadEnabled();

        var matchedPackage = supportsSparse ? FindActivePackage() : null;
        var classicStatus = ClassicExplorerIntegration.Inspect();
        var hasSparse = matchedPackage is not null;
        var hasClassic = classicStatus.IsRegistered;

        if (hasSparse && hasClassic)
        {
            var preferredMode = ExplorerIntegrationPolicy.ResolvePreferredMode(
                supportsSparsePackage: supportsSparse,
                isWindowsClassicMenuEnabled: isClassicMenuEnabled);
            var canRepairPreferred = preferredMode == ExplorerIntegrationMode.ClassicRegistry
                ? canRegisterClassic
                : canRegisterSparse;
            var registeredPath = preferredMode == ExplorerIntegrationMode.ClassicRegistry
                ? classicStatus.RegisteredDirectory
                : TryGetPackageLocation(matchedPackage!);

            return new ExplorerIntegrationStatus(
                State: canRepairPreferred
                    ? ExplorerIntegrationState.PathMismatch
                    : ExplorerIntegrationState.MissingPackageFiles,
                ActiveMode: preferredMode,
                SupportsSparsePackage: supportsSparse,
                IsWindowsClassicMenuEnabled: isClassicMenuEnabled,
                HasBothModesRegistered: true,
                HasAnyRegistration: true,
                CurrentDirectory: currentDir,
                RegisteredPath: registeredPath,
                CanRepair: canRegisterClassic || canRegisterSparse,
                CanRegisterSparse: canRegisterSparse,
                CanRegisterClassic: canRegisterClassic,
                IsDeveloperModeOrSideloadEnabled: devModeEnabled,
                PackageFullName: matchedPackage!.Id.FullName);
        }

        if (hasSparse)
        {
            var registeredPath = TryGetPackageLocation(matchedPackage!);
            var pathsMatch = !string.IsNullOrWhiteSpace(registeredPath) &&
                PathsMatch(registeredPath, currentDir);

            return new ExplorerIntegrationStatus(
                State: pathsMatch && canRegisterSparse
                    ? ExplorerIntegrationState.Registered
                    : canRegisterSparse
                        ? ExplorerIntegrationState.PathMismatch
                        : ExplorerIntegrationState.MissingPackageFiles,
                ActiveMode: ExplorerIntegrationMode.SparsePackage,
                SupportsSparsePackage: supportsSparse,
                IsWindowsClassicMenuEnabled: isClassicMenuEnabled,
                HasBothModesRegistered: false,
                HasAnyRegistration: true,
                CurrentDirectory: currentDir,
                RegisteredPath: registeredPath,
                CanRepair: canRegisterSparse,
                CanRegisterSparse: canRegisterSparse,
                CanRegisterClassic: canRegisterClassic,
                IsDeveloperModeOrSideloadEnabled: devModeEnabled,
                PackageFullName: matchedPackage!.Id.FullName);
        }

        if (hasClassic)
        {
            var registeredPath = classicStatus.RegisteredDirectory;
            var pathsMatch = classicStatus.IsComplete &&
                !string.IsNullOrWhiteSpace(registeredPath) &&
                PathsMatch(registeredPath, currentDir);

            return new ExplorerIntegrationStatus(
                State: pathsMatch && canRegisterClassic
                    ? ExplorerIntegrationState.Registered
                    : canRegisterClassic
                        ? ExplorerIntegrationState.PathMismatch
                        : ExplorerIntegrationState.MissingPackageFiles,
                ActiveMode: ExplorerIntegrationMode.ClassicRegistry,
                SupportsSparsePackage: supportsSparse,
                IsWindowsClassicMenuEnabled: isClassicMenuEnabled,
                HasBothModesRegistered: false,
                HasAnyRegistration: true,
                CurrentDirectory: currentDir,
                RegisteredPath: registeredPath,
                CanRepair: canRegisterClassic,
                CanRegisterSparse: canRegisterSparse,
                CanRegisterClassic: canRegisterClassic,
                IsDeveloperModeOrSideloadEnabled: devModeEnabled,
                PackageFullName: null);
        }

        var defaultMode = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: supportsSparse,
            isWindowsClassicMenuEnabled: isClassicMenuEnabled);
        var effectiveMode = defaultMode == ExplorerIntegrationMode.SparsePackage && !canRegisterSparse && canRegisterClassic
            ? ExplorerIntegrationMode.ClassicRegistry
            : defaultMode;
        var canRepairAny = canRegisterClassic || canRegisterSparse;

        return new ExplorerIntegrationStatus(
            State: canRepairAny
                ? ExplorerIntegrationState.NotRegistered
                : ExplorerIntegrationState.MissingPackageFiles,
            ActiveMode: effectiveMode,
            SupportsSparsePackage: supportsSparse,
            IsWindowsClassicMenuEnabled: isClassicMenuEnabled,
            HasBothModesRegistered: false,
            HasAnyRegistration: false,
            CurrentDirectory: currentDir,
            RegisteredPath: null,
            CanRepair: canRepairAny,
            CanRegisterSparse: canRegisterSparse,
            CanRegisterClassic: canRegisterClassic,
            IsDeveloperModeOrSideloadEnabled: devModeEnabled,
            PackageFullName: null);
    }

    public static bool WillRepairRequireAppRestart(
        ExplorerIntegrationStatus status,
        ExplorerIntegrationMode targetMode)
    {
        if (!status.SupportsSparsePackage)
        {
            return false;
        }

        if (targetMode == ExplorerIntegrationMode.SparsePackage)
        {
            var hasMsix = File.Exists(Path.Combine(status.CurrentDirectory, "AgentHere.msix"));
            if (!status.CanRegisterSparse || (!hasMsix && !status.IsDeveloperModeOrSideloadEnabled))
            {
                return false;
            }
        }
        else if (!status.CanRegisterClassic)
        {
            return false;
        }

        bool hasRemovablePackage;
        bool requiresCleanRemoval;
        try
        {
            var existing = FindRemovablePackages(new PackageManager());
            hasRemovablePackage = existing.Length > 0;
            requiresCleanRemoval = hasRemovablePackage && RequiresCleanRemoval(existing, status.CurrentDirectory);
        }
        catch (Exception)
        {
            hasRemovablePackage = !string.IsNullOrWhiteSpace(status.PackageFullName);
            requiresCleanRemoval = hasRemovablePackage && status.State == ExplorerIntegrationState.PathMismatch;
        }

        return ExplorerIntegrationPolicy.WillModeSwitchRequireAppRestart(
            supportsSparsePackage: status.SupportsSparsePackage,
            targetMode: targetMode,
            hasRemovablePackage: hasRemovablePackage,
            requiresCleanRemoval: requiresCleanRemoval);
    }

    public static async Task<ExplorerIntegrationRepairResult> RepairAsync(
        ExplorerIntegrationMode? requestedMode = null,
        bool allowInProcessPackageRemoval = true,
        bool allowClassicFallback = false,
        IProgress<ExplorerIntegrationProgress>? progress = null)
    {
        return await Task.Run(async () =>
        {
            var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
            var msixPath = Path.Combine(currentDir, "AgentHere.msix");
            var manifestPath = Path.Combine(currentDir, "AppxManifest.xml");
            var dllPath = Path.Combine(currentDir, "AgentHere.ExplorerCommand.dll");
            var iconPath = Path.Combine(currentDir, "AgentHere.ico");

            var supportsSparse = SupportsSparsePackage();
            var isClassicMenuEnabled = supportsSparse && ClassicExplorerIntegration.IsWindows11ClassicMenuOverrideEnabled();
            var hasDll = File.Exists(dllPath);
            var hasIcon = File.Exists(iconPath);
            var hasMsix = File.Exists(msixPath);
            var hasManifest = File.Exists(manifestPath);
            var canRegisterClassic = hasDll && hasIcon;
            var canRegisterSparse = supportsSparse && hasDll && (hasMsix || hasManifest);

            var currentStatus = Inspect();
            ExplorerIntegrationMode? currentlyRegisteredMode =
                !currentStatus.HasBothModesRegistered &&
                currentStatus.State is ExplorerIntegrationState.Registered or ExplorerIntegrationState.PathMismatch
                    ? currentStatus.ActiveMode
                    : null;

            var targetMode = ExplorerIntegrationPolicy.ResolvePreferredMode(
                supportsSparsePackage: supportsSparse,
                isWindowsClassicMenuEnabled: isClassicMenuEnabled,
                currentlyRegisteredMode: currentlyRegisteredMode,
                requestedMode: requestedMode);

            if (targetMode == ExplorerIntegrationMode.ClassicRegistry)
            {
                return await RegisterClassicAsync(
                    currentDir,
                    supportsSparse,
                    canRegisterClassic,
                    allowInProcessPackageRemoval,
                    usedClassicFallback: false,
                    progress);
            }

            if (!canRegisterSparse)
            {
                if (allowClassicFallback && canRegisterClassic)
                {
                    return await RegisterClassicAsync(
                        currentDir,
                        supportsSparse,
                        canRegisterClassic,
                        allowInProcessPackageRemoval,
                        usedClassicFallback: true,
                        progress);
                }

                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "missing-files",
                    ErrorDetail: null);
            }

            if (!hasMsix && !IsDeveloperModeOrSideloadEnabled())
            {
                if (allowClassicFallback && canRegisterClassic)
                {
                    return await RegisterClassicAsync(
                        currentDir,
                        supportsSparse,
                        canRegisterClassic,
                        allowInProcessPackageRemoval,
                        usedClassicFallback: true,
                        progress);
                }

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
                    if (inPlaceResult.Success)
                    {
                        ClassicExplorerIntegration.Unregister();
                        CliAliasRegistration.Unregister();
                        NotifyShellAssociationChanged();
                        return inPlaceResult with { AppliedMode = ExplorerIntegrationMode.SparsePackage };
                    }

                    if (string.Equals(inPlaceResult.ErrorCode, "timeout", StringComparison.Ordinal))
                    {
                        return inPlaceResult;
                    }

                    if (string.Equals(inPlaceResult.ErrorCode, "dev-mode-required", StringComparison.Ordinal))
                    {
                        if (allowClassicFallback && canRegisterClassic)
                        {
                            return await RegisterClassicAsync(
                                currentDir,
                                supportsSparse,
                                canRegisterClassic,
                                allowInProcessPackageRemoval,
                                usedClassicFallback: true,
                                progress);
                        }

                        return inPlaceResult;
                    }

                    if (!allowInProcessPackageRemoval)
                    {
                        return new ExplorerIntegrationRepairResult(
                            Success: false,
                            ErrorCode: "detached-repair-required",
                            ErrorDetail: inPlaceResult.ErrorDetail,
                            RequiresDetachedRepair: true,
                            AppliedMode: ExplorerIntegrationMode.SparsePackage);
                    }
                }
                else if (!allowInProcessPackageRemoval)
                {
                    return new ExplorerIntegrationRepairResult(
                        Success: false,
                        ErrorCode: "detached-repair-required",
                        ErrorDetail: null,
                        RequiresDetachedRepair: true,
                        AppliedMode: ExplorerIntegrationMode.SparsePackage);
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
                    ClassicExplorerIntegration.Unregister();
                    CliAliasRegistration.Unregister();
                    NotifyShellAssociationChanged();
                    return cleanInstallResult with { AppliedMode = ExplorerIntegrationMode.SparsePackage };
                }

                if (string.Equals(cleanInstallResult.ErrorCode, "dev-mode-required", StringComparison.Ordinal) &&
                    allowClassicFallback &&
                    canRegisterClassic)
                {
                    return await RegisterClassicAsync(
                        currentDir,
                        supportsSparse,
                        canRegisterClassic,
                        allowInProcessPackageRemoval,
                        usedClassicFallback: true,
                        progress);
                }

                return cleanInstallResult;
            }
            catch (Exception exception)
            {
                if (allowClassicFallback && canRegisterClassic)
                {
                    return await RegisterClassicAsync(
                        currentDir,
                        supportsSparse,
                        canRegisterClassic,
                        allowInProcessPackageRemoval,
                        usedClassicFallback: true,
                        progress);
                }

                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "exception",
                    ErrorDetail: exception.Message);
            }
        });
    }

    public static bool TryLaunchDetachedRepair(
        ExplorerIntegrationMode targetMode,
        out string? errorDetail)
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
                targetMode: targetMode,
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

    public static bool TryLaunchDetachedUnregister(out string? errorDetail)
    {
        errorDetail = null;
        try
        {
            var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                processPath = Path.Combine(currentDir, "AgentHere.Desktop.exe");
            }

            var repairDir = Path.Combine(Path.GetTempPath(), "AgentHere", "repair");
            Directory.CreateDirectory(repairDir);

            var id = Guid.NewGuid().ToString("N");
            var scriptPath = Path.Combine(repairDir, $"unregister-{id}.ps1");
            var resultPath = Path.Combine(repairDir, $"unregister-result-{id}.txt");

            var script = BuildDetachedUnregisterScript(
                targetPid: Environment.ProcessId,
                processPath: processPath,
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

        if (string.Equals(raw, "ok", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "ok:modern", StringComparison.OrdinalIgnoreCase))
        {
            ClassicExplorerIntegration.Unregister();
            CliAliasRegistration.Unregister();
            NotifyShellAssociationChanged();
            return new ExplorerIntegrationRepairResult(
                Success: true,
                ErrorCode: null,
                ErrorDetail: null,
                AppliedMode: ExplorerIntegrationMode.SparsePackage);
        }

        if (string.Equals(raw, "ok:classic", StringComparison.OrdinalIgnoreCase))
        {
            NotifyShellAssociationChanged();
            return new ExplorerIntegrationRepairResult(
                Success: true,
                ErrorCode: null,
                ErrorDetail: null,
                AppliedMode: ExplorerIntegrationMode.ClassicRegistry);
        }

        if (string.Equals(raw, "ok:unregistered", StringComparison.OrdinalIgnoreCase))
        {
            ClassicExplorerIntegration.Unregister();
            try
            {
                CliAliasRegistration.Sync(NormalizeDirectory(AppContext.BaseDirectory));
            }
            catch (Exception exception)
            {
                AppLogStore.WriteLog("cli-alias-sync-error.log", exception.ToString());
            }

            NotifyShellAssociationChanged();
            return new ExplorerIntegrationRepairResult(
                Success: true,
                ErrorCode: null,
                ErrorDetail: null,
                Action: ExplorerIntegrationAction.Unregister);
        }

        if (raw.StartsWith("dev-mode-required", StringComparison.OrdinalIgnoreCase))
        {
            return new ExplorerIntegrationRepairResult(false, "dev-mode-required", null);
        }

        const string unregisterErrorPrefix = "unregister-error:";
        if (raw.StartsWith(unregisterErrorPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var unregisterDetail = raw[unregisterErrorPrefix.Length..].Trim();
            return new ExplorerIntegrationRepairResult(
                Success: false,
                ErrorCode: "unregister-failed",
                ErrorDetail: unregisterDetail,
                Action: ExplorerIntegrationAction.Unregister);
        }

        const string errorPrefix = "error:";
        var detail = raw.StartsWith(errorPrefix, StringComparison.OrdinalIgnoreCase)
            ? raw[errorPrefix.Length..].Trim()
            : raw;
        return new ExplorerIntegrationRepairResult(false, "register-failed", detail);
    }

    public static void SyncCliAliasForCurrentDirectory()
    {
        var currentDir = NormalizeDirectory(AppContext.BaseDirectory);
        var status = Inspect();
        if (status.State == ExplorerIntegrationState.Registered &&
            status.ActiveMode == ExplorerIntegrationMode.SparsePackage)
        {
            CliAliasRegistration.Unregister();
            return;
        }

        CliAliasRegistration.Sync(currentDir);
    }

    public static async Task<ExplorerIntegrationRepairResult> RefreshIfRegisteredAsync()
    {
        var status = Inspect();
        if (!status.HasAnyRegistration)
        {
            try
            {
                SyncCliAliasForCurrentDirectory();
                return new ExplorerIntegrationRepairResult(true, null, null);
            }
            catch (Exception exception)
            {
                return new ExplorerIntegrationRepairResult(false, "exception", exception.Message);
            }
        }

        return await RepairAsync(
            requestedMode: null,
            allowInProcessPackageRemoval: true,
            allowClassicFallback: true);
    }

    public static async Task<ExplorerIntegrationRepairResult> UnregisterAsync(
        bool keepCliAlias = false,
        bool allowInProcessPackageRemoval = true)
    {
        return await Task.Run(async () =>
        {
            try
            {
                var currentDir = NormalizeDirectory(AppContext.BaseDirectory);

                if (SupportsSparsePackage())
                {
                    var manager = new PackageManager();
                    var existing = FindRemovablePackages(manager);
                    if (existing.Length > 0)
                    {
                        if (!allowInProcessPackageRemoval)
                        {
                            return new ExplorerIntegrationRepairResult(
                                Success: false,
                                ErrorCode: "detached-repair-required",
                                ErrorDetail: null,
                                RequiresDetachedRepair: true,
                                Action: ExplorerIntegrationAction.Unregister);
                        }

                        var removeError = await RemoveExistingPackagesAsync(manager, existing);
                        if (removeError is not null)
                        {
                            return removeError with { Action = ExplorerIntegrationAction.Unregister };
                        }
                    }
                }

                ClassicExplorerIntegration.Unregister();
                if (keepCliAlias)
                {
                    CliAliasRegistration.Sync(currentDir);
                }
                else
                {
                    CliAliasRegistration.Unregister();
                }

                NotifyShellAssociationChanged();
                return new ExplorerIntegrationRepairResult(
                    Success: true,
                    ErrorCode: null,
                    ErrorDetail: null,
                    Action: ExplorerIntegrationAction.Unregister);
            }
            catch (Exception exception)
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: "exception",
                    ErrorDetail: exception.Message,
                    Action: ExplorerIntegrationAction.Unregister);
            }
        });
    }

    private static async Task<ExplorerIntegrationRepairResult> RegisterClassicAsync(
        string currentDir,
        bool supportsSparse,
        bool canRegisterClassic,
        bool allowInProcessPackageRemoval,
        bool usedClassicFallback,
        IProgress<ExplorerIntegrationProgress>? progress)
    {
        if (!canRegisterClassic)
        {
            return new ExplorerIntegrationRepairResult(
                Success: false,
                ErrorCode: "missing-files",
                ErrorDetail: null);
        }

        try
        {
            progress?.Report(new ExplorerIntegrationProgress(25));

            if (supportsSparse)
            {
                var manager = new PackageManager();
                var existing = FindRemovablePackages(manager);
                if (existing.Length > 0)
                {
                    if (!allowInProcessPackageRemoval)
                    {
                        return new ExplorerIntegrationRepairResult(
                            Success: false,
                            ErrorCode: "detached-repair-required",
                            ErrorDetail: null,
                            RequiresDetachedRepair: true,
                            AppliedMode: ExplorerIntegrationMode.ClassicRegistry);
                    }

                    var removeError = await RemoveExistingPackagesAsync(manager, existing);
                    if (removeError is not null)
                    {
                        return removeError;
                    }
                }
            }

            progress?.Report(new ExplorerIntegrationProgress(70));
            ClassicExplorerIntegration.Register(currentDir);
            CliAliasRegistration.Sync(currentDir);
            NotifyShellAssociationChanged();
            progress?.Report(new ExplorerIntegrationProgress(100));

            return new ExplorerIntegrationRepairResult(
                Success: true,
                ErrorCode: null,
                ErrorDetail: null,
                AppliedMode: ExplorerIntegrationMode.ClassicRegistry,
                UsedClassicFallback: usedClassicFallback);
        }
        catch (Exception exception)
        {
            return new ExplorerIntegrationRepairResult(
                Success: false,
                ErrorCode: "exception",
                ErrorDetail: exception.Message);
        }
    }

    private static Package? FindActivePackage()
    {
        try
        {
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUser(string.Empty))
            {
                if (PackageNames.Contains(package.Id.Name, StringComparer.OrdinalIgnoreCase))
                {
                    return package;
                }
            }
        }
        catch (Exception)
        {
        }

        return null;
    }

    private static Package[] FindRemovablePackages(PackageManager manager)
    {
        try
        {
            return manager.FindPackagesForUser(string.Empty)
                .Where(p => RemovablePackageNames.Contains(p.Id.Name, StringComparer.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (Exception)
        {
            return [];
        }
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
            if (string.IsNullOrWhiteSpace(registeredPath) || !PathsMatch(registeredPath, currentDir))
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
        var baseline = SnapshotPackageAt(currentDir);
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
                    // Loose-manifest registration is rejected ("manifest not in package root") without this.
                    DeveloperMode = true,
                    ForceUpdateFromAnyVersion = true,
                    ForceAppShutdown = false,
                    ForceTargetAppShutdown = false,
                });

        var outcome = await PackageDeploymentAwaiter.WaitAsync(
            operation,
            hasMsix ? "add-package" : "register-manifest",
            isApplied: () => SnapshotPackageAt(currentDir) is { } current && current != baseline,
            progress);

        if (outcome.WaitOutcome == DeploymentWaitOutcome.TimedOut && SnapshotPackageAt(currentDir) is not null)
        {
            progress?.Report(new ExplorerIntegrationProgress(100));
            return new ExplorerIntegrationRepairResult(true, null, null);
        }

        if (outcome.Succeeded)
        {
            return new ExplorerIntegrationRepairResult(true, null, null);
        }

        if (outcome.HResult is HResultDevModeRequired or HResultSideloadBlocked or HResultPolicyBlocked)
        {
            return new ExplorerIntegrationRepairResult(
                Success: false,
                ErrorCode: "dev-mode-required",
                ErrorDetail: null);
        }

        return new ExplorerIntegrationRepairResult(
            Success: false,
            ErrorCode: outcome.WaitOutcome == DeploymentWaitOutcome.TimedOut ? "timeout" : "register-failed",
            ErrorDetail: DeploymentErrorFormatter.Describe(outcome.HResult, outcome.ErrorText));
    }

    private static async Task<ExplorerIntegrationRepairResult?> RemoveExistingPackagesAsync(
        PackageManager manager,
        Package[] existing)
    {
        foreach (var pkg in existing)
        {
            var fullName = pkg.Id.FullName;
            var outcome = await PackageDeploymentAwaiter.WaitAsync(
                manager.RemovePackageAsync(fullName),
                "remove-package",
                isApplied: () => !IsPackageInstalled(fullName));
            if (!outcome.Succeeded && IsPackageInstalled(fullName))
            {
                return new ExplorerIntegrationRepairResult(
                    Success: false,
                    ErrorCode: outcome.WaitOutcome == DeploymentWaitOutcome.TimedOut ? "timeout" : "remove-failed",
                    ErrorDetail: DeploymentErrorFormatter.Describe(outcome.HResult, outcome.ErrorText));
            }
        }

        return null;
    }

    private sealed record PackageSnapshot(string FullName, DateTimeOffset InstalledDate);

    private static PackageSnapshot? SnapshotPackageAt(string directory)
    {
        try
        {
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUser(string.Empty))
            {
                if (!PackageNames.Contains(package.Id.Name, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                var location = TryGetPackageLocation(package);
                if (string.IsNullOrWhiteSpace(location) ||
                    !PathsMatch(location, directory) ||
                    !package.Status.VerifyIsOK())
                {
                    continue;
                }

                return new PackageSnapshot(package.Id.FullName, package.InstalledDate);
            }
        }
        catch (Exception)
        {
        }

        return null;
    }

    private static bool IsPackageInstalled(string packageFullName)
    {
        try
        {
            return new PackageManager()
                .FindPackagesForUser(string.Empty)
                .Any(p => string.Equals(p.Id.FullName, packageFullName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            // Unknown state: report "still installed" so callers keep the stricter path.
            return true;
        }
    }

    private static string BuildDetachedRepairScript(
        int targetPid,
        string processPath,
        string currentDir,
        string packageSource,
        bool useMsix,
        ExplorerIntegrationMode targetMode,
        string resultPath)
    {
        static string PsQuote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

        var isClassic = targetMode == ExplorerIntegrationMode.ClassicRegistry;
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$targetPid = {targetPid}");
        sb.AppendLine($"$processPath = {PsQuote(processPath)}");
        sb.AppendLine($"$currentDir = {PsQuote(currentDir)}");
        sb.AppendLine($"$packageSource = {PsQuote(packageSource)}");
        sb.AppendLine($"$useMsix = {(useMsix ? "$true" : "$false")}");
        sb.AppendLine($"$isClassic = {(isClassic ? "$true" : "$false")}");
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
        sb.AppendLine("    if ($isClassic) {");
        sb.AppendLine("        $regProc = Start-Process -FilePath $processPath -ArgumentList @('--register-explorer', '--explorer-mode=classic') -PassThru -Wait -WindowStyle Hidden");
        sb.AppendLine("        if ($regProc.ExitCode -ne 0) { throw \"Classic registration exited with code $($regProc.ExitCode).\" }");
        sb.AppendLine("        Set-Content -LiteralPath $resultPath -Value 'ok:classic' -Encoding UTF8");
        sb.AppendLine("    } else {");
        sb.AppendLine("        if ($useMsix) {");
        sb.AppendLine("            Add-AppxPackage -Path $packageSource -ExternalLocation $currentDir -ForceUpdateFromAnyVersion -ForceApplicationShutdown");
        sb.AppendLine("        } else {");
        sb.AppendLine("            Add-AppxPackage -Register $packageSource -ExternalLocation $currentDir -ForceUpdateFromAnyVersion -ForceApplicationShutdown");
        sb.AppendLine("        }");
        sb.AppendLine("        Set-Content -LiteralPath $resultPath -Value 'ok:modern' -Encoding UTF8");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine("catch {");
        sb.AppendLine("    $msg = $_.Exception.Message");
        sb.AppendLine("    if ([string]::IsNullOrWhiteSpace($msg)) { $msg = $_.ToString() }");
        sb.AppendLine("    $msg = ($msg -replace \"[\\r\\n]+\", ' ').Trim()");
        sb.AppendLine("    $code = '0x{0:X8}' -f $_.Exception.HResult");
        sb.AppendLine("    if ($msg -notmatch [regex]::Escape($code)) { $msg = (\"$msg ($code)\").Trim() }");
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

    private static string BuildDetachedUnregisterScript(
        int targetPid,
        string processPath,
        string resultPath)
    {
        static string PsQuote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$targetPid = {targetPid}");
        sb.AppendLine($"$processPath = {PsQuote(processPath)}");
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
        sb.AppendLine("    Set-Content -LiteralPath $resultPath -Value 'ok:unregistered' -Encoding UTF8");
        sb.AppendLine("}");
        sb.AppendLine("catch {");
        sb.AppendLine("    $msg = $_.Exception.Message");
        sb.AppendLine("    if ([string]::IsNullOrWhiteSpace($msg)) { $msg = $_.ToString() }");
        sb.AppendLine("    $msg = ($msg -replace \"[\\r\\n]+\", ' ').Trim()");
        sb.AppendLine("    $code = '0x{0:X8}' -f $_.Exception.HResult");
        sb.AppendLine("    if ($msg -notmatch [regex]::Escape($code)) { $msg = (\"$msg ($code)\").Trim() }");
        sb.AppendLine("    Set-Content -LiteralPath $resultPath -Value \"unregister-error:$msg\" -Encoding UTF8");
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

    private static bool PathsMatch(string left, string right) =>
        string.Equals(NormalizeDirectory(left), NormalizeDirectory(right), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDirectory(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }
}
