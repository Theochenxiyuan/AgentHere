using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

internal sealed record QuickLaunchContext(
    string? CapturedDirectory,
    string? ConfiguredDefaultDirectory,
    IReadOnlyList<string> RecentDirectories,
    CapturedSelectionText? CapturedSelection,
    long SessionId);

public partial class PromptLauncherWindow : Window
{
    private const string SelectedTextCapsuleKey = "::selected-text::";

    private readonly ThemeManager _themeManager;
    private readonly LanguageManager _languageManager;
    private readonly Func<TargetProfile, InvocationPayload, Task> _onLaunch;
    private readonly Action<LauncherEntryKind, string> _onTargetChanged;
    private readonly Action<string, string?> _onModelChanged;
    private readonly Action<string, string?> _onLaunchModeChanged;
    private readonly Action<string>? _onWorkingDirectoryChanged;
    private readonly Action _onOpenSettings;
    private readonly Action _onExitApp;

    private readonly ObservableCollection<ContextCapsuleItem> _capsules = [];
    private readonly ObservableCollection<FolderOptionItem> _folderOptions = [];
    private readonly ObservableCollection<TargetOptionItem> _targetOptions = [];
    private readonly ObservableCollection<LaunchModeOptionItem> _launchModeOptions = [];
    private readonly ObservableCollection<ModelOptionItem> _modelOptions = [];
    private readonly ObservableCollection<PromptTemplate> _filteredTemplates = [];
    private readonly Dictionary<string, string?> _selectedModelsByTarget = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _selectedLaunchModesByTarget = new(StringComparer.OrdinalIgnoreCase);

    private AppSettings _settings = DefaultConfigFactory.CreateDefaultSettings();
    private IReadOnlyList<TargetProfile> _targets = [];
    private IReadOnlyList<PromptTemplate> _templates = [];
    private string _selectedTargetId = "pi";
    private LauncherEntryKind _currentEntryKind = LauncherEntryKind.ExplorerContextMenu;
    private string _workingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private bool _isUnboundWorkspace;
    private bool _hasCapturedDirectory;
    private bool _hasManualDirectoryOverride;
    private IReadOnlyList<string> _recentDirectoriesSnapshot = [];
    private long _activeSessionId;
    private bool _hideOnDeactivate = true;
    private string _nonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold;
    private double _launcherBaseWidth = LauncherWidthModes.StandardWindowWidth;
    private double _launcherTextScale = 1d;
    private double _launcherBackgroundOpacity = 1d;
    private bool _isPrewarming;
    private bool _suppressDeactivateHide;
    private long _folderPopupClosedTick;
    private long _settingsPopupClosedTick;
    private long _targetPopupClosedTick;
    private long _launchModePopupClosedTick;
    private long _modelPopupClosedTick;

    internal PromptLauncherWindow(
        ThemeManager themeManager,
        LanguageManager languageManager,
        Func<TargetProfile, InvocationPayload, Task> onLaunch,
        Action<LauncherEntryKind, string> onTargetChanged,
        Action<string, string?> onModelChanged,
        Action<string, string?> onLaunchModeChanged,
        Action<string>? onWorkingDirectoryChanged,
        Action onOpenSettings,
        Action onExitApp)
    {
        _themeManager = themeManager;
        _languageManager = languageManager;
        _onLaunch = onLaunch;
        _onTargetChanged = onTargetChanged;
        _onModelChanged = onModelChanged;
        _onLaunchModeChanged = onLaunchModeChanged;
        _onWorkingDirectoryChanged = onWorkingDirectoryChanged;
        _onOpenSettings = onOpenSettings;
        _onExitApp = onExitApp;

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);
        SelectedCapsulesItems.ItemsSource = _capsules;
        FolderDropdownItems.ItemsSource = _folderOptions;
        TargetDropdownItems.ItemsSource = _targetOptions;
        LaunchModeDropdownItems.ItemsSource = _launchModeOptions;
        ModelDropdownItems.ItemsSource = _modelOptions;
        TemplateListBox.ItemsSource = _filteredTemplates;
        SettingsDropdownPopup.CustomPopupPlacementCallback = PlaceSettingsPopupRightAligned;

