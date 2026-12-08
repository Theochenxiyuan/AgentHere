using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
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

    private LauncherPopupCoordinator.PopupHandle? _folderPopup;
    private LauncherPopupCoordinator.PopupHandle? _settingsPopup;
    private LauncherPopupCoordinator.PopupHandle? _recentPromptsPopup;

    public LauncherHeaderBar()
    {
        InitializeComponent();
        FolderSwitcher.FolderSelected += OnFolderSwitcherSelected;
        FolderSwitcher.BrowseRequested += OnFolderSwitcherBrowseRequested;
        FolderSwitcher.FavoriteToggleRequested += path => FavoriteToggleRequested?.Invoke(path);
        FolderSwitcher.SetDefaultRequested += path => DefaultFolderRequested?.Invoke(path);
        FolderSwitcher.RevealRequested += OnFolderSwitcherRevealRequested;
        FolderSwitcher.RemoveRecentRequested += path => RemoveRecentFolderRequested?.Invoke(path);
        SettingsDropdownPopup.CustomPopupPlacementCallback = PlacePopupRightAligned;
        RecentPromptsPopup.CustomPopupPlacementCallback = PlacePopupRightAligned;
        RecentPromptsContent.ItemSelected += id => RecentPromptSelected?.Invoke(id);
        RecentPromptsContent.ReplaceConfirmed += id => RecentPromptReplaceConfirmed?.Invoke(id);
        RecentPromptsContent.ViewAllRequested += OnViewAllHistoryRequested;
    }

    internal event Action? BeforeFolderDropdownOpen;
    internal event Action<string>? FolderSelected;
    internal event Action? BrowseFolderRequested;
    internal event Action<string>? FavoriteToggleRequested;
    internal event Action<string>? DefaultFolderRequested;
    internal event Action<string>? RevealFolderRequested;
    internal event Action<string>? RemoveRecentFolderRequested;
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
        FolderSwitcher.RegisterPopups(popupCoordinator);
        _settingsPopup = popupCoordinator.Register(SettingsDropdownPopup, SettingsPopupShadowEffect);
        _recentPromptsPopup = popupCoordinator.Register(RecentPromptsPopup, RecentPromptsPopupShadowEffect);

        // Repeated clicks on a dropdown trigger alternate open and close, so the global repeat guard must not drop them.
        ClickGuard.SetAllowRapidClicks(FolderHeaderButton, true);
        ClickGuard.SetAllowRapidClicks(SettingsMenuButton, true);
        ClickGuard.SetAllowRapidClicks(RecentPromptsButton, true);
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

    internal void UpdateFolderHeaderDisplay(string workingDirectory, bool isUnboundWorkspace, bool isScratch)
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
        var folderName = isScratch
            ? Loc.Get("Str_Launcher_ScratchName")
            : DirectoryPaths.GetDisplayName(workingDirectory);

        FolderNameText.Text = folderName;
        FolderPathText.Text = string.Equals(folderName, workingDirectory, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : workingDirectory;
        FolderHeaderButton.ToolTip = Loc.Format("Str_Launcher_CurrentDirectoryToolTip", workingDirectory);
    }

    internal bool IsFolderDropdownOpen => _folderPopup?.IsOpen == true;

    internal Func<string?, FolderSwitcherList>? FolderListProvider
    {
        get => FolderSwitcher.ListProvider;
        set => FolderSwitcher.ListProvider = value;
    }

    internal void RefreshFolderList()
    {
        if (IsFolderDropdownOpen)
        {
            FolderSwitcher.Refresh();
        }
    }

    internal bool TryHandleFolderDropdownKey(System.Windows.Input.KeyEventArgs e) =>
        IsFolderDropdownOpen && FolderSwitcher.TryHandleKey(e);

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

    private void OnFolderHeaderButtonClick(object sender, RoutedEventArgs e)
    {
        _folderPopup?.Toggle(beforeOpen: () =>
        {
            BeforeFolderDropdownOpen?.Invoke();
            FolderSwitcher.PrepareForOpen();
        });
    }

    private void OnFolderDropdownOpened(object? sender, EventArgs e)
    {
        if (FolderSwitcher.IsFilterVisible)
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, FolderSwitcher.FocusFilter);
        }
    }

    private void OnFolderDropdownClosed(object? sender, EventArgs e)
    {
        var filterHadFocus = FolderSwitcher.IsFilterFocused;
        FolderSwitcher.HandleHostClosed();
        if (filterHadFocus)
        {
            FocusPromptRequested?.Invoke();
        }
    }

    private void OnFolderSwitcherSelected(string folderPath)
    {
        _folderPopup?.Close();
        FolderSelected?.Invoke(folderPath);
        FocusPromptRequested?.Invoke();
    }

    private void OnFolderSwitcherBrowseRequested()
    {
        _folderPopup?.Close();
        BrowseFolderRequested?.Invoke();
    }

    private void OnFolderSwitcherRevealRequested(string folderPath)
    {
        _folderPopup?.Close();
        RevealFolderRequested?.Invoke(folderPath);
    }

    private void OnRecentPromptsButtonClick(object sender, RoutedEventArgs e)
    {
        _recentPromptsPopup?.Toggle(beforeOpen: () => BeforeRecentPromptsOpen?.Invoke());
    }

    private void OnRecentPromptsPopupClosed(object? sender, EventArgs e)
    {
        RecentPromptsContent.HideReplaceConfirm();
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
