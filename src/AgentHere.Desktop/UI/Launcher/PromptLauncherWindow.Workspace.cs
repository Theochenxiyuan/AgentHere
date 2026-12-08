using System.IO;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private IReadOnlyList<string> _folderSwitcherRecents = [];

    private void InitializeFolderSwitcher()
    {
        HeaderBar.FolderListProvider = BuildFolderSwitcherList;
        HeaderBar.BeforeFolderDropdownOpen += OnBeforeFolderDropdownOpen;
        HeaderBar.FolderSelected += SwitchWorkingDirectory;
        HeaderBar.BrowseFolderRequested += OnBrowseFolderRequested;
        HeaderBar.FavoriteToggleRequested += path =>
            UpdateDirectorySettings(settings => FavoriteDirectoryList.Toggle(settings, path, ScratchWorkspace.DirectoryPath));
        HeaderBar.DefaultFolderRequested += path =>
            UpdateDirectorySettings(settings => FavoriteDirectoryList.SetDefault(settings, path, ScratchWorkspace.DirectoryPath));
        HeaderBar.RevealFolderRequested += OnRevealFolderRequested;
        HeaderBar.RemoveRecentFolderRequested += OnRemoveRecentFolderRequested;
    }

    private void UpdateFolderHeaderDisplay()
    {
        HeaderBar.UpdateFolderHeaderDisplay(
            _workingDirectory,
            _isUnboundWorkspace,
            ScratchWorkspace.IsScratch(_workingDirectory));
    }

    private void SyncWorkspaceBindingForCurrentTarget()
    {
        if (_currentEntryKind != LauncherEntryKind.QuickLaunch ||
            _hasCapturedDirectory ||
            _hasManualDirectoryOverride)
        {
            return;
        }

        var target = BottomBar.GetSelectedTarget();
        var activeMode = BottomBar.GetEffectiveLaunchMode(target);
        var requiresWorkingDir = target?.GetLaunchCapabilities(activeMode?.Id).RequiresWorkingDirectory ?? true;
        var resolved = WorkingDirectoryResolver.Resolve(
            capturedDirectory: null,
            configuredDefaultDirectory: _settings.QuickLaunchDefaultDirectory,
            scratchDirectory: ScratchWorkspace.DirectoryPath,
            requiresWorkingDirectory: requiresWorkingDir);

        _isUnboundWorkspace = resolved.IsUnbound;
        if (resolved.Source == WorkingDirectorySource.Scratch)
        {
            _workingDirectory = ScratchWorkspace.EnsureCreated();
        }
        else if (!string.IsNullOrWhiteSpace(resolved.Directory))
        {
            _workingDirectory = resolved.Directory;
        }

        UpdateFolderHeaderDisplay();
        CapsulesBar.RefreshFileDisplayPaths(_workingDirectory, _isUnboundWorkspace);
    }

    private void SwitchWorkingDirectory(string newDirectory)
    {
        if (string.IsNullOrWhiteSpace(newDirectory))
        {
            return;
        }

        newDirectory = ScratchWorkspace.EnsureCreatedIfScratch(newDirectory);
        if (!Directory.Exists(newDirectory))
        {
            return;
        }

        var wasInlineViewActive = IsInlineViewActive;
        EndInlineSession();
        var normalized = WorkingDirectoryResolver.NormalizeDirectoryPath(newDirectory);
        _workingDirectory = normalized;
        _isUnboundWorkspace = false;
        _hasManualDirectoryOverride = true;

        // Remove any file capsule that equals the new working directory itself
        CapsulesBar.RemoveMatchingDirectory(normalized);
        UpdateFolderHeaderDisplay();
        CapsulesBar.RefreshFileDisplayPaths(_workingDirectory, _isUnboundWorkspace);
        BottomBar.UpdateActionButtons();
        _onWorkingDirectoryChanged?.Invoke(normalized);
        if (wasInlineViewActive)
        {
            UpdateLayout();
            FocusPromptInput();
        }
    }

    private void OnBeforeFolderDropdownOpen()
    {
        _folderSwitcherRecents = RecentDirectoryStore.LoadExisting();
    }

    private FolderSwitcherList BuildFolderSwitcherList(string? filter) =>
        FolderSwitcherListBuilder.Build(new FolderSwitcherInput(
            ScratchDirectory: ScratchWorkspace.DirectoryPath,
            ScratchDisplayName: Loc.Get("Str_Launcher_ScratchName"),
            Favorites: _settings.FavoriteDirectories,
            DefaultDirectory: _settings.QuickLaunchDefaultDirectory,
            RecentDirectories: _folderSwitcherRecents,
            CurrentDirectory: _workingDirectory,
            IsUnbound: _isUnboundWorkspace,
            Filter: filter));

    private void UpdateDirectorySettings(Func<AppSettings, AppSettings> update)
    {
        if (_onDirectorySettingsChanged is null)
        {
            _settings = update(_settings);
        }
        else
        {
            // Raises RuntimeSettingsChanged synchronously, which refreshes _settings before the list is rebuilt.
            _onDirectorySettingsChanged(update);
        }

        HeaderBar.RefreshFolderList();
    }

    private void OnRemoveRecentFolderRequested(string path)
    {
        RecentDirectoryStore.Remove(path);
        _folderSwitcherRecents = RecentDirectoryStore.LoadExisting();
        HeaderBar.RefreshFolderList();
    }

    private void OnRevealFolderRequested(string path)
    {
        LocalPathOpener.Open(ScratchWorkspace.EnsureCreatedIfScratch(path));
    }

    private void OnBrowseFolderRequested()
    {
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
}
