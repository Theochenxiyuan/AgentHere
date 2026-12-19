using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgentHere.Core.Execution;

namespace AgentHere.Core.Config;

public sealed record LauncherConfigSnapshot(
    IReadOnlyList<TargetProfile> Targets,
    IReadOnlyList<ResolvedPresetTarget> BuiltInPresets,
    IReadOnlyList<TargetProfile> CustomTargets,
    IReadOnlyList<PromptTemplate> Templates,
    AppSettings Settings,
    IReadOnlyList<string> Warnings);

public sealed class LauncherConfigStore
{
    public const string CustomTargetsFileName = "custom-targets.json";
    public const string TemplatesFileName = "templates.json";
    public const string SettingsFileName = "settings.json";

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TargetProber _targetProber;

    public LauncherConfigStore(
        string? configDirectory = null,
        WindowsCommandShimResolver? shimResolver = null,
        IProtocolCommandLocator? protocolLocator = null)
    {
        ConfigDirectory = string.IsNullOrWhiteSpace(configDirectory)
            ? GetDefaultConfigDirectory()
            : Path.GetFullPath(configDirectory);
        var resolvedShim = shimResolver ?? new WindowsCommandShimResolver();
        _targetProber = new TargetProber(resolvedShim, resolvedShim.CommandEnvironment, protocolLocator);
    }

    public string ConfigDirectory { get; }
    public string CustomTargetsPath => Path.Combine(ConfigDirectory, CustomTargetsFileName);
    public string TemplatesPath => Path.Combine(ConfigDirectory, TemplatesFileName);
    public string SettingsPath => Path.Combine(ConfigDirectory, SettingsFileName);

    public static string GetDefaultConfigDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AgentHere");

    private static string GetLegacyConfigDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ExplorerAiLauncher");

    public void EnsureInitialized()
    {
        Directory.CreateDirectory(ConfigDirectory);
        TryMigrateLegacyConfigFiles();

        if (!File.Exists(SettingsPath))
        {
            WriteJsonAtomic(SettingsPath, DefaultConfigFactory.CreateDefaultSettings());
        }

        if (!File.Exists(TemplatesPath))
        {
            WriteJsonAtomic(TemplatesPath, DefaultConfigFactory.CreateDefaultTemplates());
        }
    }

