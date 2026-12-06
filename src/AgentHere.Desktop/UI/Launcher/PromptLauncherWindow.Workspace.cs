using System.IO;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private void UpdateFolderHeaderDisplay()
    {
        HeaderBar.UpdateFolderHeaderDisplay(_workingDirectory, _isUnboundWorkspace);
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
            recentDirectories: _recentDirectoriesSnapshot,
            userProfileDirectory: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            requiresWorkingDirectory: requiresWorkingDir);

        _isUnboundWorkspace = resolved.IsUnbound;
        if (!string.IsNullOrWhiteSpace(resolved.Directory))
        {
            _workingDirectory = resolved.Directory;
        }

        UpdateFolderHeaderDisplay();
        CapsulesBar.RefreshFileDisplayPaths(_workingDirectory, _isUnboundWorkspace);
    }

    private void SwitchWorkingDirectory(string newDirectory)
    {
        if (string.IsNullOrWhiteSpace(newDirectory) || !Directory.Exists(newDirectory))
        {
            return;
        }

        var wasInlineViewActive = IsInlineViewActive;
        EndInlineSession();
        var normalized = WorkingDirectoryResolver.NormalizeDirectoryPath(newDirectory);
        _workingDirectory = normalized;
        _isUnboundWorkspace = false;
        _hasManualDirectoryOverride = true;
        _recentDirectoriesSnapshot = WorkingDirectoryResolver.UpdateRecentDirectories(_recentDirectoriesSnapshot, normalized);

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
        var recentList = RecentDirectoryStore.LoadExisting();
        _recentDirectoriesSnapshot = recentList;
        HeaderBar.RebuildFolderOptions(
            _settings.QuickLaunchDefaultDirectory,
            _workingDirectory,
            _isUnboundWorkspace,
            recentList);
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
