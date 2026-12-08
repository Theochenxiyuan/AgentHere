using System.Diagnostics;
using System.IO;
using AgentHere.Core.Config;
using AgentHere.Desktop.UI;

namespace AgentHere.Desktop.Shell;

internal sealed class AppConfigCoordinator
{
    private readonly LauncherConfigStore _configStore;
    private readonly Action<LauncherConfigSnapshot> _onSnapshotApplied;

    public AppConfigCoordinator(
        LauncherConfigStore configStore,
        Action<LauncherConfigSnapshot> onSnapshotApplied)
    {
        _configStore = configStore;
        _onSnapshotApplied = onSnapshotApplied;
    }

    public LauncherConfigSnapshot? Current { get; private set; }

    /// <summary>
    /// Raised when settings change from launcher interactions without a full snapshot re-apply.
    /// </summary>
    public event Action<AppSettings>? RuntimeSettingsChanged;

    public string ConfigDirectory => _configStore.ConfigDirectory;

    public LauncherConfigSnapshot LoadInitial()
    {
        Current = _configStore.Load();
        return Current;
    }

    public LauncherConfigSnapshot ReloadFromDisk()
    {
        var reloaded = _configStore.Load();
        ApplySnapshot(reloaded);
        return reloaded;
    }

    public void HandleTargetChanged(LauncherEntryKind entryKind, string targetId)
    {
        if (Current is null)
        {
            return;
        }

        var updatedSettings = EntryTargetResolver.RememberSelection(entryKind, Current.Settings, targetId);
        Current = Current with { Settings = updatedSettings };
        SaveSettingsSafe(updatedSettings);
        RuntimeSettingsChanged?.Invoke(updatedSettings);
    }

    public void HandleModelChanged(string targetId, string? modelId)
    {
        if (Current is null)
        {
            return;
        }

        var normalizedModel = string.IsNullOrWhiteSpace(modelId) ? null : modelId.Trim();
        var updatedPresets = new Dictionary<string, PresetTargetConfig>(Current.Settings.Presets, StringComparer.OrdinalIgnoreCase);

        if (updatedPresets.TryGetValue(targetId, out var existing))
        {
            updatedPresets[targetId] = existing with { LastModelId = normalizedModel };
        }
        else
        {
            var resolved = Current.BuiltInPresets.FirstOrDefault(p =>
                string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase));
            if (resolved is null)
            {
                return;
            }

            updatedPresets[targetId] = new PresetTargetConfig
            {
                Enabled = resolved.Enabled,
                Order = resolved.Order,
                ExecutableOverride = resolved.ExecutableOverride,
                ExtraArgs = resolved.ExtraArgs,
                Models = resolved.Models ?? [],
                LastModelId = normalizedModel,
                LastLaunchModeId = resolved.LastLaunchModeId,
            };
        }

        var updatedSettings = Current.Settings with { Presets = updatedPresets };
        var updatedBuiltIns = Current.BuiltInPresets
            .Select(p => string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? p with { LastModelId = normalizedModel }
                : p)
            .ToArray();
        var updatedTargets = Current.Targets
            .Select(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? t with { LastModelId = normalizedModel }
                : t)
            .ToArray();

