using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class LauncherHeaderBar : System.Windows.Controls.UserControl
{
    private static readonly Geometry FolderIconGeometry =
        Geometry.Parse("M1.5,3.5 C1.5,2.67 2.17,2 3,2 L6.1,2 L7.5,3.6 L13,3.6 C13.83,3.6 14.5,4.27 14.5,5.1 L14.5,11.5 C14.5,12.33 13.83,13 13,13 L3,13 C2.17,13 1.5,12.33 1.5,11.5 Z");
    private static readonly Geometry GlobalContextIconGeometry =
        Geometry.Parse("M7.5,1.5 A6,6 0 1 0 7.5,13.5 A6,6 0 1 0 7.5,1.5 Z M1.8,7.5 L13.2,7.5 M7.5,1.5 C5.6,3.4 5.6,11.6 7.5,13.5 M7.5,1.5 C9.4,3.4 9.4,11.6 7.5,13.5");

    private readonly ObservableCollection<FolderOptionItem> _folderOptions = [];
    private LauncherPopupCoordinator.PopupHandle? _folderPopup;
    private LauncherPopupCoordinator.PopupHandle? _settingsPopup;
    private LauncherPopupCoordinator.PopupHandle? _recentPromptsPopup;

    public LauncherHeaderBar()
    {
        InitializeComponent();
        FolderDropdownItems.ItemsSource = _folderOptions;
        SettingsDropdownPopup.CustomPopupPlacementCallback = PlacePopupRightAligned;
        RecentPromptsPopup.CustomPopupPlacementCallback = PlacePopupRightAligned;
        RecentPromptsContent.ItemSelected += id => RecentPromptSelected?.Invoke(id);
        RecentPromptsContent.ReplaceConfirmed += id => RecentPromptReplaceConfirmed?.Invoke(id);
        RecentPromptsContent.ViewAllRequested += OnViewAllHistoryRequested;
    }

    internal event Action? HeaderDragRequested;
    internal event Action? BeforeFolderDropdownOpen;
    internal event Action<string>? FolderSelected;
    internal event Action? BrowseFolderRequested;
    internal event Action? OpenSettingsRequested;
    internal event Action? OpenHistoryRequested;
    internal event Action? BeforeRecentPromptsOpen;
    internal event Action<string>? RecentPromptSelected;
    internal event Action<string>? RecentPromptReplaceConfirmed;
    internal event Action? ExitAppRequested;
    internal event Action? CloseRequested;
    internal event Action? FocusPromptRequested;

    internal void RegisterPopups(LauncherPopupCoordinator popupCoordinator)
    {
        _folderPopup = popupCoordinator.Register(FolderDropdownPopup, FolderPopupShadowEffect);
        _settingsPopup = popupCoordinator.Register(SettingsDropdownPopup, SettingsPopupShadowEffect);
        _recentPromptsPopup = popupCoordinator.Register(RecentPromptsPopup, RecentPromptsPopupShadowEffect);
    }

    internal bool IsRecentPromptsOpen => _recentPromptsPopup?.IsOpen == true;

    internal void RebuildRecentPrompts(IReadOnlyList<RecentPromptItem> items, bool historyEnabled) =>
        RecentPromptsContent.SetItems(items, historyEnabled);

    internal void ShowRecentPromptReplaceConfirm(string id) => RecentPromptsContent.ShowReplaceConfirm(id);

    internal void CloseRecentPrompts() => _recentPromptsPopup?.Close();

    internal void UpdateFolderPathMaxWidth(double maxWidth)
    {
        FolderPathText.MaxWidth = maxWidth;
    }

    internal void UpdateFolderHeaderDisplay(string workingDirectory, bool isUnboundWorkspace)
    {
        if (isUnboundWorkspace)
        {
            FolderIconPath.Data = GlobalContextIconGeometry;
            FolderNameText.Text = Loc.Get("Str_Launcher_GlobalContext");
            FolderPathText.Text = Loc.Get("Str_Launcher_UnboundDirectoryHint");
            FolderHeaderButton.ToolTip = Loc.Get("Str_Launcher_SwitchDirectoryToolTip");
            return;
        }

        FolderIconPath.Data = FolderIconGeometry;
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(workingDirectory));
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = workingDirectory;
        }

        FolderNameText.Text = folderName;
        FolderPathText.Text = string.Equals(folderName, workingDirectory, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : workingDirectory;
        FolderHeaderButton.ToolTip = Loc.Format("Str_Launcher_CurrentDirectoryToolTip", workingDirectory);
    }

    internal void RebuildFolderOptions(
        string? configuredDefaultDirectory,
        string workingDirectory,
        bool isUnboundWorkspace,
        IReadOnlyList<string> recentDirectories)
    {
        _folderOptions.Clear();

        var hasValidDefault = !string.IsNullOrWhiteSpace(configuredDefaultDirectory) && Directory.Exists(configuredDefaultDirectory);
        var normalizedDefault = hasValidDefault
            ? WorkingDirectoryResolver.NormalizeDirectoryPath(configuredDefaultDirectory!)
            : null;

        var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (normalizedDefault is not null && addedPaths.Add(normalizedDefault))
        {
            var isSelected = !isUnboundWorkspace &&
                string.Equals(workingDirectory, normalizedDefault, StringComparison.OrdinalIgnoreCase);
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(normalizedDefault),
                FullPath: normalizedDefault,
                DefaultBadgeVisibility: Visibility.Visible,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        foreach (var path in recentDirectories.Take(8))
        {
            if (!addedPaths.Add(path))
            {
                continue;
            }

            var isSelected = !isUnboundWorkspace &&
                string.Equals(workingDirectory, path, StringComparison.OrdinalIgnoreCase);
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(path),
                FullPath: path,
                DefaultBadgeVisibility: Visibility.Collapsed,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        if (!isUnboundWorkspace &&
            Directory.Exists(workingDirectory) &&
            addedPaths.Add(workingDirectory))
        {
            _folderOptions.Add(new FolderOptionItem(
                DisplayName: FormatFolderDisplayName(workingDirectory),
                FullPath: workingDirectory,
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

    private static CustomPopupPlacement[] PlacePopupRightAligned(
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

    private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            HeaderDragRequested?.Invoke();
        }
    }

    private void OnFolderHeaderButtonClick(object sender, RoutedEventArgs e)
    {
        _folderPopup?.Toggle(beforeOpen: () => BeforeFolderDropdownOpen?.Invoke());
    }

    private void OnFolderDropdownClosed(object? sender, EventArgs e)
    {
        _folderPopup?.NotifyClosed();
    }

    private void OnFolderOptionClick(object sender, RoutedEventArgs e)
    {
        _folderPopup?.Close();
        if (sender is System.Windows.Controls.Button { Tag: string folderPath })
        {
            FolderSelected?.Invoke(folderPath);
        }

        FocusPromptRequested?.Invoke();
    }

    private void OnBrowseFolderMenuClick(object sender, RoutedEventArgs e)
    {
        _folderPopup?.Close();
        BrowseFolderRequested?.Invoke();
    }

    private void OnRecentPromptsButtonClick(object sender, RoutedEventArgs e)
    {
        _recentPromptsPopup?.Toggle(beforeOpen: () => BeforeRecentPromptsOpen?.Invoke());
    }

    private void OnRecentPromptsPopupClosed(object? sender, EventArgs e)
    {
        RecentPromptsContent.HideReplaceConfirm();
        _recentPromptsPopup?.NotifyClosed();
    }

    private void OnViewAllHistoryRequested()
    {
        _recentPromptsPopup?.Close();
        OpenHistoryRequested?.Invoke();
    }

    private void OnHistoryMenuClick(object sender, RoutedEventArgs e)
    {
        _settingsPopup?.Close();
        OpenHistoryRequested?.Invoke();
    }

    private void OnSettingsMenuButtonClick(object sender, RoutedEventArgs e)
    {
        _settingsPopup?.Toggle();
    }

    private void OnSettingsDropdownClosed(object? sender, EventArgs e)
    {
        _settingsPopup?.NotifyClosed();
    }

    private void OnOpenSettingsMenuClick(object sender, RoutedEventArgs e)
    {
        _settingsPopup?.Close();
        OpenSettingsRequested?.Invoke();
    }

    private void OnExitAppMenuClick(object sender, RoutedEventArgs e)
    {
        _settingsPopup?.Close();
        ExitAppRequested?.Invoke();
    }

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke();
    }
}
