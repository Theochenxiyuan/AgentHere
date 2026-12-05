using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class HistoryPage : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<HistoryListItem> _items = [];
    private ISettingsPageHost? _host;
    private PromptHistoryBindings? _bindings;
    private bool _historyEnabled = true;
    private bool _suppressFormEvents;
    private bool _isLaunching;

    public HistoryPage()
    {
        InitializeComponent();
        HistoryListBox.ItemsSource = _items;
        RebuildSortOptions();
    }

    internal void Initialize(ISettingsPageHost host, PromptHistoryBindings bindings)
    {
        _host = host;
        _bindings = bindings;
        bindings.Store.Changed += OnStoreChanged;
    }

    internal void Detach()
    {
        if (_bindings is not null)
        {
            _bindings.Store.Changed -= OnStoreChanged;
        }
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _historyEnabled = snapshot.Settings.PromptHistoryEnabled;
        HistoryEnabledToggle.IsChecked = _historyEnabled;
        RebuildFilters();
        RefreshList();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        PromptHistoryEnabled = _historyEnabled,
    };

    internal void RefreshLocalizedText()
    {
        RebuildSortOptions();
        RebuildFilters();
        RefreshList();
    }

    internal void RefreshForDisplay()
    {
        RebuildFilters();
        RefreshList();
    }

    private IReadOnlyList<PromptHistoryEntry> AllEntries => _bindings?.Store.Entries ?? [];

    private IReadOnlyList<TargetProfile> Targets => _bindings?.GetTargets() ?? [];

    private PromptHistoryEntry? SelectedEntry =>
        HistoryListBox.SelectedItem is HistoryListItem item ? _bindings?.Store.Find(item.Id) : null;

    private void OnStoreChanged()
    {
        RebuildFilters();
        RefreshList();
    }

    private void RebuildFilters()
    {
        RebuildDirectoryFilter();
        RebuildAgentFilter();
    }

    private void RebuildSortOptions()
    {
        var previous = SettingsUiHelpers.GetSelectedComboBoxTag(SortComboBox) ?? nameof(PromptHistorySortOrder.LastUsed);
        _suppressFormEvents = true;
        try
        {
            SortComboBox.Items.Clear();
            SortComboBox.Items.Add(new ComboBoxItem
            {
                Tag = nameof(PromptHistorySortOrder.LastUsed),
                Content = Loc.Get("Str_Settings_History_Sort_LastUsed"),
            });
            SortComboBox.Items.Add(new ComboBoxItem
            {
                Tag = nameof(PromptHistorySortOrder.UseCount),
                Content = Loc.Get("Str_Settings_History_Sort_UseCount"),
            });
            SettingsUiHelpers.SelectComboBoxByTag(SortComboBox, previous);
        }
        finally
        {
            _suppressFormEvents = false;
        }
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

    private IReadOnlyList<PromptHistoryEntry> GetFilteredEntries(IReadOnlyList<PromptHistoryEntry> all)
    {
        var filtered = PromptHistoryOperations.Filter(all, new PromptHistoryFilter(
            SearchText: SearchBox.Text,
            TargetId: SettingsUiHelpers.GetSelectedComboBoxTag(AgentFilterComboBox),
            DirectoryKey: SettingsUiHelpers.GetSelectedComboBoxTag(DirectoryFilterComboBox)));
        var order = Enum.TryParse<PromptHistorySortOrder>(SettingsUiHelpers.GetSelectedComboBoxTag(SortComboBox), out var parsed)
            ? parsed
            : PromptHistorySortOrder.LastUsed;
        return PromptHistoryOperations.Sort(filtered, order);
    }

    private void RefreshList()
    {
        var selectedId = (HistoryListBox.SelectedItem as HistoryListItem)?.Id;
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

            var reselected = selectedId is null ? null : _items.FirstOrDefault(i => i.Id == selectedId);
            HistoryListBox.SelectedItem = reselected ?? _items.FirstOrDefault();
        }
        finally
        {
            _suppressFormEvents = false;
        }

        ClearHistoryButton.IsEnabled = all.Count > 0;
        if (_items.Count > 0)
        {
            ListEmptyText.Visibility = Visibility.Collapsed;
        }
        else
        {
            ListEmptyText.Text = all.Count > 0
                ? Loc.Get("Str_Settings_History_NoMatch")
                : Loc.Get(_historyEnabled ? "Str_Settings_History_Empty" : "Str_Settings_History_EmptyDisabled");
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
            RelativeTime: PromptHistoryDisplay.FormatRelativeTime(entry.LastUsedAt),
            UseCountText: $"×{entry.UseCount}",
            UseCountVisibility: entry.UseCount > 1 ? Visibility.Visible : Visibility.Collapsed,
            FailedVisibility: entry.LastLaunchFailed ? Visibility.Visible : Visibility.Collapsed);
    }

    private void UpdateDetail()
    {
        var entry = SelectedEntry;
        DetailPanel.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        DetailEmptyText.Visibility = entry is null && _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (entry is null)
        {
            return;
        }

        var targets = Targets;
        PromptText.Text = entry.Prompt;
        PromptText.ScrollToHome();

        ErrorBanner.Visibility = entry.LastLaunchFailed ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Text = entry.LastLaunchFailed
            ? string.IsNullOrWhiteSpace(entry.LastError)
                ? Loc.Get("Str_History_LaunchFailedBadge")
                : Loc.Format("Str_Settings_History_LastError", entry.LastError)
            : string.Empty;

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
        fields.Add((Loc.Get("Str_Settings_History_Label_LastUsed"), PromptHistoryDisplay.FormatDateTime(entry.LastUsedAt)));
        fields.Add((Loc.Get("Str_Settings_History_Label_UseCount"), Loc.Format("Str_Settings_History_UseCountValue", entry.UseCount)));
        RenderFields(fields);

        FilesSection.Visibility = entry.SelectedPaths.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FilesList.ItemsSource = entry.SelectedPaths;

        SelectedTextSection.Visibility = string.IsNullOrEmpty(entry.SelectedText) ? Visibility.Collapsed : Visibility.Visible;
        SelectedTextBox.Text = entry.SelectedText ?? string.Empty;

        UpdateReplayActions(entry, targets);
    }

    private PromptReplayPlan PlanReplay(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets) =>
        PromptHistoryReplay.Plan(
            entry,
            targets,
            Directory.Exists,
            path => File.Exists(path) || Directory.Exists(path));

    /// <summary>
    /// The launch button names the action the entry will actually run. When the entry can no longer run as recorded,
    /// the button is hidden and editing in the launcher becomes the main action.
    /// </summary>
    private void UpdateReplayActions(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets)
    {
        var plan = PlanReplay(entry, targets);
        var canLaunch = plan.CanLaunch;

        LaunchAgainButton.Visibility = canLaunch ? Visibility.Visible : Visibility.Collapsed;
        LaunchAgainButton.IsEnabled = !_isLaunching;
        if (canLaunch)
        {
            LaunchAgainButton.Content = PromptHistoryDisplay.FormatReplayAction(plan.Target!, plan.Payload!);
        }

        EditInLauncherButton.SetResourceReference(StyleProperty, canLaunch ? "SecondaryButtonStyle" : "PrimaryButtonStyle");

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

    private void OnHistoryEnabledToggleClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _historyEnabled = HistoryEnabledToggle.IsChecked == true;
        _ = _host.PersistSettings(Loc.Get(_historyEnabled
            ? "Str_Settings_History_Status_Enabled"
            : "Str_Settings_History_Status_Disabled"));
        RefreshList();
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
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
            await _bindings.Launch(target, plan.Payload!, entry.IsUnboundWorkspace);
            _host.ShowStatus(Loc.Format("Str_Settings_History_Status_Launched", target.DisplayName), isError: false);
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
            _host.ShowStatus(Loc.Get("Str_Settings_History_Status_Copied"), isError: false);
        }
        catch (System.Runtime.InteropServices.ExternalException exception)
        {
            _host.ShowStatus(Loc.Format("Str_Settings_History_Status_CopyFailed", exception.Message), isError: true);
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _bindings is null || SelectedEntry is not { } entry)
        {
            return;
        }

        var index = HistoryListBox.SelectedIndex;
        var store = _bindings.Store;
        var removed = store.Remove(entry.Id);
        if (removed is null)
        {
            return;
        }

        if (_items.Count > 0)
        {
            HistoryListBox.SelectedIndex = Math.Clamp(index, 0, _items.Count - 1);
        }

        _host.ShowActionToast(
            Loc.Get("Str_Settings_History_Status_Deleted"),
            Loc.Get("Str_Settings_History_Undo"),
            () => store.Restore(removed));
    }
}