        ApplyThemeEffects(_themeManager.IsDark);
        _themeManager.ThemeChanged += OnThemeChanged;
        _languageManager.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) =>
        {
            _themeManager.ThemeChanged -= OnThemeChanged;
            _languageManager.LanguageChanged -= OnLanguageChanged;
        };
    }

    public bool AllowClose { get; set; }

    public string WorkingDirectory => _workingDirectory;

    private void OnThemeChanged(bool isDark) => ApplyThemeEffects(isDark);

    private void OnLanguageChanged(string _)
    {
        UpdateFolderHeaderDisplay();
        RebuildTargetOptions();
    }

    private void ApplyAppearanceSettings(AppSettings settings)
    {
        _launcherBaseWidth = LauncherWidthModes.GetWindowWidth(settings.LauncherWidth);
        _launcherTextScale = LauncherTextSizes.GetScale(settings.LauncherTextSize);
        _launcherBackgroundOpacity = LauncherBackgroundOpacityLevels.Normalize(settings.LauncherBackgroundOpacity) / 100d;

        Transform scaleTransform = Transform.Identity;
        if (Math.Abs(_launcherTextScale - 1d) > 0.001)
        {
            var scale = new ScaleTransform(_launcherTextScale, _launcherTextScale);
            scale.Freeze();
            scaleTransform = scale;
        }

        // Popups inherit their placement target's transform, so this also scales every dropdown.
        LauncherRootGrid.LayoutTransform = scaleTransform;

        Width = GetDesiredWindowWidth();
        LauncherCardBackground.Opacity = _launcherBackgroundOpacity;
        UpdateLauncherShadowClip();

        var widthDelta = _launcherBaseWidth - LauncherWidthModes.StandardWindowWidth;
        FolderPathText.MaxWidth = Math.Max(200, 360 + widthDelta);
        UpdateBottomBarLayout();
    }

    private double GetDesiredWindowWidth()
    {
        // The root Grid margin (shadow room) sits outside the LayoutTransform, so only the card scales.
        var shadowMargin = LauncherRootGrid.Margin.Left + LauncherRootGrid.Margin.Right;
        return ((_launcherBaseWidth - shadowMargin) * _launcherTextScale) + shadowMargin;
    }

    private void OnLauncherShadowBorderSizeChanged(object sender, SizeChangedEventArgs e) => UpdateLauncherShadowClip();

    private void UpdateLauncherShadowClip()
    {
        var width = LauncherShadowBorder.ActualWidth;
        var height = LauncherShadowBorder.ActualHeight;
        if (_launcherBackgroundOpacity >= 0.999 || width <= 0 || height <= 0)
        {
            LauncherShadowBorder.Clip = null;
            return;
        }

        // Keep only the shadow halo outside the card; otherwise it darkens the translucent background.
        const double shadowPad = 64;
        var radius = LauncherCardBorder.CornerRadius.TopLeft;
        var outer = new RectangleGeometry(new Rect(-shadowPad, -shadowPad, width + (shadowPad * 2), height + (shadowPad * 2)));
        var inner = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        var clip = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
        clip.Freeze();
        LauncherShadowBorder.Clip = clip;
    }

    private void ApplyThemeEffects(bool isDark)
    {
        LauncherShadowEffect.Opacity = isDark ? 0.54 : 0.20;
        FolderPopupShadowEffect.Opacity = isDark ? 0.46 : 0.16;
        SettingsPopupShadowEffect.Opacity = isDark ? 0.46 : 0.16;
        TargetPopupShadowEffect.Opacity = isDark ? 0.46 : 0.16;
        LaunchModePopupShadowEffect.Opacity = isDark ? 0.46 : 0.16;
        ModelPopupShadowEffect.Opacity = isDark ? 0.46 : 0.16;
    }

    public void PrewarmHidden()
    {
        _isPrewarming = true;
        var previousShowInTaskbar = ShowInTaskbar;
        try
        {
            ShowInTaskbar = false;
            ShowActivated = false;
            Left = -20000;
            Top = -20000;
            Opacity = 0;
            Show();
            Hide();
            Opacity = 1;
            ShowActivated = true;
            ShowInTaskbar = previousShowInTaskbar;
        }
        finally
        {
            _isPrewarming = false;
        }
    }

    public void ApplyConfig(LauncherConfigSnapshot config)
    {
        _settings = config.Settings;
        _targets = config.Targets;
        _templates = config.Templates;

        _selectedModelsByTarget.Clear();
        _selectedLaunchModesByTarget.Clear();
        foreach (var target in _targets)
        {
            var validLastModel = !string.IsNullOrWhiteSpace(target.LastModelId) &&
                target.Models.Any(m => string.Equals(m.Id, target.LastModelId, StringComparison.OrdinalIgnoreCase))
                ? target.Models.First(m => string.Equals(m.Id, target.LastModelId, StringComparison.OrdinalIgnoreCase)).Id
                : null;
            _selectedModelsByTarget[target.Id] = validLastModel;

            var resolvedMode = target.ResolveLaunchMode(target.LastLaunchModeId);
            _selectedLaunchModesByTarget[target.Id] = resolvedMode?.Id;
        }

        var preferredId = EntryTargetResolver.ResolveInitialTargetId(_currentEntryKind, _settings, _targets)
            ?? _targets.FirstOrDefault()?.Id
            ?? "pi";

        _selectedTargetId = preferredId;
        _hideOnDeactivate = config.Settings.HideOnDeactivate;
        _nonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(config.Settings.NonInteractiveExitBehavior);
        Topmost = true;
        ShowInTaskbar = false;
        ApplyAppearanceSettings(config.Settings);
        RebuildTargetOptions();

        if (config.Warnings.Count > 0)
        {
            ShowStatusBanner(string.Join(" ", config.Warnings));
        }
        else
        {
            HideStatusBanner();
        }
    }

    public void ShowForActivation(ExplorerActivationRequest request)
    {
        var validated = ExplorerActivationValidator.Normalize(request);
        var normalized = ContextSelectionNormalizer.Normalize(
            validated.WorkingDirectory,
            validated.SelectedPaths);

        var isQuickLaunchKind =
            string.Equals(validated.InvocationKind, "QuickLaunch", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(validated.InvocationKind, "GlobalHotkey", StringComparison.OrdinalIgnoreCase);

        _currentEntryKind = isQuickLaunchKind
            ? LauncherEntryKind.QuickLaunch
            : LauncherEntryKind.ExplorerContextMenu;
        _activeSessionId++;
        _hasCapturedDirectory = true;
        _hasManualDirectoryOverride = false;
        _isUnboundWorkspace = false;
        _recentDirectoriesSnapshot = RecentDirectoryStore.LoadExisting();

        SelectInitialTargetForEntry(_currentEntryKind);
        PrepareContext(normalized.WorkingDirectory, normalized.SelectedPaths, isUnbound: false);

        if (validated.TotalSelectedCount is int totalCount &&
            totalCount > normalized.SelectedPaths.Count &&
            normalized.SelectedPaths.Count >= ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            ShowStatusBanner(
                Loc.Format("Str_Launcher_SelectionTruncated", normalized.SelectedPaths.Count, totalCount),
                isWarning: true);
        }

        ShowAndFocus(validated.CursorPosition, validated.ExplorerWindowHandle);
    }

    internal void ShowQuickLaunch(QuickLaunchContext context)
    {
        _currentEntryKind = LauncherEntryKind.QuickLaunch;
        _activeSessionId = context.SessionId;
        _hasCapturedDirectory = !string.IsNullOrWhiteSpace(context.CapturedDirectory) &&
                                Directory.Exists(context.CapturedDirectory);
        _hasManualDirectoryOverride = false;
        _recentDirectoriesSnapshot = context.RecentDirectories;

        SelectInitialTargetForEntry(LauncherEntryKind.QuickLaunch);

        var activeTarget = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(activeTarget);
        var requiresWorkingDir = activeTarget?.GetLaunchCapabilities(activeMode?.Id).RequiresWorkingDirectory ?? true;

        var resolvedDir = WorkingDirectoryResolver.Resolve(
            capturedDirectory: context.CapturedDirectory,
            configuredDefaultDirectory: context.ConfiguredDefaultDirectory,
            recentDirectories: context.RecentDirectories,
            userProfileDirectory: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            requiresWorkingDirectory: requiresWorkingDir);

        _isUnboundWorkspace = resolvedDir.IsUnbound;
        var initialCwd = resolvedDir.Directory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        PrepareContext(initialCwd, [], isUnbound: resolvedDir.IsUnbound);

        if (context.CapturedSelection is not null)
        {
            InsertOrReplaceSelectedTextCapsule(context.CapturedSelection, showTruncationBanner: true);
        }

        ShowAndFocus(cursorPosition: null, explorerWindowHandle: 0);
    }

    public bool TryAttachCapturedSelection(long sessionId, CapturedSelectionText captured)
    {
        if (!IsVisible || _activeSessionId != sessionId)
        {
            return false;
        }

        InsertOrReplaceSelectedTextCapsule(captured, showTruncationBanner: true);
        return true;
    }

    public void ShowError(string message)
    {
        ShowStatusBanner(message);
        if (!IsVisible)
        {
            ShowAndFocus(cursorPosition: null, explorerWindowHandle: 0);
        }
    }

    private void SelectInitialTargetForEntry(LauncherEntryKind entryKind)
    {
        var preferredId = EntryTargetResolver.ResolveInitialTargetId(entryKind, _settings, _targets)
            ?? _targets.FirstOrDefault()?.Id
            ?? "pi";
        if (!string.Equals(_selectedTargetId, preferredId, StringComparison.OrdinalIgnoreCase))
        {
            _selectedTargetId = preferredId;
            RebuildTargetOptions();
        }
    }

    private static readonly Geometry FolderIconGeometry =
        Geometry.Parse("M1.5,3.5 C1.5,2.67 2.17,2 3,2 L6.1,2 L7.5,3.6 L13,3.6 C13.83,3.6 14.5,4.27 14.5,5.1 L14.5,11.5 C14.5,12.33 13.83,13 13,13 L3,13 C2.17,13 1.5,12.33 1.5,11.5 Z");
    private static readonly Geometry GlobalContextIconGeometry =
        Geometry.Parse("M7.5,1.5 A6,6 0 1 0 7.5,13.5 A6,6 0 1 0 7.5,1.5 Z M1.8,7.5 L13.2,7.5 M7.5,1.5 C5.6,3.4 5.6,11.6 7.5,13.5 M7.5,1.5 C9.4,3.4 9.4,11.6 7.5,13.5");

    private void PrepareContext(string cwd, IReadOnlyList<string> selectedPaths, bool isUnbound)
    {
        _workingDirectory = cwd;
        _isUnboundWorkspace = isUnbound;
        UpdateFolderHeaderDisplay();

        _capsules.Clear();
        foreach (var path in selectedPaths)
        {
            var isDir = Directory.Exists(path);
            var display = ContextSelectionNormalizer.ToContextDisplayPath(cwd, path);
            _capsules.Add(new ContextCapsuleItem(
                Kind: isDir ? CapsuleKind.Directory : CapsuleKind.File,
                Key: path,
                DisplayPath: isDir ? display + "\\" : display,
                ToolTipText: path,
                FullPath: path,
                RawText: null));
        }

        CapsulesScrollViewer.Visibility = _capsules.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        PromptTextBox.Text = string.Empty;
        PlaceholderText.Visibility = Visibility.Visible;
        CloseAllPopups();
        CloseTemplatePanel();
        HideStatusBanner();
        UpdateActionButtons();
        UpdateLayout();
    }

    private void UpdateFolderHeaderDisplay()
    {
        if (_isUnboundWorkspace)
        {
            FolderIconPath.Data = GlobalContextIconGeometry;
            FolderNameText.Text = Loc.Get("Str_Launcher_GlobalContext");
            FolderPathText.Text = Loc.Get("Str_Launcher_UnboundDirectoryHint");
            FolderHeaderButton.ToolTip = Loc.Get("Str_Launcher_SwitchDirectoryToolTip");
            return;
        }

        FolderIconPath.Data = FolderIconGeometry;
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(_workingDirectory));
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = _workingDirectory;
        }

        FolderNameText.Text = folderName;
        FolderPathText.Text = string.Equals(folderName, _workingDirectory, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : _workingDirectory;
        FolderHeaderButton.ToolTip = Loc.Format("Str_Launcher_CurrentDirectoryToolTip", _workingDirectory);
    }

    private void InsertOrReplaceSelectedTextCapsule(CapturedSelectionText captured, bool showTruncationBanner)
    {
        var existingIndex = -1;
        for (var i = 0; i < _capsules.Count; i++)
        {
            if (_capsules[i].IsSelectedText)
            {
                existingIndex = i;
                break;
            }
        }

        var display = Loc.Format("Str_Launcher_SelectedTextCapsuleLabel", captured.LineCount, captured.ClampedLength);
        var capsule = new ContextCapsuleItem(
            Kind: CapsuleKind.SelectedText,
            Key: SelectedTextCapsuleKey,
            DisplayPath: display,
            ToolTipText: captured.PreviewText,
            FullPath: null,
            RawText: captured.Text);

        if (existingIndex >= 0)
        {
            _capsules[existingIndex] = capsule;
        }
        else
        {
            _capsules.Insert(0, capsule);
        }

        CapsulesScrollViewer.Visibility = _capsules.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (showTruncationBanner && captured.WasTruncated)
        {
            ShowStatusBanner(
                Loc.Format("Str_Launcher_SelectedTextTruncated", SelectionCapturePolicy.MaxSelectedTextLength),
                isWarning: true);
        }

        UpdateActionButtons();
    }

    private void ShowAndFocus(ScreenPoint? cursorPosition, long explorerWindowHandle)
    {
        _suppressDeactivateHide = true;
        try
        {
            // Placement may have shrunk the window to fit a smaller monitor last time.
            Width = GetDesiredWindowWidth();
            if (!IsVisible)
            {
                Show();
            }

            UpdateLayout();
            WindowPlacementHelper.PlaceLauncherWindow(
                this,
                cursorPosition,
                explorerWindowHandle,
                _settings.ResolvePlacementMode(_currentEntryKind));
            WindowPlacementHelper.ForceForeground(this);
            FocusPromptInput();

            _ = Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() =>
                {
                    WindowPlacementHelper.ForceForeground(this);
                    FocusPromptInput();
                    _suppressDeactivateHide = false;
                }));
        }
        catch
        {
            _suppressDeactivateHide = false;
            throw;
        }
    }

    private void FocusPromptInput()
    {
        _ = Keyboard.Focus(PromptTextBox);
        PromptTextBox.Focus();
        PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
    }

    private void HideLauncher()
    {
        _activeSessionId++;
        FileDropOverlay.Visibility = Visibility.Collapsed;
        CloseAllPopups();
        CloseTemplatePanel();
        if (IsVisible)
        {
            Hide();
        }
    }

    private void CloseAllPopups()
    {
        FolderDropdownPopup.IsOpen = false;
        SettingsDropdownPopup.IsOpen = false;
        TargetDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = false;
    }

    private TargetProfile? GetSelectedTarget() =>
        _targets.FirstOrDefault(t =>
            string.Equals(t.Id, _selectedTargetId, StringComparison.OrdinalIgnoreCase))
        ?? _targets.FirstOrDefault();

    private CliLaunchModeOption? GetEffectiveLaunchMode(TargetProfile? target)
    {
        if (target is null || target.LaunchModes.Count == 0)
        {
            return null;
        }

        _selectedLaunchModesByTarget.TryGetValue(target.Id, out var selectedModeId);
        return target.ResolveLaunchMode(selectedModeId);
    }

    private string? GetEffectiveSelectedModelId(TargetProfile? target, string? launchModeId = null)
    {
        if (target is null ||
            !target.GetLaunchCapabilities(launchModeId).SupportsModelSelection ||
            target.Models.Count == 0)
        {
            return null;
        }

        if (!_selectedModelsByTarget.TryGetValue(target.Id, out var selectedId) ||
            string.IsNullOrWhiteSpace(selectedId))
        {
            return null;
        }

        var matched = target.Models.FirstOrDefault(m =>
            string.Equals(m.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        return matched?.Id;
    }

    private void SubmitPrompt(LaunchMode requestedMode)
    {
        var target = GetSelectedTarget();
        if (target is null)
        {
            ShowStatusBanner(Loc.Get("Str_Launcher_NoAvailableAgent"));
            return;
        }

        var activeLaunchMode = GetEffectiveLaunchMode(target);
        var capabilities = target.GetLaunchCapabilities(activeLaunchMode?.Id);

        var effectiveMode = requestedMode;
        if (!capabilities.SupportsAutoSend)
        {
            effectiveMode = LaunchMode.OpenAgent;
        }
        else if (effectiveMode == LaunchMode.OpenAgent && !capabilities.SupportsOpenAgent)
        {
            if (!HasPromptContent())
            {
                ShowStatusBanner(Loc.Format(
                    "Str_Launcher_OneShotRequiresInput",
                    activeLaunchMode?.Label ?? Loc.Get("Str_Launcher_CurrentModeFallback")));
                return;
            }

            effectiveMode = LaunchMode.SendTask;
        }

        if (effectiveMode == LaunchMode.SendTask && !HasPromptContent())
        {
            return;
        }

        var selectedPaths = _capsules
            .Where(c => !c.IsSelectedText && !string.IsNullOrWhiteSpace(c.FullPath))
            .Select(c => c.FullPath!)
            .ToArray();
        var selectedText = _capsules.FirstOrDefault(c => c.IsSelectedText)?.RawText;
        var payload = new InvocationPayload(
            Cwd: _workingDirectory,
            SelectedPaths: selectedPaths,
            Prompt: PromptTextBox.Text,
            TargetId: target.Id,
            Mode: effectiveMode,
            ModelId: GetEffectiveSelectedModelId(target, activeLaunchMode?.Id),
            CliLaunchModeId: activeLaunchMode?.Id,
            SelectedText: selectedText);

        HideLauncher();
        _ = ExecuteLaunchAsync(target, payload);
    }

    private async Task ExecuteLaunchAsync(TargetProfile target, InvocationPayload payload)
    {
        try
        {
            await _onLaunch(target, payload);
        }
        catch (Exception exception)
        {
            _ = Dispatcher.InvokeAsync(() =>
                ShowError(Loc.Format("Str_Launcher_LaunchFailed", target.DisplayName, exception.Message)));
        }
    }

    private void CycleTarget(int delta)
    {
        if (_targets.Count <= 1)
        {
            return;
        }

        var currentIndex = -1;
        for (var i = 0; i < _targets.Count; i++)
        {
            if (string.Equals(_targets[i].Id, _selectedTargetId, StringComparison.OrdinalIgnoreCase))
            {
                currentIndex = i;
                break;
            }
        }

        var nextIndex = ((currentIndex < 0 ? 0 : currentIndex) + delta + _targets.Count) % _targets.Count;
        SelectTarget(_targets[nextIndex].Id);
    }

    private void SelectTarget(string targetId)
    {
        if (string.Equals(_selectedTargetId, targetId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedTargetId = targetId;
        SyncWorkspaceBindingForCurrentTarget();
        RebuildTargetOptions();
        _onTargetChanged(_currentEntryKind, targetId);
    }

    private void SyncWorkspaceBindingForCurrentTarget()
    {
        if (_currentEntryKind != LauncherEntryKind.QuickLaunch ||
            _hasCapturedDirectory ||
            _hasManualDirectoryOverride)
        {
            return;
        }

        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        var requiresWorkingDir = target?.GetLaunchCapabilities(activeMode?.Id).RequiresWorkingDirectory ?? true;
        var resolved = WorkingDirectoryResolver.Resolve(
            capturedDirectory: null,
            configuredDefaultDirectory: _settings.QuickLaunchDefaultDirectory,
            recentDirectories: _recentDirectoriesSnapshot,
            userProfileDirectory: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            requiresWorkingDirectory: requiresWorkingDir);

        _isUnboundWorkspace = resolved.IsUnbound;
        if (!string.IsNullOrWhiteSpace(resolved.Directory))
        {
            _workingDirectory = resolved.Directory;
        }

        UpdateFolderHeaderDisplay();
        RefreshFileCapsuleDisplayPaths();
    }

    private static readonly Geometry TerminalTargetIconGeometry =
        Geometry.Parse("M2,3 L6,7 L2,11 M7.5,11 L12.5,11");
    private static readonly Geometry DesktopTargetIconGeometry =
        Geometry.Parse("M1.5,3 C1.5,2.2 2.2,1.5 3,1.5 L12,1.5 C12.8,1.5 13.5,2.2 13.5,3 L13.5,11 C13.5,11.8 12.8,12.5 12,12.5 L3,12.5 C2.2,12.5 1.5,11.8 1.5,11 Z M1.5,4.8 L13.5,4.8");

    private void RebuildTargetOptions()
    {
        _targetOptions.Clear();
        TargetProfile? active = null;
        foreach (var target in _targets)
        {
            var isSelected = string.Equals(target.Id, _selectedTargetId, StringComparison.OrdinalIgnoreCase);
            if (isSelected)
            {
                active = target;
            }

            var caps = target.LaunchCapabilities;
            string kindHint;
            if (target.IsDesktopApp)
            {
                kindHint = !caps.SupportsAutoSend
                    ? (caps.SupportsPrefillOnOpen
                        ? Loc.Get("Str_Launcher_Kind_DesktopPrefill")
                        : Loc.Get("Str_Launcher_Kind_DesktopClipboard"))
                    : Loc.Get("Str_Launcher_Kind_Desktop");
            }
            else
            {
                kindHint = !caps.SupportsAutoSend && !caps.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_Kind_CliClipboard")
                    : Loc.Get("Str_Launcher_Kind_Cli");
            }

            _targetOptions.Add(new TargetOptionItem(
                Id: target.Id,
                DisplayName: target.DisplayName,
                ExecutableHint: kindHint,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        active ??= _targets.FirstOrDefault();
        SelectedTargetNameText.Text = active?.DisplayName ?? "Agent";
        SelectedTargetIconPath.Data = active?.IsDesktopApp == true
            ? DesktopTargetIconGeometry
            : TerminalTargetIconGeometry;
        RebuildLaunchModeOptions();
        RebuildModelOptions();
        UpdateActionButtons();
        UpdateBottomBarLayout();
    }

    private void RebuildLaunchModeOptions()
    {
        _launchModeOptions.Clear();
        var target = GetSelectedTarget();
        var showLaunchModePicker = target is not null && target.HasMultipleLaunchModes;

        LaunchModeDropdownButton.Visibility = showLaunchModePicker ? Visibility.Visible : Visibility.Collapsed;

        if (!showLaunchModePicker || target is null)
        {
            LaunchModeDropdownPopup.IsOpen = false;
            return;
        }

        var activeMode = GetEffectiveLaunchMode(target) ?? target.LaunchModes[0];
        var defaultMode = target.LaunchModes[0];
        foreach (var mode in target.LaunchModes)
        {
            var isSelected = string.Equals(mode.Id, activeMode.Id, StringComparison.OrdinalIgnoreCase);
            _launchModeOptions.Add(new LaunchModeOptionItem(
                Id: mode.Id,
                Label: string.IsNullOrWhiteSpace(mode.Label) ? mode.Id : mode.Label,
                Description: mode.Description,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        var isDefaultMode = string.Equals(activeMode.Id, defaultMode.Id, StringComparison.OrdinalIgnoreCase);
        SelectedLaunchModeText.Text = string.IsNullOrWhiteSpace(activeMode.Label) ? activeMode.Id : activeMode.Label;
        SelectedLaunchModeText.SetResourceReference(
            TextBlock.ForegroundProperty,
            isDefaultMode ? "TextSecondary" : "TextPrimary");
        LaunchModeDropdownButton.ToolTip = string.IsNullOrWhiteSpace(activeMode.Description)
            ? Loc.Format("Str_Launcher_LaunchModeToolTipSimple", SelectedLaunchModeText.Text)
            : Loc.Format("Str_Launcher_LaunchModeToolTipDesc", SelectedLaunchModeText.Text, activeMode.Description);
    }

    private void SelectLaunchMode(string modeId)
    {
        var target = GetSelectedTarget();
        if (target is null || !target.HasMultipleLaunchModes)
        {
            return;
        }

        var matched = target.LaunchModes.FirstOrDefault(m =>
            string.Equals(m.Id, modeId, StringComparison.OrdinalIgnoreCase));
        if (matched is null)
        {
            return;
        }

        var current = GetEffectiveLaunchMode(target);
        if (current is not null && string.Equals(current.Id, matched.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedLaunchModesByTarget[target.Id] = matched.Id;
        RebuildLaunchModeOptions();
        RebuildModelOptions();
        UpdateActionButtons();
        UpdateBottomBarLayout();
        _onLaunchModeChanged(target.Id, matched.Id);
    }

    private void CycleLaunchMode(int delta)
    {
        var target = GetSelectedTarget();
        if (target is null || !target.HasMultipleLaunchModes)
        {
            return;
        }

        var current = GetEffectiveLaunchMode(target);
        var currentIndex = 0;
        if (current is not null)
        {
            for (var i = 0; i < target.LaunchModes.Count; i++)
            {
                if (string.Equals(target.LaunchModes[i].Id, current.Id, StringComparison.OrdinalIgnoreCase))
                {
                    currentIndex = i;
                    break;
                }
            }
        }

        var nextIndex = (currentIndex + delta + target.LaunchModes.Count) % target.LaunchModes.Count;
        SelectLaunchMode(target.LaunchModes[nextIndex].Id);
    }

    private void RebuildModelOptions()
    {
        _modelOptions.Clear();
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        var showModelPicker = target is not null &&
            target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection &&
            target.Models.Count > 0;

        ModelDropdownButton.Visibility = showModelPicker ? Visibility.Visible : Visibility.Collapsed;

        if (!showModelPicker || target is null)
        {
            ModelDropdownPopup.IsOpen = false;
            return;
        }

        var activeModelId = GetEffectiveSelectedModelId(target, activeMode?.Id);
        var isDefaultSelected = string.IsNullOrEmpty(activeModelId);

        _modelOptions.Add(new ModelOptionItem(
            Id: string.Empty,
            DisplayName: Loc.Get("Str_Launcher_DefaultModel"),
            ProviderHint: Loc.Get("Str_Launcher_DefaultModelHint"),
            ToolTipText: Loc.Get("Str_Launcher_DefaultModelToolTip"),
            IsSelected: isDefaultSelected,
            CheckVisibility: isDefaultSelected ? Visibility.Visible : Visibility.Collapsed));

        ModelOption? selectedModelOption = null;
        foreach (var model in target.Models)
        {
            var isSelected = !isDefaultSelected &&
                string.Equals(model.Id, activeModelId, StringComparison.OrdinalIgnoreCase);
            if (isSelected)
            {
                selectedModelOption = model;
            }

            _modelOptions.Add(new ModelOptionItem(
                Id: model.Id,
                DisplayName: ModelSelectionHelper.FormatShortDisplayName(model),
                ProviderHint: ModelSelectionHelper.FormatProviderHint(model.Id),
                ToolTipText: model.Id,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        if (selectedModelOption is null)
        {
            SelectedModelNameText.Text = Loc.Get("Str_Launcher_DefaultModel");
            SelectedModelNameText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            ModelDropdownButton.ToolTip = Loc.Get("Str_Launcher_ModelCurrentDefaultToolTip");
        }
        else
        {
            SelectedModelNameText.Text = ModelSelectionHelper.FormatShortDisplayName(selectedModelOption);
            SelectedModelNameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            ModelDropdownButton.ToolTip = Loc.Format("Str_Launcher_ModelCurrentToolTip", selectedModelOption.Id);
        }
    }

    private void UpdateBottomBarLayout()
    {
        var hasModePicker = LaunchModeDropdownButton.Visibility == Visibility.Visible;
        var hasModelPicker = ModelDropdownButton.Visibility == Visibility.Visible;
        var widthBonus = (_launcherBaseWidth - LauncherWidthModes.StandardWindowWidth) / 4;

        double targetMaxWidth;
        double modelMaxWidth;
        if (hasModePicker && hasModelPicker)
        {
            targetMaxWidth = 104;
            modelMaxWidth = 104;
        }
        else if (hasModePicker || hasModelPicker)
        {
            targetMaxWidth = 140;
            modelMaxWidth = 140;
        }
        else
        {
            targetMaxWidth = 168;
            modelMaxWidth = 140;
        }

        SelectedTargetNameText.MaxWidth = Math.Max(72, targetMaxWidth + widthBonus);
        SelectedModelNameText.MaxWidth = Math.Max(72, modelMaxWidth + widthBonus);
    }

    private void SelectModel(string? modelId)
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        if (target is null || !target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection)
        {
            return;
        }

        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(modelId))
        {
            normalized = target.Models
                .FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))
                ?.Id;
        }

        var current = GetEffectiveSelectedModelId(target, activeMode?.Id);
        if (string.Equals(current, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedModelsByTarget[target.Id] = normalized;
        RebuildModelOptions();
        UpdateActionButtons();
        UpdateBottomBarLayout();
        _onModelChanged(target.Id, normalized);
    }

    private void CycleModel(int delta)
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        if (target is null ||
            !target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection ||
            target.Models.Count == 0)
        {
            return;
        }

        var totalChoices = target.Models.Count + 1; // index 0 = default (null)
        var current = GetEffectiveSelectedModelId(target, activeMode?.Id);
        var currentIndex = 0;
        if (!string.IsNullOrEmpty(current))
        {
            for (var i = 0; i < target.Models.Count; i++)
            {
                if (string.Equals(target.Models[i].Id, current, StringComparison.OrdinalIgnoreCase))
                {
                    currentIndex = i + 1;
                    break;
                }
            }
        }

        var nextIndex = (currentIndex + delta + totalChoices) % totalChoices;
        var nextModelId = nextIndex == 0 ? null : target.Models[nextIndex - 1].Id;
        SelectModel(nextModelId);
    }

    private bool HasPromptContent() =>
        !string.IsNullOrWhiteSpace(PromptTextBox.Text) || _capsules.Count > 0;

    private void UpdateActionButtons()
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        var capabilities = target?.GetLaunchCapabilities(activeMode?.Id)
            ?? new TargetLaunchCapabilities(SupportsAutoSend: true, SupportsPrefillOnOpen: false);
        var hasContent = HasPromptContent();

        if (capabilities.SupportsAutoSend)
        {
            if (capabilities.SupportsOpenAgent)
            {
                OpenAgentButton.Visibility = Visibility.Visible;
                OpenAgentButtonText.Text = Loc.Get("Str_Launcher_Btn_OpenAgent");
                OpenAgentButton.ToolTip = hasContent
                    ? (capabilities.SupportsPrefillOnOpen
                        ? Loc.Get("Str_Launcher_OpenAgentToolTip_Prefill")
                        : Loc.Get("Str_Launcher_OpenAgentToolTip_Clipboard"))
                    : Loc.Get("Str_Launcher_OpenAgentToolTip_Direct");

                SendTaskButton.IsEnabled = hasContent;
                SendTaskButtonText.Text = Loc.Get("Str_Launcher_Btn_SendTask");
                SendTaskButton.ToolTip = hasContent
                    ? Loc.Get("Str_Launcher_SendTaskToolTip_Ready")
                    : Loc.Get("Str_Launcher_SendTaskToolTip_Empty");
            }
            else
            {
                OpenAgentButton.Visibility = Visibility.Collapsed;
                SendTaskButton.IsEnabled = hasContent;
                SendTaskButtonText.Text = Loc.Get("Str_Launcher_Btn_RunTask");
                var exitHint = _nonInteractiveExitBehavior switch
                {
                    NonInteractiveExitBehaviors.HoldOnError => Loc.Get("Str_Launcher_ExitHint_HoldOnError"),
                    NonInteractiveExitBehaviors.AutoClose => Loc.Get("Str_Launcher_ExitHint_AutoClose"),
                    _ => Loc.Get("Str_Launcher_ExitHint_AlwaysHold"),
                };
                SendTaskButton.ToolTip = hasContent
                    ? Loc.Format("Str_Launcher_RunTaskToolTip_Ready", exitHint)
                    : Loc.Get("Str_Launcher_RunTaskToolTip_Empty");
            }
        }
        else
        {
            OpenAgentButton.Visibility = Visibility.Collapsed;
            SendTaskButton.IsEnabled = true;
            SendTaskButtonText.Text = hasContent
                ? (capabilities.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_Btn_OpenAndPrefill")
                    : Loc.Get("Str_Launcher_Btn_CopyAndOpen"))
                : Loc.Get("Str_Launcher_Btn_OpenAgent");
            SendTaskButton.ToolTip = hasContent
                ? (capabilities.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_OpenOnlyToolTip_Prefill")
                    : Loc.Get("Str_Launcher_OpenOnlyToolTip_Clipboard"))
                : Loc.Get("Str_Launcher_OpenOnlyToolTip_Direct");
        }
    }

    private void UpdateTemplateSuggestions()
    {
        var text = PromptTextBox.Text;
        if (string.IsNullOrEmpty(text) || !text.StartsWith('/'))
        {
            CloseTemplatePanel();
            return;
        }

        if (text.Any(char.IsWhiteSpace))
        {
            CloseTemplatePanel();
            return;
        }

        var query = text;
        var matches = _templates
            .Where(t =>
                t.Trigger.StartsWith(query, StringComparison.OrdinalIgnoreCase) ||
                t.Trigger.Contains(query[1..], StringComparison.OrdinalIgnoreCase) ||
                (query.Length > 1 && t.Title.Contains(query[1..], StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        if (matches.Length == 0)
        {
            CloseTemplatePanel();
            return;
        }

        _filteredTemplates.Clear();
        foreach (var item in matches)
        {
            _filteredTemplates.Add(item);
        }

        TemplateListBox.SelectedIndex = 0;
        TemplatePanel.Visibility = Visibility.Visible;
    }

    private void CloseTemplatePanel()
    {
        TemplatePanel.Visibility = Visibility.Collapsed;
        _filteredTemplates.Clear();
    }

    private void ApplySelectedTemplate()
    {
        if (TemplateListBox.SelectedItem is not PromptTemplate selected)
        {
            return;
        }

        PromptTextBox.Text = selected.Trigger + " ";
        PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
        CloseTemplatePanel();
        FocusPromptInput();
    }

    private void ShowStatusBanner(string message, bool isWarning = false)
    {
        StatusBanner.SetResourceReference(Border.BackgroundProperty, isWarning ? "WarningBg" : "DangerBg");
        StatusBanner.SetResourceReference(Border.BorderBrushProperty, isWarning ? "WarningBorder" : "DangerBorder");
        StatusBannerText.SetResourceReference(TextBlock.ForegroundProperty, isWarning ? "WarningFg" : "DangerFg");
        StatusBannerText.Text = message;
        StatusBanner.Visibility = Visibility.Visible;
    }

    private void HideStatusBanner()
    {
        StatusBannerText.Text = string.Empty;
        StatusBanner.Visibility = Visibility.Collapsed;
    }

    private static CustomPopupPlacement[] PlaceSettingsPopupRightAligned(
        System.Windows.Size popupSize,
        System.Windows.Size targetSize,
        System.Windows.Point offset)
    {
        // Account for the 8px shadow margin around the popup Border
        const double shadowMargin = 8;
        var x = targetSize.Width - popupSize.Width + shadowMargin;
        var belowY = targetSize.Height - 2;
        var aboveY = -popupSize.Height + 2;
        return
        [
            new CustomPopupPlacement(new System.Windows.Point(x, belowY), PopupPrimaryAxis.Vertical),
            new CustomPopupPlacement(new System.Windows.Point(x, aboveY), PopupPrimaryAxis.Vertical),
        ];
    }

    private void OnPromptTextChanged(object sender, TextChangedEventArgs e)
    {
        PlaceholderText.Visibility = string.IsNullOrEmpty(PromptTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateTemplateSuggestions();
        UpdateActionButtons();
    }

    private void OnPromptPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var templateOpen = TemplatePanel.Visibility == Visibility.Visible && _filteredTemplates.Count > 0;

        if (templateOpen)
        {
            if (e.Key == Key.Down)
            {
                TemplateListBox.SelectedIndex = (TemplateListBox.SelectedIndex + 1) % _filteredTemplates.Count;
                TemplateListBox.ScrollIntoView(TemplateListBox.SelectedItem);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up)
            {
                TemplateListBox.SelectedIndex =
                    (TemplateListBox.SelectedIndex - 1 + _filteredTemplates.Count) % _filteredTemplates.Count;
                TemplateListBox.ScrollIntoView(TemplateListBox.SelectedItem);
                e.Handled = true;
                return;
            }

            if (e.Key is Key.Enter or Key.Tab)
            {
                ApplySelectedTemplate();
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Enter)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                var caret = PromptTextBox.CaretIndex;
                var current = PromptTextBox.Text;
                var selectionLength = PromptTextBox.SelectionLength;
                PromptTextBox.Text = current.Remove(caret, selectionLength).Insert(caret, "\n");
                PromptTextBox.CaretIndex = caret + 1;
                e.Handled = true;
                return;
            }

            e.Handled = true;
            var mode = Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
                ? LaunchMode.OpenAgent
                : LaunchMode.SendTask;
            SubmitPrompt(mode);
            return;
        }

        if (e.Key == Key.Tab)
        {
            CloseAllPopups();
            var delta = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
            CycleTarget(delta);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.System && e.SystemKey == Key.L && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            CloseAllPopups();
            CycleLaunchMode(1);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.System && e.SystemKey == Key.M && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            CloseAllPopups();
            CycleModel(1);
            e.Handled = true;
        }
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (FolderDropdownPopup.IsOpen ||
                SettingsDropdownPopup.IsOpen ||
                TargetDropdownPopup.IsOpen ||
                LaunchModeDropdownPopup.IsOpen ||
                ModelDropdownPopup.IsOpen)
            {
                CloseAllPopups();
                FocusPromptInput();
            }
            else if (TemplatePanel.Visibility == Visibility.Visible)
            {
                CloseTemplatePanel();
            }
            else
            {
                HideLauncher();
            }
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isPrewarming || _suppressDeactivateHide ||
            FolderDropdownPopup.IsOpen ||
            SettingsDropdownPopup.IsOpen ||
            TargetDropdownPopup.IsOpen ||
            LaunchModeDropdownPopup.IsOpen ||
            ModelDropdownPopup.IsOpen)
        {
            return;
        }

        if (!_hideOnDeactivate)
        {
            CloseAllPopups();
            return;
        }

        HideLauncher();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideLauncher();
        }
    }

    private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            CloseAllPopups();
            DragMove();
        }
    }

    private void OnWindowPreviewDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            FileDropOverlay.Visibility = Visibility.Visible;
            e.Handled = true;
        }
        else
        {
            FileDropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowPreviewDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        var position = e.GetPosition(LauncherCardBorder);
        if (position.X <= 0 ||
            position.Y <= 0 ||
            position.X >= LauncherCardBorder.ActualWidth ||
            position.Y >= LauncherCardBorder.ActualHeight)
        {
            FileDropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowPreviewDrop(object sender, System.Windows.DragEventArgs e)
    {
        FileDropOverlay.Visibility = Visibility.Collapsed;
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            return;
        }

        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] droppedPaths &&
            droppedPaths.Length > 0)
        {
            AppendDroppedPaths(droppedPaths);
            e.Handled = true;
        }
    }

    private void AppendDroppedPaths(IEnumerable<string> droppedPaths)
    {
        var existing = new HashSet<string>(
            _capsules
                .Where(c => !c.IsSelectedText && !string.IsNullOrWhiteSpace(c.FullPath))
                .Select(c => c.FullPath!),
            StringComparer.OrdinalIgnoreCase);
        var normalizedCwd = NormalizeLocalPath(_workingDirectory);

        var candidates = new List<string>();
        foreach (var raw in droppedPaths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            string normalized;
            try
            {
                normalized = NormalizeLocalPath(raw);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!File.Exists(normalized) && !Directory.Exists(normalized))
            {
                continue;
            }

            if (!_isUnboundWorkspace && string.Equals(normalized, normalizedCwd, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (existing.Add(normalized))
            {
                candidates.Add(normalized);
            }
        }

        if (candidates.Count == 0)
        {
            FocusPromptInput();
            return;
        }

        var currentFileCount = _capsules.Count(c => !c.IsSelectedText);
        var availableSlots = Math.Max(0, ExplorerActivationProtocol.MaximumSelectedPathCount - currentFileCount);
        var toAdd = candidates.Take(availableSlots).ToList();

        foreach (var path in toAdd)
        {
            var isDir = Directory.Exists(path);
            var display = ContextSelectionNormalizer.ToContextDisplayPath(_workingDirectory, path);
            _capsules.Add(new ContextCapsuleItem(
                Kind: isDir ? CapsuleKind.Directory : CapsuleKind.File,
                Key: path,
                DisplayPath: isDir ? display + "\\" : display,
                ToolTipText: path,
                FullPath: path,
                RawText: null));
        }

        CapsulesScrollViewer.Visibility = _capsules.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (candidates.Count > availableSlots)
        {
            var attemptedTotal = currentFileCount + candidates.Count;
            ShowStatusBanner(
                Loc.Format("Str_Launcher_SelectionTruncated", ExplorerActivationProtocol.MaximumSelectedPathCount, attemptedTotal),
                isWarning: true);
        }

        UpdateActionButtons();
        FocusPromptInput();
    }

    private void RefreshFileCapsuleDisplayPaths()
    {
        for (var i = 0; i < _capsules.Count; i++)
        {
            var capsule = _capsules[i];
            if (capsule.IsSelectedText || string.IsNullOrWhiteSpace(capsule.FullPath))
            {
                continue;
            }

            var display = _isUnboundWorkspace
                ? capsule.FullPath
                : ContextSelectionNormalizer.ToContextDisplayPath(_workingDirectory, capsule.FullPath);
            _capsules[i] = capsule with
            {
                DisplayPath = capsule.IsDirectory ? display + "\\" : display,
            };
        }
    }

    private void SwitchWorkingDirectory(string newDirectory)
    {
        if (string.IsNullOrWhiteSpace(newDirectory) || !Directory.Exists(newDirectory))
        {
            return;
        }

        var normalized = WorkingDirectoryResolver.NormalizeDirectoryPath(newDirectory);
        _workingDirectory = normalized;
        _isUnboundWorkspace = false;
        _hasManualDirectoryOverride = true;
        _recentDirectoriesSnapshot = WorkingDirectoryResolver.UpdateRecentDirectories(_recentDirectoriesSnapshot, normalized);

        // Remove any file capsule that equals the new working directory itself
        for (var i = _capsules.Count - 1; i >= 0; i--)
        {
            var item = _capsules[i];
            if (!item.IsSelectedText &&
                !string.IsNullOrWhiteSpace(item.FullPath) &&
                string.Equals(item.FullPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _capsules.RemoveAt(i);
            }
        }

        CapsulesScrollViewer.Visibility = _capsules.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateFolderHeaderDisplay();
        RefreshFileCapsuleDisplayPaths();
        UpdateActionButtons();
        _onWorkingDirectoryChanged?.Invoke(normalized);
    }

    private void RebuildFolderOptions()
    {
        _folderOptions.Clear();

        var configuredDefault = _settings.QuickLaunchDefaultDirectory;
        var hasValidDefault = !string.IsNullOrWhiteSpace(configuredDefault) && Directory.Exists(configuredDefault);
        var normalizedDefault = hasValidDefault
            ? WorkingDirectoryResolver.NormalizeDirectoryPath(configuredDefault!)
            : null;

        var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (normalizedDefault is not null && addedPaths.Add(normalizedDefault))
        {
            var isSelected = !_isUnboundWorkspace &&
                string.Equals(_workingDirectory, normalizedDefault, StringComparison.OrdinalIgnoreCase);
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(normalizedDefault),
                FullPath: normalizedDefault,
                DefaultBadgeVisibility: Visibility.Visible,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        var recentList = RecentDirectoryStore.LoadExisting();
        _recentDirectoriesSnapshot = recentList;
        foreach (var path in recentList.Take(8))
        {
            if (!addedPaths.Add(path))
            {
                continue;
            }

            var isSelected = !_isUnboundWorkspace &&
                string.Equals(_workingDirectory, path, StringComparison.OrdinalIgnoreCase);
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(path),
                FullPath: path,
                DefaultBadgeVisibility: Visibility.Collapsed,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        if (!_isUnboundWorkspace &&
            Directory.Exists(_workingDirectory) &&
            addedPaths.Add(_workingDirectory))
        {
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(_workingDirectory),
                FullPath: _workingDirectory,
                DefaultBadgeVisibility: Visibility.Collapsed,
                IsSelected: true,
                CheckVisibility: Visibility.Visible));
        }

        FolderDropdownDivider.Visibility = _folderOptions.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static string FormatFolderDisplayName(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return string.IsNullOrWhiteSpace(name) ? path : name;
    }

    private static string NormalizeLocalPath(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }

    private void OnRemoveCapsuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string key })
        {
            var item = _capsules.FirstOrDefault(c =>
                string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
            if (item is not null)
            {
                _capsules.Remove(item);
                CapsulesScrollViewer.Visibility = _capsules.Count > 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                UpdateActionButtons();
            }
        }

        FocusPromptInput();
    }

    private void OnFolderHeaderButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _folderPopupClosedTick < 180)
        {
            return;
        }

        SettingsDropdownPopup.IsOpen = false;
        TargetDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = false;

        if (!FolderDropdownPopup.IsOpen)
        {
            RebuildFolderOptions();
        }

        FolderDropdownPopup.IsOpen = !FolderDropdownPopup.IsOpen;
    }

    private void OnFolderDropdownClosed(object? sender, EventArgs e)
    {
        _folderPopupClosedTick = Environment.TickCount64;
    }

    private void OnFolderOptionClick(object sender, RoutedEventArgs e)
    {
        FolderDropdownPopup.IsOpen = false;
        if (sender is System.Windows.Controls.Button { Tag: string folderPath })
        {
            SwitchWorkingDirectory(folderPath);
        }

        FocusPromptInput();
    }

    private void OnBrowseFolderMenuClick(object sender, RoutedEventArgs e)
    {
        FolderDropdownPopup.IsOpen = false;
        _suppressDeactivateHide = true;
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = Loc.Get("Str_Launcher_ChooseFolderTitle"),
                InitialDirectory = Directory.Exists(_workingDirectory)
                    ? _workingDirectory
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };

            if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
            {
                SwitchWorkingDirectory(dialog.FolderName);
            }
        }
        finally
        {
            _suppressDeactivateHide = false;
            WindowPlacementHelper.ForceForeground(this);
            FocusPromptInput();
        }
    }

    private void OnTargetDropdownButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _targetPopupClosedTick < 180)
        {
            return;
        }

        SettingsDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = false;
        FolderDropdownPopup.IsOpen = false;
        TargetDropdownPopup.IsOpen = !TargetDropdownPopup.IsOpen;
    }

    private void OnTargetDropdownClosed(object? sender, EventArgs e)
    {
        _targetPopupClosedTick = Environment.TickCount64;
    }

    private void OnTargetOptionClick(object sender, RoutedEventArgs e)
    {
        TargetDropdownPopup.IsOpen = false;
        if (sender is System.Windows.Controls.Button { Tag: string targetId })
        {
            SelectTarget(targetId);
        }

        FocusPromptInput();
    }

    private void OnLaunchModeDropdownButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _launchModePopupClosedTick < 180)
        {
            return;
        }

        SettingsDropdownPopup.IsOpen = false;
        TargetDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = false;
        FolderDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = !LaunchModeDropdownPopup.IsOpen;
    }

    private void OnLaunchModeDropdownClosed(object? sender, EventArgs e)
    {
        _launchModePopupClosedTick = Environment.TickCount64;
    }

    private void OnLaunchModeOptionClick(object sender, RoutedEventArgs e)
    {
        LaunchModeDropdownPopup.IsOpen = false;
        if (sender is System.Windows.Controls.Button { Tag: string modeId })
        {
            SelectLaunchMode(modeId);
        }

        FocusPromptInput();
    }

    private void OnModelDropdownButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _modelPopupClosedTick < 180)
        {
            return;
        }

        SettingsDropdownPopup.IsOpen = false;
        TargetDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = false;
        FolderDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = !ModelDropdownPopup.IsOpen;
    }

    private void OnModelDropdownClosed(object? sender, EventArgs e)
    {
        _modelPopupClosedTick = Environment.TickCount64;
    }

    private void OnModelOptionClick(object sender, RoutedEventArgs e)
    {
        ModelDropdownPopup.IsOpen = false;
        if (sender is System.Windows.Controls.Button { Tag: string modelId })
        {
            SelectModel(string.IsNullOrWhiteSpace(modelId) ? null : modelId);
        }

        FocusPromptInput();
    }

    private void OnTemplateListMouseUp(object sender, MouseButtonEventArgs e)
    {
        ApplySelectedTemplate();
    }

    private void OnOpenAgentButtonClick(object sender, RoutedEventArgs e)
    {
        SubmitPrompt(LaunchMode.OpenAgent);
    }

    private void OnSendTaskButtonClick(object sender, RoutedEventArgs e)
    {
        SubmitPrompt(LaunchMode.SendTask);
    }

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        HideLauncher();
    }

    private void OnSettingsMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _settingsPopupClosedTick < 180)
        {
            return;
        }

        TargetDropdownPopup.IsOpen = false;
        LaunchModeDropdownPopup.IsOpen = false;
        ModelDropdownPopup.IsOpen = false;
        FolderDropdownPopup.IsOpen = false;
        SettingsDropdownPopup.IsOpen = !SettingsDropdownPopup.IsOpen;
    }

    private void OnSettingsDropdownClosed(object? sender, EventArgs e)
    {
        _settingsPopupClosedTick = Environment.TickCount64;
    }

    private void OnOpenSettingsMenuClick(object sender, RoutedEventArgs e)
    {
        SettingsDropdownPopup.IsOpen = false;
        HideLauncher();
        _onOpenSettings();
    }

    private void OnExitAppMenuClick(object sender, RoutedEventArgs e)
    {
        SettingsDropdownPopup.IsOpen = false;
        _onExitApp();
    }

    private enum CapsuleKind
    {
        File,
        Directory,
        SelectedText,
    }

    private sealed record ContextCapsuleItem(
        CapsuleKind Kind,
        string Key,
        string DisplayPath,
        string ToolTipText,
        string? FullPath,
        string? RawText)
    {
        public bool IsDirectory => Kind == CapsuleKind.Directory;
        public bool IsSelectedText => Kind == CapsuleKind.SelectedText;
    }

    private sealed record FolderOptionItem(
        string DisplayName,
        string FullPath,
        Visibility DefaultBadgeVisibility,
        bool IsSelected,
        Visibility CheckVisibility);

    private sealed record TargetOptionItem(
        string Id,
        string DisplayName,
        string ExecutableHint,
        bool IsSelected,
        Visibility CheckVisibility);

    private sealed record LaunchModeOptionItem(
        string Id,
        string Label,
        string Description,
        bool IsSelected,
        Visibility CheckVisibility);

    private sealed record ModelOptionItem(
        string Id,
        string DisplayName,
        string ProviderHint,
        string ToolTipText,
        bool IsSelected,
        Visibility CheckVisibility);
}
