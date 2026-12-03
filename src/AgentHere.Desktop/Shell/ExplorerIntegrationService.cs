using System.Diagnostics;
using System.IO;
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
    string? ErrorDetail);

internal static class ExplorerIntegrationService
{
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

    public static async Task<ExplorerIntegrationRepairResult> RepairAsync()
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
                var removeError = await RemoveExistingPackagesAsync(manager);
                if (removeError is not null)
                {
                    return removeError;
                }

                DeploymentResult deployResult;
                if (hasMsix)
                {
                    var addOptions = new AddPackageOptions
                    {
                        ExternalLocationUri = new Uri(currentDir),
                        ForceAppShutdown = false,
                        ForceTargetAppShutdown = false,
                    };
                    deployResult = await manager
                        .AddPackageByUriAsync(new Uri(msixPath), addOptions)
                        .AsTask();
                }
                else
                {
                    var registerOptions = new RegisterPackageOptions
                    {
                        ExternalLocationUri = new Uri(currentDir),
                        ForceAppShutdown = false,
                        ForceTargetAppShutdown = false,
                    };
                    deployResult = await manager
                        .RegisterPackageByUriAsync(new Uri(manifestPath), registerOptions)
                        .AsTask();
                }

                if (deployResult.ExtendedErrorCode is not null &&
                    deployResult.ExtendedErrorCode.HResult != 0)
                {
                    return new ExplorerIntegrationRepairResult(
                        Success: false,
                        ErrorCode: "register-failed",
                        ErrorDetail: string.IsNullOrWhiteSpace(deployResult.ErrorText)
                            ? deployResult.ExtendedErrorCode.Message
                            : deployResult.ErrorText);
                }

                return new ExplorerIntegrationRepairResult(true, null, null);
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

    public static async Task<ExplorerIntegrationRepairResult> UnregisterAsync()
    {
        return await Task.Run(async () =>
        {
            try
            {
                var manager = new PackageManager();
                var removeError = await RemoveExistingPackagesAsync(manager);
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

    private static async Task<ExplorerIntegrationRepairResult?> RemoveExistingPackagesAsync(PackageManager manager)
    {
        var existing = manager.FindPackagesForUser(string.Empty)
            .Where(p => RemovablePackageNames.Contains(p.Id.Name, StringComparer.OrdinalIgnoreCase))
            .ToArray();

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