        Current = Current with
        {
            Settings = updatedSettings,
            BuiltInPresets = updatedBuiltIns,
            Targets = updatedTargets,
        };
        SaveSettingsSafe(updatedSettings);
        RuntimeSettingsChanged?.Invoke(updatedSettings);
    }

    public void HandleLaunchModeChanged(string targetId, string? launchModeId)
    {
        if (Current is null)
        {
            return;
        }

        var normalizedMode = string.IsNullOrWhiteSpace(launchModeId) ? null : launchModeId.Trim();
        var updatedPresets = new Dictionary<string, PresetTargetConfig>(Current.Settings.Presets, StringComparer.OrdinalIgnoreCase);

        if (updatedPresets.TryGetValue(targetId, out var existing))
        {
            updatedPresets[targetId] = existing with { LastLaunchModeId = normalizedMode };
        }
        else
        {
            var resolved = Current.BuiltInPresets.FirstOrDefault(p =>
                string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase));
            if (resolved is null)
            {
                return;
            }

            updatedPresets[targetId] = new PresetTargetConfig
            {
                Enabled = resolved.Enabled,
                Order = resolved.Order,
                ExecutableOverride = resolved.ExecutableOverride,
                ExtraArgs = resolved.ExtraArgs,
                Models = resolved.Models ?? [],
                LastModelId = resolved.LastModelId,
                LastLaunchModeId = normalizedMode,
            };
        }

        var updatedSettings = Current.Settings with { Presets = updatedPresets };
        var updatedBuiltIns = Current.BuiltInPresets
            .Select(p => string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? p with { LastLaunchModeId = normalizedMode }
                : p)
            .ToArray();
        var updatedTargets = Current.Targets
            .Select(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? t with { LastLaunchModeId = normalizedMode }
                : t)
            .ToArray();

        Current = Current with
        {
            Settings = updatedSettings,
            BuiltInPresets = updatedBuiltIns,
            Targets = updatedTargets,
        };
        SaveSettingsSafe(updatedSettings);
        RuntimeSettingsChanged?.Invoke(updatedSettings);
    }

    /// <summary>Applies a favorite / default folder change made from the launcher folder switcher.</summary>
    public void HandleDirectorySettingsChanged(Func<AppSettings, AppSettings> update)
    {
        if (Current is null)
        {
            return;
        }

        var updatedSettings = update(Current.Settings);
        if (ReferenceEquals(updatedSettings, Current.Settings))
        {
            return;
        }

        Current = Current with { Settings = updatedSettings };
        SaveSettingsSafe(updatedSettings);
        RuntimeSettingsChanged?.Invoke(updatedSettings);
    }

    public void HandleSaveSettingsFromWindow(AppSettings settings)
    {
        var presetsUnchanged = Current is not null && ArePresetConfigsEqual(Current.Settings.Presets, settings.Presets);
        var languageChanged = Current is not null &&
            !string.Equals(
                AppLanguageModes.ResolveEffectiveLanguage(Current.Settings.Language),
                AppLanguageModes.ResolveEffectiveLanguage(settings.Language),
                StringComparison.OrdinalIgnoreCase);

        _configStore.SaveSettings(settings);

        var updated = presetsUnchanged && !languageChanged && Current is not null
            ? Current with { Settings = settings }
            : _configStore.Load();
        ApplySnapshot(updated);
    }

    private static bool ArePresetConfigsEqual(
        Dictionary<string, PresetTargetConfig>? left,
        Dictionary<string, PresetTargetConfig>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var (key, leftValue) in left)
        {
            if (!right.TryGetValue(key, out var rightValue))
            {
                return false;
            }

            if (leftValue.Enabled != rightValue.Enabled ||
                leftValue.Order != rightValue.Order ||
                !string.Equals(leftValue.ExecutableOverride, rightValue.ExecutableOverride, StringComparison.Ordinal) ||
                !string.Equals(leftValue.LastModelId, rightValue.LastModelId, StringComparison.Ordinal) ||
                !string.Equals(leftValue.LastLaunchModeId, rightValue.LastLaunchModeId, StringComparison.Ordinal))
            {
                return false;
            }

            var leftArgs = leftValue.ExtraArgs ?? [];
            var rightArgs = rightValue.ExtraArgs ?? [];
            if (!leftArgs.SequenceEqual(rightArgs, StringComparer.Ordinal))
            {
                return false;
            }

            var leftModels = leftValue.Models ?? [];
            var rightModels = rightValue.Models ?? [];
            if (!leftModels.SequenceEqual(rightModels))
            {
                return false;
            }
        }

        return true;
    }

    public void HandleSaveTemplatesFromWindow(IReadOnlyList<PromptTemplate> templates)
    {
        _configStore.SaveTemplates(templates);
        if (Current is not null)
        {
            var updated = Current with { Templates = templates.ToArray() };
            ApplySnapshot(updated);
        }
        else
        {
            ApplySnapshot(_configStore.Load());
        }
    }

    public void OpenConfigDirectory()
    {
        _configStore.EnsureInitialized();
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_configStore.ConfigDirectory}\"",
            UseShellExecute = true,
        });
    }

    private void ApplySnapshot(LauncherConfigSnapshot snapshot)
    {
        Current = snapshot;
        _onSnapshotApplied(snapshot);
    }

    private void SaveSettingsSafe(AppSettings settings)
    {
        try
        {
            _configStore.SaveSettings(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.WriteLog("settings-save-error.log", exception.ToString());
        }
    }
}
