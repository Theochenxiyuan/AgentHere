using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Launcher;

namespace AgentHere.Desktop.UI;

internal sealed record QuickLaunchContext(
    string? CapturedDirectory,
    string? ConfiguredDefaultDirectory,
    CapturedSelectionText? CapturedSelection,
    long SessionId,
    CapturedFileSelection? CapturedFiles = null,
    LaunchPrefill? Prefill = null);

public partial class PromptLauncherWindow : Window
{
    private readonly ThemeManager _themeManager;
    private readonly LanguageManager _languageManager;
    private readonly PromptHistoryStore _history;
    private readonly Func<TargetProfile, InvocationPayload, bool, Task> _onLaunch;
    private readonly Action<LauncherEntryKind, string> _onTargetChanged;
    private readonly Action<string, string?> _onModelChanged;
    private readonly Action<string, string?> _onLaunchModeChanged;
    private readonly Action<string>? _onWorkingDirectoryChanged;
    private readonly Action<Func<AppSettings, AppSettings>>? _onDirectorySettingsChanged;
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenHistory;
    private readonly Action _onExitApp;
    private readonly Func<TargetProfile, InvocationPayload, bool, IProgress<InlinePrintSnapshot>, InlineRunControl, Task<InlinePrintResult>>? _onRunInline;
    private readonly LauncherPopupCoordinator _popupCoordinator = new();

    private AppSettings _settings = DefaultConfigFactory.CreateDefaultSettings();
    private IReadOnlyList<PromptTemplate> _templates = [];
    private LauncherEntryKind _currentEntryKind = LauncherEntryKind.ExplorerContextMenu;
    private string _workingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private bool _isUnboundWorkspace;
    private bool _hasCapturedDirectory;
    private bool _hasManualDirectoryOverride;
    private long _activeSessionId;
    private bool _hideOnDeactivate = true;
    private double _launcherBaseWidth = LauncherWidthModes.StandardWindowWidth;
    private double _uiScale = 1d;
    private double _launcherBackgroundOpacity = 1d;
    private bool _isPrewarming;
    private bool _suppressDeactivateHide;
    private long _showRevision;
    private bool _isWindowCloaked;
    private ScreenPixelRect? _lastSubmitCardBounds;

    internal event Action? LauncherAppearing;

    internal PromptLauncherWindow(
        ThemeManager themeManager,
        LanguageManager languageManager,
        PromptHistoryStore history,
        Func<TargetProfile, InvocationPayload, bool, Task> onLaunch,
        Action<LauncherEntryKind, string> onTargetChanged,
        Action<string, string?> onModelChanged,
        Action<string, string?> onLaunchModeChanged,
        Action<string>? onWorkingDirectoryChanged,
        Action onOpenSettings,
        Action onOpenHistory,
        Action onExitApp,
        Func<TargetProfile, InvocationPayload, bool, IProgress<InlinePrintSnapshot>, InlineRunControl, Task<InlinePrintResult>>? onRunInline = null,
        ClipboardImageMonitor? clipboardImageMonitor = null,
        Action<Func<AppSettings, AppSettings>>? onDirectorySettingsChanged = null)
    {
        _themeManager = themeManager;
        _languageManager = languageManager;
        _history = history;
        _onLaunch = onLaunch;
        _onTargetChanged = onTargetChanged;
        _onModelChanged = onModelChanged;
        _onLaunchModeChanged = onLaunchModeChanged;
        _onWorkingDirectoryChanged = onWorkingDirectoryChanged;
        _onOpenSettings = onOpenSettings;
        _onOpenHistory = onOpenHistory;
        _onExitApp = onExitApp;
        _onRunInline = onRunInline;
        _clipboardImageMonitor = clipboardImageMonitor;
        _onDirectorySettingsChanged = onDirectorySettingsChanged;

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);