    private void TryMigrateLegacyConfigFiles()
    {
        if (!string.Equals(
                Path.GetFullPath(ConfigDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(GetDefaultConfigDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var legacyDirectory = GetLegacyConfigDirectory();
        if (!Directory.Exists(legacyDirectory))
        {
            return;
        }

        foreach (var fileName in new[] { SettingsFileName, TemplatesFileName, CustomTargetsFileName })
        {
            var sourcePath = Path.Combine(legacyDirectory, fileName);
            var targetPath = Path.Combine(ConfigDirectory, fileName);
            if (File.Exists(sourcePath) && !File.Exists(targetPath))
            {
                try
                {
                    File.Copy(sourcePath, targetPath, overwrite: false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    public LauncherConfigSnapshot Load()
    {
        EnsureInitialized();
        var warnings = new List<string>();

        var settings = ReadSettingsOrFallback(warnings);
        var effectiveLanguage = AppLanguageModes.ResolveEffectiveLanguage(settings.Language);
        var templates = ReadTemplatesOrFallback(warnings, effectiveLanguage);
        var customTargets = ReadOptionalCustomTargets(warnings);
        var resolvedPresets = ResolveBuiltInPresets(settings, effectiveLanguage);

        var activeTargets = BuildActiveTargets(resolvedPresets, customTargets);

        // Fallback if user has no installed CLI detected and no presets explicitly enabled
        if (activeTargets.Count == 0 && resolvedPresets.Count > 0)
        {
            var fallback = resolvedPresets.Take(2).Select(p => p.ToEffectiveProfile()).ToList();
            activeTargets = fallback;
        }

        return new LauncherConfigSnapshot(
            Targets: activeTargets,
            BuiltInPresets: resolvedPresets,
            CustomTargets: customTargets,
            Templates: templates,
            Settings: settings,
            Warnings: warnings);
    }

    public void SaveSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(ConfigDirectory);
        WriteJsonAtomic(SettingsPath, settings);
    }

    public void SaveTemplates(IReadOnlyList<PromptTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        Directory.CreateDirectory(ConfigDirectory);
        WriteJsonAtomic(TemplatesPath, templates);
    }

    public LauncherConfigSnapshot SaveAll(
        IReadOnlyList<PromptTemplate> templates,
        AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(settings);

        Directory.CreateDirectory(ConfigDirectory);
        WriteJsonAtomic(TemplatesPath, templates);
        WriteJsonAtomic(SettingsPath, settings);
        return Load();
    }

    private List<ResolvedPresetTarget> ResolveBuiltInPresets(AppSettings settings, string effectiveLanguage)
    {
        var builtIns = DefaultConfigFactory.CreateBuiltInPresets(effectiveLanguage);
        var savedMap = settings.Presets is not null
            ? new Dictionary<string, PresetTargetConfig>(settings.Presets, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase);

        var resolved = new List<ResolvedPresetTarget>(builtIns.Count);
        for (var i = 0; i < builtIns.Count; i++)
        {
            var preset = builtIns[i];
            var hasSaved = savedMap.TryGetValue(preset.Id, out var saved) && saved is not null;

            var exeOverride = hasSaved && !string.IsNullOrWhiteSpace(saved!.ExecutableOverride)
                ? saved.ExecutableOverride!.Trim()
                : null;

            var probe = _targetProber.Probe(preset, exeOverride);

            // Auto-enable newly discovered installed targets when user hasn't configured them yet
            var enabled = hasSaved ? saved!.Enabled : probe.Found;
            var order = hasSaved ? saved!.Order : i;
            var extraArgs = hasSaved && saved!.ExtraArgs is not null ? saved.ExtraArgs : [];
            var models = hasSaved && saved!.Models is not null
                ? ModelSelectionHelper.SanitizeModelOptions(saved.Models, requireProviderPrefix: preset.RequiresProviderModelPrefix)
                : [];
            var rawLastModel = hasSaved && !string.IsNullOrWhiteSpace(saved!.LastModelId)
                ? saved.LastModelId!.Trim()
                : null;
            var lastModelId = rawLastModel is not null &&
                models.Any(m => string.Equals(m.Id, rawLastModel, StringComparison.OrdinalIgnoreCase))
                ? models.First(m => string.Equals(m.Id, rawLastModel, StringComparison.OrdinalIgnoreCase)).Id
                : null;
            var rawLastLaunchMode = hasSaved && !string.IsNullOrWhiteSpace(saved!.LastLaunchModeId)
                ? saved.LastLaunchModeId!.Trim()
                : null;
            var lastLaunchModeId = rawLastLaunchMode is not null &&
                preset.LaunchModes.Any(m => string.Equals(m.Id, rawLastLaunchMode, StringComparison.OrdinalIgnoreCase))
                ? preset.LaunchModes.First(m => string.Equals(m.Id, rawLastLaunchMode, StringComparison.OrdinalIgnoreCase)).Id
                : null;

            resolved.Add(new ResolvedPresetTarget(
                Preset: preset,
                Enabled: enabled,
                Order: order,
                IsDetected: probe.Found,
                LocatedPath: probe.LocatedPath,
                ExecutableOverride: exeOverride,
                ExtraArgs: extraArgs,
                Models: models,
                LastModelId: lastModelId,
                LastLaunchModeId: lastLaunchModeId));
        }

        // If nothing was saved yet and nothing was detected on PATH, default-enable Pi and OpenCode
        if (savedMap.Count == 0 && resolved.All(item => !item.Enabled))
        {
            for (var i = 0; i < Math.Min(2, resolved.Count); i++)
            {
                resolved[i] = resolved[i] with { Enabled = true };
            }
        }

        return resolved
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Preset.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<TargetProfile> BuildActiveTargets(
        IReadOnlyList<ResolvedPresetTarget> builtInPresets,
        IReadOnlyList<TargetProfile> customTargets)
    {
        var list = new List<TargetProfile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in builtInPresets)
        {
            if (preset.Enabled && seen.Add(preset.Preset.Id))
            {
                list.Add(preset.ToEffectiveProfile());
            }
        }

        foreach (var custom in customTargets)
        {
            if (seen.Add(custom.Id))
            {
                list.Add(custom with { IsCustom = true });
            }
        }

        return list;
    }

    private IReadOnlyList<TargetProfile> ReadOptionalCustomTargets(List<string> warnings)
    {
        if (!File.Exists(CustomTargetsPath))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(CustomTargetsPath, Utf8NoBom);
            var parsed = JsonSerializer.Deserialize<List<TargetProfile>>(json, JsonOptions);
            if (parsed is null)
            {
                return [];
            }

            return parsed
                .Where(IsValidTarget)
                .Select(t => t with { IsCustom = true })
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            warnings.Add($"Failed to parse {CustomTargetsFileName}: {exception.Message}");
            return [];
        }
    }

    private IReadOnlyList<PromptTemplate> ReadTemplatesOrFallback(List<string> warnings, string effectiveLanguage)
    {
        try
        {
            var json = File.ReadAllText(TemplatesPath, Utf8NoBom);
            var parsed = JsonSerializer.Deserialize<List<PromptTemplate>>(json, JsonOptions);
            if (parsed is null)
            {
                warnings.Add($"{TemplatesFileName} was empty; using built-in defaults.");
                return DefaultConfigFactory.CreateDefaultTemplates(effectiveLanguage);
            }

            var validTemplates = parsed.Where(IsValidTemplate).ToArray();
            var upgradeResult = DefaultTemplateUpgrade.Upgrade(validTemplates);
            if (upgradeResult.Upgraded)
            {
                try
                {
                    WriteJsonAtomic(TemplatesPath, upgradeResult.Templates);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }

            return upgradeResult.Templates;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            warnings.Add($"Failed to parse {TemplatesFileName}: {exception.Message}");
            return DefaultConfigFactory.CreateDefaultTemplates(effectiveLanguage);
        }
    }

    private AppSettings ReadSettingsOrFallback(List<string> warnings)
    {
        try
        {
            var json = File.ReadAllText(SettingsPath, Utf8NoBom);
            var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (parsed is null)
            {
                return DefaultConfigFactory.CreateDefaultSettings();
            }

            var normalized = parsed with
            {
                LastTargetId = AppSettings.NormalizeOptionalId(parsed.LastTargetId),
                LastQuickLaunchTargetId = AppSettings.NormalizeOptionalId(parsed.LastQuickLaunchTargetId),
                ExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(parsed.ExplorerDefaultTargetId),
                QuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(parsed.QuickLaunchDefaultTargetId),
                GlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(parsed.GlobalHotkeyGesture),
                DefaultPromptInstructions = AppSettings.NormalizeDefaultPromptInstructions(parsed.DefaultPromptInstructions),
                ClipboardImageAutoAttachSeconds = ClipboardImageAutoAttachWindows.Normalize(parsed.ClipboardImageAutoAttachSeconds),
                PromptHistoryRetention = PromptHistoryRetentionModes.Normalize(
                    parsed.PromptHistoryRetention
                    ?? (parsed.PromptHistoryEnabled == false
                        ? PromptHistoryRetentionModes.Off
                        : PromptHistoryRetentionModes.Default)),
                PromptHistoryEnabled = null,
                ThemeMode = AppThemeModes.Normalize(parsed.ThemeMode),
                Language = AppLanguageModes.Normalize(parsed.Language),
                ContextMenuPlacementMode = LauncherPlacementModes.Normalize(parsed.ContextMenuPlacementMode ?? parsed.LauncherPlacementMode, LauncherPlacementModes.DefaultContextMenu),
                QuickLaunchPlacementMode = LauncherPlacementModes.Normalize(parsed.QuickLaunchPlacementMode ?? parsed.LauncherPlacementMode, LauncherPlacementModes.DefaultQuickLaunch),
                LauncherPlacementMode = null,
                LauncherWidth = LauncherWidthModes.Normalize(parsed.LauncherWidth),
                UiScale = UiScaleLevels.Normalize(parsed.UiScale),
                LauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Normalize(parsed.LauncherBackgroundOpacity),
                TerminalHostMode = TerminalHostModes.Normalize(parsed.TerminalHostMode),
                ClassicTerminalType = ClassicTerminalTypes.Normalize(parsed.ClassicTerminalType),
                AgentTerminalEnvironment = AgentTerminalEnvironments.Normalize(parsed.AgentTerminalEnvironment),
                TerminalPathOverrides = NormalizePathOverrides(parsed.TerminalPathOverrides),
                HerdrOpenBehavior = HerdrOpenBehaviors.Normalize(parsed.HerdrOpenBehavior),
                TerminalWindowBehavior = TerminalWindowBehaviors.Normalize(parsed.TerminalWindowBehavior),
                NonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(parsed.NonInteractiveExitBehavior),
                Presets = parsed.Presets is not null
                    ? new Dictionary<string, PresetTargetConfig>(parsed.Presets, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase),
            };
            return FavoriteDirectoryList.Normalize(normalized, ScratchDirectory.GetDefaultPath());
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            warnings.Add($"Failed to parse {SettingsFileName}: {exception.Message}");
            return DefaultConfigFactory.CreateDefaultSettings();
        }
    }

    private static Dictionary<string, string> NormalizePathOverrides(Dictionary<string, string>? raw)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (raw is null)
        {
            return result;
        }

        foreach (var (key, value) in raw)
        {
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value))
            {
                result[key.Trim()] = value.Trim();
            }
        }

        return result;
    }

    private static bool IsValidTarget(TargetProfile? target) =>
        target is not null &&
        !string.IsNullOrWhiteSpace(target.Id) &&
        !string.IsNullOrWhiteSpace(target.DisplayName) &&
        !string.IsNullOrWhiteSpace(target.Executable);

    private static bool IsValidTemplate(PromptTemplate? template) =>
        template is not null &&
        !string.IsNullOrWhiteSpace(template.Trigger) &&
        template.Trigger.StartsWith('/') &&
        !string.IsNullOrWhiteSpace(template.Template);

    private static void WriteJsonAtomic<T>(string path, T value) =>
        WriteJsonTextAtomic(path, JsonSerializer.Serialize(value, JsonOptions));

    internal static void WriteJsonTextAtomic(string path, string json)
    {
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, json + Environment.NewLine, Utf8NoBom);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Report the original write failure even if cleanup also failed.
            }

            throw;
        }
    }
}
