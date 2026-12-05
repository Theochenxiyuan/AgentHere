using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;

namespace AgentHere.Desktop.Shell;

internal enum UpdateCheckOutcomeKind
{
    UpToDate,
    UpdateAvailable,
    NoPublishedRelease,
    Error,
}

internal sealed record UpdateCheckOutcome(
    UpdateCheckOutcomeKind Kind,
    string CurrentVersion,
    string? LatestVersion = null,
    string? ReleaseUrl = null,
    string? ErrorMessage = null);

internal static class ReleaseUpdateService
{
    private static readonly HttpClient Http = CreateClient();

    public static async Task<UpdateCheckOutcome> CheckForUpdatesAsync(CancellationToken cancellationToken)
    {
        var currentVersion = AppVersionHelper.GetDisplayVersion();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ProjectLinks.LatestReleaseApiUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await Http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.NoPublishedRelease,
                    currentVersion);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.Error,
                    currentVersion,
                    ErrorMessage: $"HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = ReleaseVersionComparer.ParseLatestReleaseJson(json, currentVersion);
            if (string.IsNullOrWhiteSpace(parsed.LatestVersion))
            {
                return new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.NoPublishedRelease,
                    currentVersion);
            }

            return parsed.HasUpdate
                ? new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.UpdateAvailable,
                    currentVersion,
                    parsed.LatestVersion,
                    parsed.ReleaseUrl)
                : new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.UpToDate,
                    currentVersion,
                    parsed.LatestVersion,
                    parsed.ReleaseUrl);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new UpdateCheckOutcome(
                UpdateCheckOutcomeKind.Error,
                currentVersion,
                ErrorMessage: exception.Message);
        }
    }

    public static void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true,
        });
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("AgentHere", AppVersionHelper.GetDisplayVersion()));
        return client;
    }
}

internal static class AppLogStore
{
    private const long MaxAppendLogBytes = 256 * 1024;

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "logs");

    public static string EnsureLogDirectory()
    {
        Directory.CreateDirectory(LogDirectory);
        return LogDirectory;
    }

    public static void OpenLogDirectory()
    {
        var dir = EnsureLogDirectory();
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{dir}\"",
            UseShellExecute = true,
        });
    }

    public static void WriteLog(string fileName, string content)
    {
        try
        {
            var dir = EnsureLogDirectory();
            File.WriteAllText(Path.Combine(dir, fileName), content, Encoding.UTF8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static void AppendTimestampedError(string fileName, string category, Exception exception)
    {
        try
        {
            var dir = EnsureLogDirectory();
            var path = Path.Combine(dir, fileName);
            if (File.Exists(path) && new FileInfo(path).Length > MaxAppendLogBytes)
            {
                var archivePath = path + ".1";
                File.Move(path, archivePath, overwrite: true);
            }

            var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] [{category}] {exception}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}";
            File.AppendAllText(path, entry, Encoding.UTF8);
        }
        catch (Exception logException) when (logException is IOException or UnauthorizedAccessException)
        {
        }
    }
}

