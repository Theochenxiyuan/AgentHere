using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class HistoryPage : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<HistoryListItem> _items = [];
    private readonly DispatcherTimer _copyFeedbackTimer;
    private ISettingsPageHost? _host;
    private PromptHistoryBindings? _bindings;
    private string _retention = PromptHistoryRetentionModes.Default;
    private bool _saveInlineOutput;
    private bool _suppressFormEvents;
    private bool _isLaunching;
    private string? _pendingSelectId;

    public HistoryPage()
    {
        InitializeComponent();
        HistoryListBox.ItemsSource = _items;
        RetentionPopup.CustomPopupPlacementCallback = PlacePopupRightAligned;
        _copyFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _copyFeedbackTimer.Tick += (_, _) => ResetCopyFeedback();
        UpdateRetentionUi();
    }

    internal void Initialize(ISettingsPageHost host, PromptHistoryBindings bindings)
    {
        _host = host;
        _bindings = bindings;
        bindings.Store.Changed += OnStoreChanged;
        OutputSection.CopyFailed += message =>
            _host?.ShowStatus(Loc.Format("Str_Settings_History_Status_CopyFailed", message), isError: true);
    }

    internal void ApplyTheme(bool isDark)
    {
        RetentionPopupShadowEffect.Opacity = isDark ? 0.44 : 0.16;
    }

    internal void Detach()
    {
        RetentionPopup.IsOpen = false;
        RetentionMenuButton.IsHitTestVisible = true;
        ResetCopyFeedback();
        if (_bindings is not null)
        {
            _bindings.Store.Changed -= OnStoreChanged;
        }
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _retention = PromptHistoryRetentionModes.Normalize(snapshot.Settings.PromptHistoryRetention);
        _saveInlineOutput = snapshot.Settings.PromptHistorySaveInlineOutput;
        UpdateRetentionUi();
        RebuildFilters();
        RefreshList();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        PromptHistoryRetention = _retention,
        PromptHistorySaveInlineOutput = _saveInlineOutput,
        PromptHistoryEnabled = null,
    };

    internal void RefreshLocalizedText()
    {
        UpdateRetentionUi();
        RebuildFilters();
        RefreshList();
    }

    internal void RefreshForDisplay()
    {
        _bindings?.Store.PruneExpired(_retention);
        UpdateRetentionUi();
        RebuildFilters();
        RefreshList();
    }

    private IReadOnlyList<PromptHistoryEntry> AllEntries => _bindings?.Store.Entries ?? [];

    private IReadOnlyList<TargetProfile> Targets => _bindings?.GetTargets() ?? [];

    private PromptHistoryEntry? SelectedEntry =>
        HistoryListBox.SelectedItem is HistoryListItem item ? _bindings?.Store.Find(item.Id) : null;

    private bool IsHistoryEnabled => PromptHistoryRetentionModes.IsEnabled(_retention);

    private void OnStoreChanged()
    {
        RebuildFilters();
        RefreshList();
    }

    private void UpdateRetentionUi()
    {
        RetentionButtonText.Text = Loc.Get(_retention switch
        {
            PromptHistoryRetentionModes.Off => "Str_Settings_History_Retention_Btn_Off",
            PromptHistoryRetentionModes.Hours24 => "Str_Settings_History_Retention_Btn_24h",
            PromptHistoryRetentionModes.Days7 => "Str_Settings_History_Retention_Btn_7d",
            PromptHistoryRetentionModes.Days30 => "Str_Settings_History_Retention_Btn_30d",
            _ => "Str_Settings_History_Retention_Btn_Forever",
        });

        RetentionCheckOff.Visibility = _retention == PromptHistoryRetentionModes.Off ? Visibility.Visible : Visibility.Collapsed;
        RetentionCheck24h.Visibility = _retention == PromptHistoryRetentionModes.Hours24 ? Visibility.Visible : Visibility.Collapsed;
        RetentionCheck7d.Visibility = _retention == PromptHistoryRetentionModes.Days7 ? Visibility.Visible : Visibility.Collapsed;
        RetentionCheck30d.Visibility = _retention == PromptHistoryRetentionModes.Days30 ? Visibility.Visible : Visibility.Collapsed;
        RetentionCheckForever.Visibility = _retention == PromptHistoryRetentionModes.Forever ? Visibility.Visible : Visibility.Collapsed;

        // Nothing is recorded while history is off, so the result toggle has no effect then.
        SaveOutputSwitch.IsChecked = _saveInlineOutput;
        SaveOutputMenuItem.IsEnabled = IsHistoryEnabled;
        SaveOutputMenuItem.Opacity = IsHistoryEnabled ? 1 : 0.38;
    }

    private static CustomPopupPlacement[] PlacePopupRightAligned(
        System.Windows.Size popupSize,
        System.Windows.Size targetSize,
        System.Windows.Point offset)
    {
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

    private void RebuildFilters()
    {
        RebuildDirectoryFilter();
        RebuildAgentFilter();
    }

    private void RebuildDirectoryFilter()
    {
        var previous = SettingsUiHelpers.GetSelectedComboBoxTag(DirectoryFilterComboBox) ?? string.Empty;
        _suppressFormEvents = true;
        try
        {
            DirectoryFilterComboBox.Items.Clear();
            DirectoryFilterComboBox.Items.Add(new ComboBoxItem
            {
                Tag = string.Empty,
                Content = Loc.Get("Str_Settings_History_AllDirectories"),
            });

            foreach (var option in PromptHistoryDirectories.GetOptions(AllEntries))
            {
                DirectoryFilterComboBox.Items.Add(new ComboBoxItem
                {
                    Tag = option.Key,
                    Content = option.IsUnbound ? Loc.Get("Str_Launcher_GlobalContext") : option.Label,
                    ToolTip = option.Path,
                });
            }

            SettingsUiHelpers.SelectComboBoxByTag(DirectoryFilterComboBox, previous);
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    private void RebuildAgentFilter()
    {
        var previous = SettingsUiHelpers.GetSelectedComboBoxTag(AgentFilterComboBox) ?? string.Empty;
        var targets = Targets;
        _suppressFormEvents = true;
        try
        {
            AgentFilterComboBox.Items.Clear();
            AgentFilterComboBox.Items.Add(new ComboBoxItem
            {
                Tag = string.Empty,
                Content = Loc.Get("Str_Settings_History_AllAgents"),
            });

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in AllEntries)
            {
                if (string.IsNullOrWhiteSpace(entry.TargetId) || !seen.Add(entry.TargetId))
                {
                    continue;
                }

                AgentFilterComboBox.Items.Add(new ComboBoxItem
                {
                    Tag = entry.TargetId,
                    Content = PromptHistoryDisplay.FormatTargetName(entry, targets),
                });
            }

            SettingsUiHelpers.SelectComboBoxByTag(AgentFilterComboBox, previous);
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    private IReadOnlyList<PromptHistoryEntry> GetFilteredEntries(IReadOnlyList<PromptHistoryEntry> all) =>
        PromptHistoryOperations.Filter(all, new PromptHistoryFilter(
            SearchText: SearchBox.Text,
            TargetId: SettingsUiHelpers.GetSelectedComboBoxTag(AgentFilterComboBox),
            DirectoryKey: SettingsUiHelpers.GetSelectedComboBoxTag(DirectoryFilterComboBox)));

    private void RefreshList()
    {
        var desiredId = _pendingSelectId ?? (HistoryListBox.SelectedItem as HistoryListItem)?.Id;
        _pendingSelectId = null;
        var targets = Targets;
        var all = AllEntries;
        var filtered = GetFilteredEntries(all);

        _suppressFormEvents = true;
        try
        {
            _items.Clear();
            foreach (var entry in filtered)
            {
                _items.Add(CreateListItem(entry, targets));
            }

            var reselected = desiredId is null ? null : _items.FirstOrDefault(i => i.Id == desiredId);
            HistoryListBox.SelectedItem = reselected ?? _items.FirstOrDefault();
        }
        finally
        {
            _suppressFormEvents = false;
        }

        ClearHistoryMenuItem.IsEnabled = all.Count > 0;
        if (_items.Count > 0)
        {
            ListEmptyText.Visibility = Visibility.Collapsed;
        }
        else
        {
            ListEmptyText.Text = all.Count > 0
                ? Loc.Get("Str_Settings_History_NoMatch")
                : Loc.Get(IsHistoryEnabled ? "Str_Settings_History_Empty" : "Str_Settings_History_EmptyDisabled");
            ListEmptyText.Visibility = Visibility.Visible;
        }

        UpdateDetail();
    }

    private static HistoryListItem CreateListItem(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets)
    {
        var targetName = PromptHistoryDisplay.FormatTargetName(entry, targets);
        var modelName = PromptHistoryDisplay.FormatModelName(entry);
        return new HistoryListItem(
            Id: entry.Id,
            FirstLine: entry.FirstLine,
            DirectoryName: PromptHistoryDisplay.FormatDirectoryName(entry),
            TargetSummary: string.IsNullOrEmpty(modelName) ? targetName : $"{targetName} / {modelName}",
            RelativeTime: PromptHistoryDisplay.FormatRelativeTime(entry.LaunchedAt),
            LastResult: entry.LastResult);
    }

    private void UpdateDetail()
    {
        var entry = SelectedEntry;
        DetailPanel.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        DetailEmptyText.Visibility = entry is null && _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (entry is null)
        {
            OutputSection.Hide();
            return;
        }

        var targets = Targets;
        ResetCopyFeedback();
        CopyPromptButton.Visibility = string.IsNullOrEmpty(entry.Prompt) ? Visibility.Collapsed : Visibility.Visible;
        PromptText.Text = entry.Prompt;
        PromptText.ScrollToHome();
        UpdateOutputSection(entry);
        DetailScrollViewer.ScrollToTop();

        var notice = PromptHistoryDisplay.LaunchNotice(entry.LastResult);
        ErrorBanner.Visibility = entry.LastLaunchFailed || notice is not null ? Visibility.Visible : Visibility.Collapsed;
        ErrorBanner.SetResourceReference(Border.BackgroundProperty, entry.LastLaunchFailed ? "DangerBg" : "WarningBg");
        ErrorBanner.SetResourceReference(Border.BorderBrushProperty, entry.LastLaunchFailed ? "DangerBorder" : "WarningBorder");
        ErrorText.SetResourceReference(System.Windows.Controls.TextBox.ForegroundProperty, entry.LastLaunchFailed ? "DangerFg" : "WarningFg");
        ErrorText.Text = entry.LastLaunchFailed
            ? string.IsNullOrWhiteSpace(entry.LastError)
                ? Loc.Get("Str_History_LaunchFailedBadge")
                : Loc.Format("Str_Settings_History_LastError", entry.LastError)
            : notice ?? string.Empty;

        var fields = new List<(string Label, string Value)>
        {
            (Loc.Get("Str_Settings_History_Label_Directory"), PromptHistoryDisplay.FormatDirectoryPath(entry)),
            (Loc.Get("Str_Settings_History_Label_Agent"), PromptHistoryDisplay.FormatTargetName(entry, targets)),
        };

        var launchModeName = PromptHistoryDisplay.FormatLaunchModeName(entry, targets);
        if (!string.IsNullOrEmpty(launchModeName))
        {
            fields.Add((Loc.Get("Str_Settings_History_Label_LaunchMode"), launchModeName));
        }

        var modelName = PromptHistoryDisplay.FormatModelName(entry);
        if (!string.IsNullOrEmpty(modelName))
        {
            fields.Add((Loc.Get("Str_Settings_History_Label_Model"), modelName));
        }

        fields.Add((Loc.Get("Str_Settings_History_Label_Mode"), PromptHistoryDisplay.FormatMode(entry.Mode)));
        fields.Add((Loc.Get("Str_Settings_History_Label_LaunchedAt"), PromptHistoryDisplay.FormatDateTime(entry.LaunchedAt)));
        RenderFields(fields);

        FilesSection.Visibility = entry.SelectedPaths.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FilesList.ItemsSource = entry.SelectedPaths;

        SelectedTextSection.Visibility = string.IsNullOrEmpty(entry.SelectedText) ? Visibility.Collapsed : Visibility.Visible;
        SelectedTextBox.Text = entry.SelectedText ?? string.Empty;

        PastedTextsSection.Visibility = entry.PastedTexts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PastedTextsList.ItemsSource = entry.PastedTexts
            .OrderBy(snippet => snippet.Number)
            .Select(snippet => new PastedTextHistoryItem(Loc.Format("Str_Settings_History_Label_PastedText", snippet.Number), snippet.Text))
            .ToArray();

        UpdateReplayActions(entry, targets);
    }

    private void UpdateOutputSection(PromptHistoryEntry entry)
    {
        if (entry.Output is { } info && _bindings?.Store.ReadOutput(entry) is { } text)
        {
            OutputSection.Show(text, info, entry.IsUnboundWorkspace ? null : entry.WorkingDirectory);
        }
        else
        {
            OutputSection.Hide();
        }
    }

    private PromptReplayPlan PlanReplay(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets) =>
        PromptHistoryReplay.Plan(
            entry,
            targets,
            Directory.Exists,
            path => File.Exists(path) || Directory.Exists(path));

    /// <summary>
    /// When the entry can no longer run as recorded, the launch button is hidden and editing in the launcher becomes the main action.
    /// </summary>
    private void UpdateReplayActions(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets)
    {
        var plan = PlanReplay(entry, targets);
        var canLaunch = plan.CanLaunch;

        LaunchAgainButton.Visibility = canLaunch ? Visibility.Visible : Visibility.Collapsed;
        LaunchAgainButton.IsEnabled = !_isLaunching;

        EditInLauncherButton.SetResourceReference(StyleProperty, canLaunch ? "SecondaryButtonStyle" : "PrimaryButtonStyle");
        EditInLauncherButton.Margin = canLaunch ? new Thickness(0, 2, 8, 2) : new Thickness(0, 2, 0, 2);

        var blockedText = plan.Blocker switch
        {
            PromptReplayBlocker.TargetUnavailable => Loc.Format(
                "Str_Settings_History_Blocked_TargetUnavailable",
                PromptHistoryDisplay.FormatTargetName(entry, targets)),
            PromptReplayBlocker.DirectoryMissing => Loc.Format(
                "Str_Settings_History_Blocked_DirectoryMissing",
                entry.WorkingDirectory),
            PromptReplayBlocker.FilesMissing => Loc.Format(
                "Str_Settings_History_Blocked_FilesMissing",
                plan.MissingPaths.Count),
            _ => string.Empty,
        };
        ReplayBlockedText.Text = blockedText;
        ReplayBlockedBanner.Visibility = string.IsNullOrEmpty(blockedText) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderFields(IReadOnlyList<(string Label, string Value)> fields)
    {
        DetailFieldsGrid.Children.Clear();
        DetailFieldsGrid.RowDefinitions.Clear();
        for (var i = 0; i < fields.Count; i++)
        {
            DetailFieldsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = fields[i].Label,
                FontSize = 12,
                Margin = new Thickness(0, 0, 14, 7),
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            Grid.SetRow(label, i);
            Grid.SetColumn(label, 0);

            var value = new System.Windows.Controls.TextBox
            {
                Text = fields[i].Value,
                FontSize = 12,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 7),
                TextWrapping = TextWrapping.Wrap,
            };
            value.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextPrimary");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "SelectionBrush");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "CaretBrush");
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);

            DetailFieldsGrid.Children.Add(label);
            DetailFieldsGrid.Children.Add(value);
        }
    }

    private void OnInnerTextBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox textBox)
        {
            return;
        }

        var canScrollUp = textBox.VerticalOffset > 0.5;
        var canScrollDown = textBox.VerticalOffset + textBox.ViewportHeight < textBox.ExtentHeight - 0.5;
        if ((e.Delta > 0 && !canScrollUp) || (e.Delta < 0 && !canScrollDown))
        {
            e.Handled = true;
            var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = sender,
            };
            DetailScrollViewer.RaiseEvent(forwarded);
        }
    }

    private void OnRetentionMenuButtonClick(object sender, RoutedEventArgs e)
    {
        ClearHistoryMenuItem.IsEnabled = AllEntries.Count > 0;
        RetentionPopup.IsOpen = true;
    }

    private void OnRetentionPopupOpened(object? sender, EventArgs e)
    {
        // Keep the trigger button non-hit-testable while the StaysOpen=False popup is open so clicking
        // the button dismisses the popup without the same MouseDown re-triggering Click to reopen it.
        RetentionMenuButton.IsHitTestVisible = false;
        RetentionMenuButton.Tag = "Open";
        RetentionChevronPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextPrimary");
    }

    private void OnRetentionPopupClosed(object? sender, EventArgs e)
    {
        RetentionMenuButton.Tag = null;
        RetentionChevronPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextSecondary");
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            () =>
            {
                if (!RetentionPopup.IsOpen)
                {
                    RetentionMenuButton.IsHitTestVisible = true;
                }
            });
    }

    private void OnRetentionOptionClick(object sender, RoutedEventArgs e)
    {
        RetentionPopup.IsOpen = false;
        if (_host is null || sender is not System.Windows.Controls.Button { Tag: string raw })
        {
            return;
        }

        var next = PromptHistoryRetentionModes.Normalize(raw);
        if (string.Equals(_retention, next, StringComparison.Ordinal))
        {
            return;
        }

        _retention = next;
        UpdateRetentionUi();

        var statusKey = _retention switch
        {
            PromptHistoryRetentionModes.Off => "Str_Settings_History_Status_Disabled",
            PromptHistoryRetentionModes.Hours24 => "Str_Settings_History_Status_Retention24h",
            PromptHistoryRetentionModes.Days7 => "Str_Settings_History_Status_Retention7d",
            PromptHistoryRetentionModes.Days30 => "Str_Settings_History_Status_Retention30d",
            _ => "Str_Settings_History_Status_RetentionForever",
        };
        _ = _host.PersistSettings(Loc.Get(statusKey));
        _bindings?.Store.PruneExpired(_retention);
        RefreshList();
    }

    private void OnSaveOutputToggleClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || !IsHistoryEnabled)
        {
            return;
        }

        _saveInlineOutput = !_saveInlineOutput;
        UpdateRetentionUi();
        _ = _host.PersistSettings(Loc.Get(_saveInlineOutput
            ? "Str_Settings_History_Status_SaveOutputOn"
            : "Str_Settings_History_Status_SaveOutputOff"));
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshList();
    }

    private void OnFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFormEvents)
        {
            RefreshList();
        }
    }

    private void OnHistorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFormEvents)
        {
            UpdateDetail();
        }
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        RetentionPopup.IsOpen = false;
        if (_host is null || _bindings is null || AllEntries.Count == 0)
        {
            return;
        }

        var store = _bindings.Store;
        var host = _host;
        host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_History_ClearConfirmTitle"),
            message: Loc.Format("Str_Settings_History_ClearConfirmMessage", AllEntries.Count),
            actionText: Loc.Get("Str_Settings_History_ClearConfirmAction"),
            onConfirm: () =>
            {
                store.Clear();
                host.ShowStatus(Loc.Get("Str_Settings_History_Status_Cleared"), isError: false);
            });
    }

    private async void OnLaunchAgainClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _bindings is null || _isLaunching || SelectedEntry is not { } entry)
        {
            return;
        }

        var plan = PlanReplay(entry, Targets);
        if (!plan.CanLaunch)
        {
            // The folder, files, or agent went away after the detail was shown; show why instead of launching.
            UpdateDetail();
            return;
        }

        var target = plan.Target!;
        _isLaunching = true;
        LaunchAgainButton.IsEnabled = false;
        _host.ShowProgress(Loc.Format("Str_Settings_History_Status_Launching", target.DisplayName));
        try
        {
            var result = await _bindings.Launch(target, plan.Payload!, entry.IsUnboundWorkspace);
            var notice = PromptHistoryDisplay.LaunchNotice(result);
            _host.ShowStatus(notice ?? Loc.Format("Str_Settings_History_Status_Launched", target.DisplayName), isError: notice is not null);
        }
        catch (Exception exception)
        {
            _host.ShowStatus(Loc.Format("Str_Launcher_LaunchFailed", target.DisplayName, exception.Message), isError: true);
        }
        finally
        {
            _isLaunching = false;
            LaunchAgainButton.IsEnabled = true;
        }
    }

    private void OnEditInLauncherClick(object sender, RoutedEventArgs e)
    {
        if (SelectedEntry is { } entry)
        {
            OpenInLauncher(entry);
        }
    }

    private void OpenInLauncher(PromptHistoryEntry entry)
    {
        if (_host is null || _bindings is null)
        {
            return;
        }

        var bindings = _bindings;
        if (!bindings.HasUnsentLauncherText())
        {
            bindings.EditInLauncher(entry);
            return;
        }

        _host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_History_ReplaceConfirmTitle"),
            message: Loc.Get("Str_Settings_History_ReplaceConfirmMessage"),
            actionText: Loc.Get("Str_Launcher_Recent_Replace"),
            onConfirm: () => bindings.EditInLauncher(entry));
    }

    private void OnSaveAsTemplateClick(object sender, RoutedEventArgs e)
    {
        if (SelectedEntry is { } entry)
        {
            _host?.OpenTemplateDraft(entry.Prompt);
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || SelectedEntry is not { } entry)
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(entry.Prompt);
            ShowCopyFeedback();
        }
        catch (System.Runtime.InteropServices.ExternalException exception)
        {
            _host.ShowStatus(Loc.Format("Str_Settings_History_Status_CopyFailed", exception.Message), isError: true);
        }
    }

    private void ShowCopyFeedback()
    {
        _copyFeedbackTimer.Stop();
        CopyPromptIcon.Visibility = Visibility.Collapsed;
        CopyPromptCheckIcon.Visibility = Visibility.Visible;
        CopyPromptLabel.SetResourceReference(TextBlock.TextProperty, "Str_Settings_History_Copied");
        CopyPromptLabel.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        _copyFeedbackTimer.Start();
    }

    private void ResetCopyFeedback()
    {
        _copyFeedbackTimer.Stop();
        CopyPromptIcon.Visibility = Visibility.Visible;
        CopyPromptCheckIcon.Visibility = Visibility.Collapsed;
        CopyPromptLabel.SetResourceReference(TextBlock.TextProperty, "Str_Settings_History_Copy");
        CopyPromptLabel.ClearValue(TextBlock.ForegroundProperty);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _bindings is null || SelectedEntry is not { } entry)
        {
            return;
        }

        var index = HistoryListBox.SelectedIndex;
        var nextId = index >= 0 && _items.Count > 1
            ? _items[index < _items.Count - 1 ? index + 1 : index - 1].Id
            : null;
        _pendingSelectId = nextId;

        var store = _bindings.Store;
        var removed = store.Remove(entry.Id);
        if (removed is null)
        {
            _pendingSelectId = null;
            return;
        }

        _host.ShowActionToast(
            Loc.Get("Str_Settings_History_Status_Deleted"),
            Loc.Get("Str_Settings_History_Undo"),
            () =>
            {
                _pendingSelectId = removed.Id;
                store.Restore(removed);
            });
    }
}
