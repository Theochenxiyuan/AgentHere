using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class EditablePresetItem : INotifyPropertyChanged
{
    private bool _enabled;
    private bool _isDetected;
    private string? _locatedPath;
    private string _committedExecutableOverride = string.Empty;
    private string _committedExtraArgsText = string.Empty;
    private string _draftExecutableOverride = string.Empty;
    private string _draftExtraArgsText = string.Empty;
    private List<ModelOption> _committedModels = [];
    private string? _lastModelId;
    private string? _lastLaunchModeId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public TargetProfile Preset { get; private set; } = new();
    public string Id => Preset.Id;
    public string DisplayName => Preset.DisplayName;
    public string Description => Preset.Description;
    public string DefaultExecutable => Preset.Executable;
    public string? ProtocolScheme => Preset.ProtocolScheme;
    public bool IsDesktopApp => Preset.IsDesktopApp;
    public bool IsPrefillOnly => !Preset.LaunchCapabilities.SupportsAutoSend && Preset.LaunchCapabilities.SupportsPrefillOnOpen;
    public Visibility PrefillOnlyBadgeVisibility => IsPrefillOnly ? Visibility.Visible : Visibility.Collapsed;
    public string PrefillOnlyBadgeText => Loc.Get("Str_Settings_Agents_Badge_PrefillOnly");
    public bool SupportsModelSelection => Preset.SupportsAnyModelSelection;
    public string KindBadgeText => IsDesktopApp
        ? Loc.Get("Str_Settings_Agents_Badge_DesktopShort")
        : Loc.Get("Str_Settings_Agents_Badge_CliShort");
    public string DetailKindBadgeText => IsDesktopApp
        ? Loc.Get("Str_Settings_Agents_Badge_DesktopDetail")
        : Loc.Get("Str_Settings_Agents_Badge_CliDetail");
    public IReadOnlyList<ModelOption> CommittedModels => _committedModels;
    public string? LastModelId => _lastModelId;
    public string? LastLaunchModeId => _lastLaunchModeId;

    public void ApplyLocalizedMetadata(TargetProfile localizedPreset)
    {
        Preset = localizedPreset;
        RefreshLocalizedStrings();
    }

    public void RefreshLocalizedStrings()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(KindBadgeText));
        OnPropertyChanged(nameof(DetailKindBadgeText));
        OnPropertyChanged(nameof(PrefillOnlyBadgeText));
        OnPropertyChanged(nameof(StatusBadgeText));
    }

    public void SetCommittedModels(IReadOnlyList<ModelOption> models)
    {
        _committedModels = models.ToList();
        if (!string.IsNullOrWhiteSpace(_lastModelId) &&
            !_committedModels.Any(m => string.Equals(m.Id, _lastModelId, StringComparison.OrdinalIgnoreCase)))
        {
            _lastModelId = null;
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
            {
                return;
            }

            _enabled = value;
            OnPropertyChanged();
        }
    }

    public bool IsDetected => _isDetected;
    public string? LocatedPath => _locatedPath;

    public string CommittedExecutableOverride => _committedExecutableOverride;
    public string CommittedExtraArgsText => _committedExtraArgsText;
    public string DraftExecutableOverride => _draftExecutableOverride;
    public string DraftExtraArgsText => _draftExtraArgsText;

    public string CommittedEffectiveExecutable => string.IsNullOrWhiteSpace(_committedExecutableOverride)
        ? DefaultExecutable
        : _committedExecutableOverride.Trim();

    public string DraftEffectiveExecutable => string.IsNullOrWhiteSpace(_draftExecutableOverride)
        ? DefaultExecutable
        : _draftExecutableOverride.Trim();

    public bool IsDirty =>
        !string.Equals(_draftExecutableOverride.Trim(), _committedExecutableOverride.Trim(), StringComparison.Ordinal) ||
        !string.Equals(NormalizeNewLines(_draftExtraArgsText).Trim(), NormalizeNewLines(_committedExtraArgsText).Trim(), StringComparison.Ordinal);

    public Visibility DirtyBadgeVisibility => IsDirty ? Visibility.Visible : Visibility.Collapsed;

    public string StatusBadgeText => _isDetected
        ? Loc.Get("Str_Settings_Agents_Badge_Installed")
        : Loc.Get("Str_Settings_Agents_Badge_NotFound");

    public void UpdateDraft(string executableOverride, string extraArgsText)
    {
        _draftExecutableOverride = executableOverride;
        _draftExtraArgsText = extraArgsText;
        NotifyDraftChanged();
    }

    public void CommitDraft()
    {
        var normalizedExe = _draftExecutableOverride.Trim();
        var normalizedArgs = string.Join(
            Environment.NewLine,
            _draftExtraArgsText.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        _committedExecutableOverride = normalizedExe;
        _committedExtraArgsText = normalizedArgs;
        _draftExecutableOverride = normalizedExe;
        _draftExtraArgsText = normalizedArgs;
        NotifyDraftChanged();
    }

    public void RevertDraft()
    {
        _draftExecutableOverride = _committedExecutableOverride;
        _draftExtraArgsText = _committedExtraArgsText;
        NotifyDraftChanged();
    }

    public void UpdateDetection(bool isDetected, string? locatedPath)
    {
        _isDetected = isDetected;
        _locatedPath = locatedPath;
        OnPropertyChanged(nameof(IsDetected));
        OnPropertyChanged(nameof(LocatedPath));
        OnPropertyChanged(nameof(StatusBadgeText));
    }

    public static EditablePresetItem FromResolved(ResolvedPresetTarget resolved)
    {
        var exe = resolved.ExecutableOverride ?? string.Empty;
        var args = string.Join(Environment.NewLine, resolved.ExtraArgs ?? []);
        return new EditablePresetItem
        {
            Preset = resolved.Preset,
            _enabled = resolved.Enabled,
            _isDetected = resolved.IsDetected,
            _locatedPath = resolved.LocatedPath,
            _committedExecutableOverride = exe,
            _committedExtraArgsText = args,
            _draftExecutableOverride = exe,
            _draftExtraArgsText = args,
            _committedModels = (resolved.Models ?? []).ToList(),
            _lastModelId = resolved.LastModelId,
            _lastLaunchModeId = resolved.LastLaunchModeId,
        };
    }

    private void NotifyDraftChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DirtyBadgeVisibility));
    }

    private static string NormalizeNewLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