internal static class DiagnosticsReportService
{
    public static string BuildReport(
        LauncherConfigSnapshot config,
        string configDirectory,
        TargetProber targetProber,
        TerminalHostProber terminalHostProber)
    {
        targetProber.RefreshEnvironment();

        var sb = new StringBuilder();
        var version = AppVersionHelper.GetDisplayVersion();
        var integration = ExplorerIntegrationService.Inspect();
        var hostMode = TerminalHostModes.Normalize(config.Settings.TerminalHostMode);
        var terminalLabel = string.Equals(hostMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase)
            ? AgentTerminalEnvironments.Normalize(config.Settings.AgentTerminalEnvironment)
            : ClassicTerminalTypes.Normalize(config.Settings.ClassicTerminalType);
        var terminalProbe = string.Equals(hostMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase)
            ? terminalHostProber.LocateAgentEnvironment(
                config.Settings.AgentTerminalEnvironment,
                config.Settings.GetTerminalPathOverride(config.Settings.AgentTerminalEnvironment))
            : terminalHostProber.LocateStandardTerminal(
                config.Settings.ClassicTerminalType,
                config.Settings.GetTerminalPathOverride(config.Settings.ClassicTerminalType));

        sb.AppendLine("=== AgentHere Diagnostics ===");
        sb.AppendLine($"GeneratedAt: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"AppVersion: {version}");
        sb.AppendLine($"OS: {Environment.OSVersion.VersionString} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Runtime: {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})");
        sb.AppendLine($"AppDirectory: {DiagnosticsSanitizer.SanitizePath(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))}");
        sb.AppendLine($"ConfigDirectory: {DiagnosticsSanitizer.SanitizePath(configDirectory)}");
        sb.AppendLine($"LogDirectory: {DiagnosticsSanitizer.SanitizePath(AppLogStore.LogDirectory)}");
        sb.AppendLine();

        sb.AppendLine("--- Preferences & Terminal ---");
        sb.AppendLine($"Language: {config.Settings.Language} (effective: {AppLanguageModes.ResolveEffectiveLanguage(config.Settings.Language)})");
        sb.AppendLine($"ThemeMode: {config.Settings.ThemeMode}");
        sb.AppendLine($"ContextMenuPlacement: {config.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu)}");
        sb.AppendLine($"QuickLaunchPlacement: {config.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch)}");
        sb.AppendLine($"LauncherWidth: {config.Settings.LauncherWidth}");
        sb.AppendLine($"UiScale: {config.Settings.UiScale}%");
        sb.AppendLine($"LauncherBackgroundOpacity: {config.Settings.LauncherBackgroundOpacity}");
        sb.AppendLine($"GlobalHotkeyEnabled: {config.Settings.GlobalHotkeyEnabled}");
        sb.AppendLine($"GlobalHotkeyGesture: {config.Settings.GlobalHotkeyGesture}");
        sb.AppendLine($"QuickLaunchDefaultDirectory: {DiagnosticsSanitizer.SanitizePath(config.Settings.QuickLaunchDefaultDirectory)}");
        sb.AppendLine($"CaptureSelectionOnHotkey: {config.Settings.CaptureSelectionOnHotkey}");
        sb.AppendLine($"AllowClipboardFallbackOnHotkey: {config.Settings.AllowClipboardFallbackOnHotkey}");
        sb.AppendLine($"ExplorerDefaultTargetId: {config.Settings.ExplorerDefaultTargetId ?? "(remember-last)"}");
        sb.AppendLine($"QuickLaunchDefaultTargetId: {config.Settings.QuickLaunchDefaultTargetId ?? "(remember-last)"}");
        sb.AppendLine($"HideOnDeactivate: {config.Settings.HideOnDeactivate}");
        sb.AppendLine($"PastedImageLocation: {PastedImageLocations.Normalize(config.Settings.PastedImageLocation)}");
        sb.AppendLine($"ShowTrayIcon: {config.Settings.ShowTrayIcon}");
        sb.AppendLine($"AutoStart: {config.Settings.AutoStart}");
        sb.AppendLine($"ContextMenuTitle: {AppSettings.NormalizeContextMenuTitle(config.Settings.ContextMenuTitle) ?? AppSettings.DefaultContextMenuTitle}");
        sb.AppendLine($"TerminalHostMode: {config.Settings.TerminalHostMode}");
        sb.AppendLine($"ClassicTerminalType: {config.Settings.ClassicTerminalType}");
        sb.AppendLine($"AgentTerminalEnvironment: {config.Settings.AgentTerminalEnvironment}");
        sb.AppendLine($"TerminalProbe: {terminalLabel} | Found={terminalProbe.Found} | HasOverride={terminalProbe.HasOverride} | Path={DiagnosticsSanitizer.SanitizePath(terminalProbe.LocatedPath)}");
        sb.AppendLine($"TerminalWindowBehavior: {config.Settings.TerminalWindowBehavior}");
        sb.AppendLine($"HerdrOpenBehavior: {config.Settings.HerdrOpenBehavior}");
        sb.AppendLine($"NonInteractiveExitBehavior: {config.Settings.NonInteractiveExitBehavior}");
        sb.AppendLine();

        sb.AppendLine("--- Explorer Integration ---");
        sb.AppendLine($"State: {integration.State}");
        sb.AppendLine($"Mode: {integration.ActiveMode}");
        sb.AppendLine($"SupportsSparsePackage: {integration.SupportsSparsePackage}");
        sb.AppendLine($"WindowsClassicMenuOverride: {integration.IsWindowsClassicMenuEnabled}");
        sb.AppendLine($"HasBothModesRegistered: {integration.HasBothModesRegistered}");
        sb.AppendLine($"DevModeOrSideload: {integration.IsDeveloperModeOrSideloadEnabled}");
        sb.AppendLine($"CanRepairFromCurrentDir: {integration.CanRepair}");
        sb.AppendLine($"PackageFullName: {integration.PackageFullName ?? "(none)"}");
        sb.AppendLine($"RegisteredPath: {DiagnosticsSanitizer.SanitizePath(integration.RegisteredPath)}");
        sb.AppendLine();

        sb.AppendLine("--- Built-in Agents ---");
        foreach (var item in config.BuiltInPresets)
        {
            var probe = targetProber.Probe(item.Preset, item.ExecutableOverride);
            sb.AppendLine(
                $"- {item.Preset.Id} ({item.Preset.DisplayName}) | Transport={item.Preset.Transport} | Enabled={item.Enabled} | Detected={probe.Found} | Models={item.Models?.Count ?? 0} | Path={DiagnosticsSanitizer.SanitizePath(probe.LocatedPath)}");
        }

        if (config.CustomTargets.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("--- Custom Agents ---");
            foreach (var custom in config.CustomTargets)
            {
                var probe = targetProber.Probe(custom);
                sb.AppendLine(
                    $"- {custom.Id} ({custom.DisplayName}) | Transport={custom.Transport} | Detected={probe.Found} | Path={DiagnosticsSanitizer.SanitizePath(probe.LocatedPath)}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("--- Recent Logs ---");
        AppendRecentLogSummary(sb);

        return sb.ToString();
    }

    private static void AppendRecentLogSummary(StringBuilder sb)
    {
        var logDir = AppLogStore.LogDirectory;
        if (!Directory.Exists(logDir))
        {
            sb.AppendLine("(no log directory)");
            return;
        }

        var files = new DirectoryInfo(logDir)
            .GetFiles("*.log*", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(8)
            .ToArray();

        if (files.Length == 0)
        {
            sb.AppendLine("(no log files)");
            return;
        }

        foreach (var file in files)
        {
            sb.AppendLine($"- {file.Name} | {file.Length} B | {file.LastWriteTime:yyyy-MM-dd HH:mm:ss}");
        }

        var latest = files[0];
        try
        {
            var lines = File.ReadLines(latest.FullName).TakeLast(15).ToArray();
            if (lines.Length > 0)
            {
                sb.AppendLine($"Latest ({latest.Name}):");
                foreach (var line in lines)
                {
                    sb.AppendLine("  " + DiagnosticsSanitizer.SanitizePath(line));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            sb.AppendLine($"(unable to read latest log: {exception.Message})");
        }
    }
}