        HeaderBar.RegisterPopups(_popupCoordinator);
        InitializeFolderSwitcher();
        HeaderBar.OpenSettingsRequested += OnOpenSettingsRequested;
        HeaderBar.OpenHistoryRequested += OnOpenHistoryRequested;
        HeaderBar.BeforeRecentPromptsOpen += RebuildRecentPrompts;
        HeaderBar.RecentPromptSelected += OnRecentPromptSelected;
        HeaderBar.RecentPromptReplaceConfirmed += OnRecentPromptReplaceConfirmed;
        HeaderBar.ExitAppRequested += OnExitAppRequested;
        HeaderBar.CloseRequested += HideLauncher;
        HeaderBar.FocusPromptRequested += FocusPromptInput;

        CapsulesBar.RegisterPopups(_popupCoordinator);
        CapsulesBar.CapsulesChanged += BottomBar.UpdateActionButtons;
        CapsulesBar.CapsulesChanged += RefreshOpenSuggestions;
        CapsulesBar.FocusPromptRequested += FocusPromptInput;
        InitializePasteHandling();
        InitializeClipboardImageOffers();
        InitializeSizing();

        InitializeTemplates();
        InitializeInlineOutput();

        BottomBar.Initialize(
            popupCoordinator: _popupCoordinator,
            hasPromptContent: HasPromptContent,
            onTargetBeforeRebuild: SyncWorkspaceBindingForCurrentTarget,
            onTargetChanged: targetId => _onTargetChanged(_currentEntryKind, targetId),
            onLaunchModeChanged: _onLaunchModeChanged,
            onModelChanged: _onModelChanged,
            onSubmitRequested: SubmitPrompt,
            onFocusPromptRequested: FocusPromptInput);

