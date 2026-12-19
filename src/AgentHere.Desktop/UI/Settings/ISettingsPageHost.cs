using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings;

internal interface ISettingsPageHost
{
    string ConfigDirectory { get; }
    ThemeManager ThemeManager { get; }
    LanguageManager LanguageManager { get; }
    TargetProber TargetProber { get; }
    TerminalHostProber TerminalHostProber { get; }

    bool PersistSettings(string successMessage);
    bool PersistTemplates(IReadOnlyList<PromptTemplate> templates, string? successMessage);

    /// <summary>Saves a favorite / default folder change immediately and returns the updated settings.</summary>
    AppSettings UpdateDirectorySettings(Func<AppSettings, AppSettings> update);

    void ShowStatus(string message, bool isError);
    void ShowProgress(string message);
    void ShowTemplateExport(IReadOnlyList<PromptTemplate> templates, string? selectedTrigger);
    void ShowTemplateImport(ConfigShareBundle bundle, TemplateImportPlan plan, Func<TemplateImportResult, bool> apply);
    void ShowConfirmModal(
        string title,
        string message,
        string actionText,
        Action onConfirm,
        bool isDestructive = true,
        Action? onCancel = null);
    void ShowActionToast(string message, string actionText, Action onAction);

    /// <summary>Opens the templates page with a new template draft whose body is prefilled.</summary>
    void OpenTemplateDraft(string body);

    Task<ModelDiscoveryResult> DiscoverModelsAsync(TargetProfile target, string? executableOverride, CancellationToken ct);
    void OpenModelSyncPicker(EditablePresetItem target, ModelDiscoveryResult result, ModelSyncPlan plan, Action<IReadOnlyList<ModelOption>> onApply);
    void CloseModelSyncPicker();

    IReadOnlyList<(string Id, string DisplayName)> GetActiveTargetChoices();
    void NotifyAvailableTargetsChanged();

    string? BrowseForExecutable(string? currentPath);
    string? BrowseForFolder(string title, string initialDirectory);
    void FocusWindow();

    HotkeyRegistrationResult GetHotkeyStatus();
    void SetHotkeyPaused(bool paused);

    void OpenConfigDirectory();
    void OpenLogDirectory();
    string BuildDiagnosticsReport();
    void OpenEnvironmentHealth();
    void OpenOnboardingGuide();
    void RequestShutdownForRepair();
    void ReloadFromDisk();
    void RestoreAllDefaultSettings();
}
