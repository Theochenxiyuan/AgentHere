using System.IO;
using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class FoldersPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private AppSettings _settings = DefaultConfigFactory.CreateDefaultSettings();

    public FoldersPage()
    {
        InitializeComponent();
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
    }

    internal void Load(LauncherConfigSnapshot snapshot) => Render(snapshot.Settings);

    /// <summary>Re-renders after favorites or the default folder changed elsewhere, such as from the launcher.</summary>
    internal void Refresh(AppSettings settings) => Render(settings);

    internal void RefreshLocalizedText() => Render(_settings);

    private void Render(AppSettings settings)
    {
        _settings = settings;
        var scratch = ScratchWorkspace.DirectoryPath;
        var favorites = settings.FavoriteDirectories;
        var rows = new List<FavoriteFolderRow>(favorites.Count + 1)
        {
            new(
                DisplayName: Loc.Get("Str_Launcher_ScratchName"),
                FullPath: scratch,
                IsScratch: true,
                IsDefault: FavoriteDirectoryList.IsDefault(settings, scratch, scratch),
                Exists: true,
                CanMoveUp: false,
                CanMoveDown: false),
        };

        for (var i = 0; i < favorites.Count; i++)
        {
            var path = favorites[i];
            rows.Add(new FavoriteFolderRow(
                DisplayName: DirectoryPaths.GetDisplayName(path),
                FullPath: path,
                IsScratch: false,
                IsDefault: FavoriteDirectoryList.IsDefault(settings, path, scratch),
                Exists: Directory.Exists(path),
                CanMoveUp: i > 0,
                CanMoveDown: i < favorites.Count - 1));
        }

        FavoriteRows.ItemsSource = rows;
        ClearRecentButton.IsEnabled = RecentDirectoryStore.LoadExisting().Count > 0;
    }

    private void Update(Func<AppSettings, AppSettings> update)
    {
        if (_host is null)
        {
            return;
        }

        var updated = _host.UpdateDirectorySettings(update);
        Render(updated);
    }

    private static string? GetPath(object sender) =>
        (sender as FrameworkElement)?.Tag as string;

    private void OnSetDefaultClick(object sender, RoutedEventArgs e)
    {
        if (GetPath(sender) is { } path)
        {
            Update(settings => FavoriteDirectoryList.SetDefault(settings, path, ScratchWorkspace.DirectoryPath));
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (GetPath(sender) is { } path)
        {
            LocalPathOpener.Open(ScratchWorkspace.EnsureCreatedIfScratch(path));
        }
    }

    private void OnMoveUpClick(object sender, RoutedEventArgs e)
    {
        if (GetPath(sender) is { } path)
        {
            Update(settings => FavoriteDirectoryList.Move(settings, path, -1));
        }
    }

    private void OnMoveDownClick(object sender, RoutedEventArgs e)
    {
        if (GetPath(sender) is { } path)
        {
            Update(settings => FavoriteDirectoryList.Move(settings, path, 1));
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (GetPath(sender) is { } path)
        {
            Update(settings => FavoriteDirectoryList.Remove(settings, path));
        }
    }

    private void OnAddFolderClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var selected = _host.BrowseForFolder(
            Loc.Get("Str_Settings_Folders_AddTitle"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        if (ScratchWorkspace.IsScratch(selected) || FavoriteDirectoryList.IsFavorite(_settings, selected))
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Folders_Status_AlreadyAdded"), isError: false);
            return;
        }

        Update(settings => FavoriteDirectoryList.Add(settings, selected, ScratchWorkspace.DirectoryPath));
    }

    private void OnClearRecentClick(object sender, RoutedEventArgs e)
    {
        _host?.ShowConfirmModal(
            Loc.Get("Str_Settings_Folders_Recent_ConfirmTitle"),
            Loc.Get("Str_Settings_Folders_Recent_ConfirmMessage"),
            Loc.Get("Str_Settings_Folders_Recent_ConfirmAction"),
            () =>
            {
                var cleared = RecentDirectoryStore.Clear();
                ClearRecentButton.IsEnabled = !cleared;
                _host?.ShowStatus(
                    Loc.Get(cleared ? "Str_Settings_Folders_Status_RecentCleared" : "Str_Settings_Folders_Status_ClearFailed"),
                    isError: !cleared);
            });
    }
}