        ApplyThemeEffects(_themeManager.IsDark);
        _themeManager.ThemeChanged += OnThemeChanged;
        _languageManager.LanguageChanged += OnLanguageChanged;
        _history.Changed += OnHistoryChanged;
        Closed += (_, _) =>
        {
            _themeManager.ThemeChanged -= OnThemeChanged;
            _languageManager.LanguageChanged -= OnLanguageChanged;
            _history.Changed -= OnHistoryChanged;
        };
    }

    public bool AllowClose { get; set; }

    public string WorkingDirectory => _workingDirectory;

    internal ScreenPixelRect? ConsumeLastSubmitCardBounds()
    {
        var bounds = _lastSubmitCardBounds;
        _lastSubmitCardBounds = null;
        return bounds;
    }

    private void OnThemeChanged(bool isDark) => ApplyThemeEffects(isDark);

    private void OnLanguageChanged(string _)
    {
        UpdateFolderHeaderDisplay();
        CapsulesBar.RefreshLocalizedText();
        TemplateParameterBar.RefreshLocalizedText();
        RefreshPendingClipboardImageLocalization();
        BottomBar.RebuildAll();
        InlineOutput.RefreshLocalizedText();
    }

    private void ApplyAppearanceSettings(AppSettings settings)
    {
        _launcherBaseWidth = LauncherWidthModes.GetWindowWidth(settings.LauncherWidth);
        _uiScale = UiScaleLevels.GetScale(settings.UiScale);
        _launcherBackgroundOpacity = LauncherBackgroundOpacityLevels.Normalize(settings.LauncherBackgroundOpacity) / 100d;

        // Popups inherit their placement target's transform, so this also scales every dropdown.
        LauncherRootGrid.LayoutTransform = UiScaleManager.CreateTransform(_uiScale);

        Width = GetDesiredWindowWidth();
        UpdatePromptMaxHeight();
        LauncherCardBackground.Opacity = _launcherBackgroundOpacity;
        UpdateLauncherShadowClip();

        var widthDelta = _launcherBaseWidth - LauncherWidthModes.StandardWindowWidth;
        HeaderBar.UpdateFolderPathMaxWidth(Math.Max(200, 360 + widthDelta));
        BottomBar.UpdateLayoutForWidth(_launcherBaseWidth);
        RepositionClipboardImagePopup();
    }

    private double GetDesiredWindowWidth()
    {
        // The root Grid margin (shadow room) sits outside the LayoutTransform, so only the card scales.
        var shadowMargin = LauncherRootGrid.Margin.Left + LauncherRootGrid.Margin.Right;
        return ((_launcherBaseWidth - shadowMargin) * _uiScale) + shadowMargin;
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
        _popupCoordinator.ApplyShadowOpacity(isDark);
        ApplyClipboardImageBubbleTheme(isDark);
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
        _shortcuts = LauncherShortcutMap.Resolve(config.Settings);
        _templates = config.Templates;
        ReconcileActiveTemplateWithConfig();
        RefreshOpenSuggestions();

        var preferredId = EntryTargetResolver.ResolveInitialTargetId(_currentEntryKind, _settings, config.Targets)
            ?? config.Targets.FirstOrDefault()?.Id
            ?? "pi";

        _hideOnDeactivate = config.Settings.HideOnDeactivate;
        Topmost = true;
        ShowInTaskbar = false;
        ApplyAppearanceSettings(config.Settings);
        BottomBar.ApplyConfig(
            config.Targets,
            preferredId,
            NonInteractiveExitBehaviors.Normalize(config.Settings.NonInteractiveExitBehavior),
            config.Settings.InlinePrintOutputEnabled && _onRunInline is not null,
            _launcherBaseWidth,
            _shortcuts);

        if (config.Warnings.Count > 0)
        {
            ShowStatusBanner(string.Join(" ", config.Warnings));
        }
        else
        {
            HideStatusBanner();
        }

        SyncPendingClipboardImageWithSettings();
    }

    internal void UpdateRuntimeSettings(AppSettings settings)
    {
        _settings = settings;
        SyncPendingClipboardImageWithSettings();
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

        var warnings = new List<string>();
        SelectInitialTargetForEntry(LauncherEntryKind.QuickLaunch);
        ApplyPrefillTarget(context.Prefill, warnings);

        var activeTarget = BottomBar.GetSelectedTarget();
        var activeMode = BottomBar.GetEffectiveLaunchMode(activeTarget);
        var requiresWorkingDir = activeTarget?.GetLaunchCapabilities(activeMode?.Id).RequiresWorkingDirectory ?? true;

        var resolvedDir = WorkingDirectoryResolver.Resolve(
            capturedDirectory: context.CapturedDirectory,
            configuredDefaultDirectory: context.ConfiguredDefaultDirectory,
            scratchDirectory: ScratchWorkspace.DirectoryPath,
            requiresWorkingDirectory: requiresWorkingDir);

        _isUnboundWorkspace = resolvedDir.IsUnbound;
        var initialCwd = resolvedDir.Source == WorkingDirectorySource.Scratch
            ? ScratchWorkspace.EnsureCreated()
            : resolvedDir.Directory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var capturedFiles = resolvedDir.Source == WorkingDirectorySource.Captured ? context.CapturedFiles : null;

        var prefillText = ResolvePrefillPromptText(context.Prefill, warnings);
        if (prefillText is not null)
        {
            // The prefilled prompt replaces a draft kept from the last time the launcher was hidden.
            _retainedDraft = null;
        }

        if (capturedFiles is not null)
        {
            var normalized = ContextSelectionNormalizer.Normalize(initialCwd, capturedFiles.Paths);
            PrepareContext(normalized.WorkingDirectory, normalized.SelectedPaths, isUnbound: false);

            if (HotkeyFileSelectionPolicy.IsTruncated(capturedFiles))
            {
                warnings.Insert(0, Loc.Format(
                    "Str_Launcher_SelectionTruncated",
                    capturedFiles.Paths.Count,
                    capturedFiles.TotalSelectedCount));
            }
        }
        else
        {
            PrepareContext(initialCwd, [], isUnbound: resolvedDir.IsUnbound);
        }

        if (prefillText is not null)
        {
            SetPromptText(prefillText, isRecalled: false);
            _preferParameterFocusOnShow = TemplateParameterBar.HasActiveTemplate &&
                                          string.IsNullOrEmpty(PromptTextBox.Text);
        }

        AddMissingPathWarning(context.Prefill, warnings);
        if (warnings.Count > 0)
        {
            ShowStatusBanner(string.Join(" ", warnings), isWarning: true);
        }

        if (context.CapturedSelection is not null)
        {
            InsertOrReplaceSelectedTextCapsule(context.CapturedSelection, showTruncationBanner: true);
        }

        ShowAndFocus(cursorPosition: null, explorerWindowHandle: 0);
    }

    public bool TryAttachCapturedSelection(long sessionId, CapturedSelectionText captured)
    {
        if (!IsVisible || _activeSessionId != sessionId || IsInlineViewActive)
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
        var targets = BottomBar.Targets;
        var preferredId = EntryTargetResolver.ResolveInitialTargetId(entryKind, _settings, targets)
            ?? targets.FirstOrDefault()?.Id
            ?? "pi";
        BottomBar.SelectInitialTarget(preferredId);
    }

    private void PrepareContext(string cwd, IReadOnlyList<string> selectedPaths, bool isUnbound)
    {
        EndInlineSession();
        _workingDirectory = cwd;
        _isUnboundWorkspace = isUnbound;
        UpdateFolderHeaderDisplay();
        CapsulesBar.ResetFromPaths(cwd, selectedPaths);

        _preferParameterFocusOnShow = false;
        SetPromptText(string.Empty, isRecalled: false);
        ResetHistoryBrowsing();
        RestoreRetainedDraft();
        UpdatePromptPlaceholder();
        CloseAllPopups();
        TemplateSuggestions.Close();
        HideStatusBanner();
        ClearPendingClipboardImage();
        OfferClipboardImageOnShow();
        BottomBar.UpdateActionButtons();
        UpdateLayout();
    }

    private void InsertOrReplaceSelectedTextCapsule(CapturedSelectionText captured, bool showTruncationBanner)
    {
        CapsulesBar.InsertOrReplaceSelectedText(captured);

        if (showTruncationBanner && captured.WasTruncated)
        {
            ShowStatusBanner(
                Loc.Format("Str_Launcher_SelectedTextTruncated", SelectionCapturePolicy.MaxSelectedTextLength),
                isWarning: true);
        }

        BottomBar.UpdateActionButtons();
    }

    private void OnOpenSettingsRequested()
    {
        RetainUnsentDraft();
        HideLauncher();
        _onOpenSettings();
    }

    private void OnExitAppRequested()
    {
        _onExitApp();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacementHelper.DisableDwmTransitions(this);
    }

    private void SetWindowCloaked(bool cloaked)
    {
        if (_isWindowCloaked == cloaked)
        {
            return;
        }

        WindowPlacementHelper.SetWindowCloaked(this, cloaked);
        _isWindowCloaked = cloaked;
    }

    private void ShowAndFocus(ScreenPoint? cursorPosition, long explorerWindowHandle)
    {
        LauncherAppearing?.Invoke();
        _suppressDeactivateHide = true;
        var showRevision = ++_showRevision;
        var wasVisible = IsVisible;
        var placementMode = _settings.ResolvePlacementMode(_currentEntryKind);
        var effectiveCursorPosition = cursorPosition ??
            (LauncherPlacementModes.IsNearCursor(placementMode) || explorerWindowHandle == 0
                ? WindowPlacementHelper.TryGetCursorPosition()
                : null);
        try
        {
            // Placement may have shrunk the window to fit a smaller monitor last time.
            Width = GetDesiredWindowWidth();
            if (!wasVisible)
            {
                // Cloak and pre-place while hidden so DWM never flashes the previous position or stale surface.
                SetWindowCloaked(true);
                WindowPlacementHelper.PlaceLauncherWindow(
                    this,
                    effectiveCursorPosition,
                    explorerWindowHandle,
                    placementMode);
                Show();
            }

            UpdatePromptMaxHeight();
            UpdateLayout();
            WindowPlacementHelper.PlaceLauncherWindow(
                this,
                effectiveCursorPosition,
                explorerWindowHandle,
                placementMode);
            WindowPlacementHelper.ForceForeground(this);
            FocusInitialComposeInput();

            _ = Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() =>
                {
                    if (showRevision != _showRevision)
                    {
                        return;
                    }

                    if (IsVisible)
                    {
                        UpdatePromptMaxHeight();
                        UpdateLayout();
                        WindowPlacementHelper.PlaceLauncherWindow(
                            this,
                            effectiveCursorPosition,
                            explorerWindowHandle,
                            placementMode);
                        SetWindowCloaked(false);
                        SyncClipboardImageBubbleOpenState();
                        WindowPlacementHelper.ForceForeground(this);
                        FocusInitialComposeInput();
                    }
                    else
                    {
                        SetWindowCloaked(false);
                    }

                    _preferParameterFocusOnShow = false;
                    _suppressDeactivateHide = false;
                }));
        }
        catch
        {
            SetWindowCloaked(false);
            _suppressDeactivateHide = false;
            throw;
        }
    }

    private void FocusPromptInput()
    {
        if (IsInlineViewActive)
        {
            InlineOutput.FocusOutput();
            return;
        }

        _ = Keyboard.Focus(PromptTextBox);
        PromptTextBox.Focus();
        PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
    }

    /// <summary>Global hotkey toggle while the launcher is active; behaves like Esc, so a running inline task stops.</summary>
    internal void HideFromHotkey() => HideLauncher();

    private void HideLauncher()
    {
        EndInlineSession();
        _activeSessionId++;
        _showRevision++;
        _preferParameterFocusOnShow = false;
        _suppressDeactivateHide = false;
        FileDropOverlay.Visibility = Visibility.Collapsed;
        ClearPendingClipboardImage();
        CloseAllPopups();
        TemplateParameterBar.TryCloseOpenDropdown();
        TemplateSuggestions.Close();
        if (IsVisible)
        {
            Hide();
        }

        SetWindowCloaked(false);
    }

    private void CloseAllPopups() => _popupCoordinator.CloseAll();

    private bool HasPromptContent() =>
        !string.IsNullOrWhiteSpace(PromptTextBox.Text) ||
        TemplateParameterBar.HasActiveTemplate ||
        CapsulesBar.HasCapsules;

    private void SubmitPrompt(LaunchMode requestedMode)
    {
        var target = BottomBar.GetSelectedTarget();
        if (target is null)
        {
            ShowStatusBanner(Loc.Get("Str_Launcher_NoAvailableAgent"));
            return;
        }

        var activeLaunchMode = BottomBar.GetEffectiveLaunchMode(target);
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

        if (!TryValidateActiveTemplateBeforeSubmit())
        {
            return;
        }

        string[] selectedPaths;
        try
        {
            selectedPaths = CapsulesBar.ResolveSelectedPaths(_workingDirectory, _isUnboundWorkspace, SavePastedImage, SavePastedText);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowStatusBanner(Loc.Format("Str_Launcher_SavePasteFailed", exception.Message));
            return;
        }

        var payload = new InvocationPayload(
            Cwd: _workingDirectory,
            SelectedPaths: selectedPaths,
            Prompt: GetEffectiveRawPrompt(),
            TargetId: target.Id,
            Mode: effectiveMode,
            ModelId: BottomBar.GetEffectiveSelectedModelId(target, activeLaunchMode?.Id),
            CliLaunchModeId: activeLaunchMode?.Id,
            SelectedText: CapsulesBar.GetSelectedText(),
            PastedTexts: CapsulesBar.GetPastedTexts());

        var isUnboundWorkspace = _isUnboundWorkspace;
        if (InlineOutputPolicy.ShouldRouteInline(_settings.InlinePrintOutputEnabled, target, activeLaunchMode?.Id, requestedMode) &&
            TryStartInlineRun(target, activeLaunchMode, payload, isUnboundWorkspace))
        {
            return;
        }

        _lastSubmitCardBounds = WindowPlacementHelper.TryGetElementScreenBounds(LauncherCardBorder, out var cardBounds)
            ? cardBounds
            : null;
        HideLauncher();
        _ = ExecuteLaunchAsync(target, payload, isUnboundWorkspace);
    }

    private async Task ExecuteLaunchAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace)
    {
        try
        {
            await _onLaunch(target, payload, isUnboundWorkspace);
        }
        catch (Exception exception)
        {
            var message = Loc.Format("Str_Launcher_LaunchFailed", target.DisplayName, exception.Message);
            _ = Dispatcher.InvokeAsync(() => RestoreAfterFailedLaunch(target, payload, isUnboundWorkspace, message));
        }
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
}
