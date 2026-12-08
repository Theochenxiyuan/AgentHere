using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class FolderSwitcherPanel : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<FolderOptionItem> _favorites = [];
    private readonly ObservableCollection<FolderOptionItem> _recents = [];
    private readonly List<FolderOptionItem> _items = [];
    private FolderOptionItem? _highlighted;
    private FolderOptionItem? _menuItem;
    private bool _suppressFilterChanged;

    public FolderSwitcherPanel()
    {
        InitializeComponent();
        FavoriteItems.ItemsSource = _favorites;
        RecentItems.ItemsSource = _recents;
    }

    internal event Action<string>? FolderSelected;
    internal event Action? BrowseRequested;
    internal event Action<string>? FavoriteToggleRequested;
    internal event Action<string>? SetDefaultRequested;
    internal event Action<string>? RevealRequested;
    internal event Action<string>? RemoveRecentRequested;

    internal Func<string?, FolderSwitcherList>? ListProvider { get; set; }

    internal bool IsFilterVisible => FilterRow.Visibility == Visibility.Visible;

    internal bool IsFilterFocused => FilterBox.IsKeyboardFocusWithin;

    internal void RegisterPopups(LauncherPopupCoordinator popupCoordinator) =>
        popupCoordinator.Register(ItemMenuPopup, ItemMenuShadowEffect);

    internal void PrepareForOpen()
    {
        ItemMenuPopup.IsOpen = false;
        SetFilterText(string.Empty);
        Rebuild(keepHighlightPath: null);
    }

    /// <summary>Rebuilds the list after favorites, the default folder, or recent folders changed, keeping the filter.</summary>
    internal void Refresh() => Rebuild(_highlighted?.FullPath);

    internal void HandleHostClosed()
    {
        ItemMenuPopup.IsOpen = false;
        SetHighlight(null);
    }

    internal void FocusFilter()
    {
        if (IsFilterVisible)
        {
            _ = Keyboard.Focus(FilterBox);
            FilterBox.SelectAll();
        }
    }

    /// <summary>Handles navigation keys while the dropdown is open. Returns true when the key was consumed.</summary>
    internal bool TryHandleKey(System.Windows.Input.KeyEventArgs e)
    {
        if (ItemMenuPopup.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                ItemMenuPopup.IsOpen = false;
                return true;
            }

            return false;
        }

        switch (e.Key)
        {
            case Key.Down:
                MoveHighlight(1);
                return true;
            case Key.Up:
                MoveHighlight(-1);
                return true;
            case Key.Enter:
                if (_highlighted is not null)
                {
                    FolderSelected?.Invoke(_highlighted.FullPath);
                }

                return true;
            case Key.Apps:
                if (_highlighted is not null)
                {
                    OpenItemMenu(_highlighted, GetContainer(_highlighted));
                }

                return true;
            case Key.Escape when !string.IsNullOrEmpty(FilterBox.Text):
                SetFilterText(string.Empty);
                Rebuild(keepHighlightPath: null);
                return true;
            default:
                return false;
        }
    }

    private void Rebuild(string? keepHighlightPath)
    {
        if (ListProvider is null)
        {
            return;
        }

        var filter = FilterBox.Text;
        var list = ListProvider(filter);

        _favorites.Clear();
        _recents.Clear();
        _items.Clear();
        _highlighted = null;
        foreach (var entry in list.Favorites)
        {
            var item = new FolderOptionItem(entry);
            _favorites.Add(item);
            _items.Add(item);
        }

        foreach (var entry in list.Recents)
        {
            var item = new FolderOptionItem(entry);
            _recents.Add(item);
            _items.Add(item);
        }

        FilterRow.Visibility = list.UnfilteredCount >= FolderSwitcherListBuilder.FilterBoxThreshold
            ? Visibility.Visible
            : Visibility.Collapsed;
        FavoritesHeader.Visibility = _favorites.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentsHeader.Visibility = _recents.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyFilterText.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var target = keepHighlightPath is null
            ? null
            : _items.FirstOrDefault(item => DirectoryPaths.AreSame(item.FullPath, keepHighlightPath));
        if (target is null && !string.IsNullOrWhiteSpace(filter))
        {
            target = _items.FirstOrDefault();
        }

        SetHighlight(target);
        if (target is null)
        {
            ItemsScrollViewer.ScrollToTop();
        }
    }

    private void MoveHighlight(int delta)
    {
        if (_items.Count == 0)
        {
            return;
        }

        var index = _highlighted is null ? -1 : _items.IndexOf(_highlighted);
        if (index < 0)
        {
            index = _items.FindIndex(item => item.IsSelected);
        }

        var next = index < 0
            ? (delta > 0 ? 0 : _items.Count - 1)
            : (index + delta + _items.Count) % _items.Count;
        SetHighlight(_items[next]);
        BringIntoView(_items[next]);
    }

    private void SetHighlight(FolderOptionItem? item)
    {
        if (ReferenceEquals(_highlighted, item))
        {
            return;
        }

        if (_highlighted is not null)
        {
            _highlighted.IsHighlighted = false;
        }

        _highlighted = item;
        if (item is not null)
        {
            item.IsHighlighted = true;
        }
    }

    private void BringIntoView(FolderOptionItem item)
    {
        if (GetContainer(item) is { } container)
        {
            container.BringIntoView();
        }
    }

    private FrameworkElement? GetContainer(FolderOptionItem item)
    {
        var owner = _favorites.Contains(item) ? FavoriteItems : RecentItems;
        return owner.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
    }

    private void SetFilterText(string value)
    {
        _suppressFilterChanged = true;
        try
        {
            FilterBox.Text = value;
        }
        finally
        {
            _suppressFilterChanged = false;
        }

        UpdateFilterPlaceholder();
    }

    private void UpdateFilterPlaceholder() =>
        FilterPlaceholder.Visibility = string.IsNullOrEmpty(FilterBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private void OnFilterTextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateFilterPlaceholder();
        if (!_suppressFilterChanged)
        {
            Rebuild(keepHighlightPath: null);
        }
    }

    private static FolderOptionItem? GetItem(object sender) =>
        (sender as FrameworkElement)?.DataContext as FolderOptionItem;

    private void OnFolderRowClick(object sender, RoutedEventArgs e)
    {
        if (GetItem(sender) is { } item)
        {
            FolderSelected?.Invoke(item.FullPath);
        }
    }

    private void OnFolderRowMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!ItemMenuPopup.IsOpen && GetItem(sender) is { } item)
        {
            SetHighlight(item);
        }
    }

    private void OnFolderRowRightClick(object sender, MouseButtonEventArgs e)
    {
        if (GetItem(sender) is { } item)
        {
            SetHighlight(item);
            OpenItemMenu(item, placementTarget: null);
            e.Handled = true;
        }
    }

    private void OnStarClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (GetItem(sender) is { IsScratch: false } item)
        {
            FavoriteToggleRequested?.Invoke(item.FullPath);
        }
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e) => BrowseRequested?.Invoke();

    private void OpenItemMenu(FolderOptionItem item, FrameworkElement? placementTarget)
    {
        _menuItem = item;
        MenuSetDefaultButton.Visibility = item.Entry.IsDefault ? Visibility.Collapsed : Visibility.Visible;
        MenuFavoriteButton.Visibility = item.IsScratch ? Visibility.Collapsed : Visibility.Visible;
        MenuFavoriteText.Text = Loc.Get(item.IsFavorite
            ? "Str_Launcher_FolderMenu_RemoveFavorite"
            : "Str_Launcher_FolderMenu_AddFavorite");

        // The current folder is always listed, so removing it from the recent list would have no visible effect.
        var canRemoveRecent = item.IsRecent && !item.IsSelected;
        MenuRemoveRecentButton.Visibility = canRemoveRecent ? Visibility.Visible : Visibility.Collapsed;
        MenuRemoveRecentDivider.Visibility = canRemoveRecent ? Visibility.Visible : Visibility.Collapsed;

        if (placementTarget is null)
        {
            ItemMenuPopup.PlacementTarget = null;
            ItemMenuPopup.Placement = PlacementMode.MousePoint;
        }
        else
        {
            ItemMenuPopup.PlacementTarget = placementTarget;
            ItemMenuPopup.Placement = PlacementMode.Bottom;
        }

        ItemMenuPopup.IsOpen = true;
    }

    private string? TakeMenuItemPath()
    {
        var path = _menuItem?.FullPath;
        ItemMenuPopup.IsOpen = false;
        return path;
    }

    private void OnItemMenuClosed(object? sender, EventArgs e) => _menuItem = null;

    private void OnMenuSetDefaultClick(object sender, RoutedEventArgs e)
    {
        if (TakeMenuItemPath() is { } path)
        {
            SetDefaultRequested?.Invoke(path);
        }
    }

    private void OnMenuFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (TakeMenuItemPath() is { } path)
        {
            FavoriteToggleRequested?.Invoke(path);
        }
    }

    private void OnMenuRevealClick(object sender, RoutedEventArgs e)
    {
        if (TakeMenuItemPath() is { } path)
        {
            RevealRequested?.Invoke(path);
        }
    }

    private void OnMenuRemoveRecentClick(object sender, RoutedEventArgs e)
    {
        if (TakeMenuItemPath() is { } path)
        {
            RemoveRecentRequested?.Invoke(path);
        }
    }
}
