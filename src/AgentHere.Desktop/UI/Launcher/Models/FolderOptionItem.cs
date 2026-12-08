using System.ComponentModel;
using System.Windows;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed class FolderOptionItem : INotifyPropertyChanged
{
    private bool _isHighlighted;

    public FolderOptionItem(FolderSwitcherEntry entry)
    {
        Entry = entry;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public FolderSwitcherEntry Entry { get; }

    public string DisplayName => Entry.DisplayName;

    public string FullPath => Entry.Path;

    public bool IsScratch => Entry.Kind == FolderSwitcherEntryKind.Scratch;

    public bool IsFavorite => Entry.Kind == FolderSwitcherEntryKind.Favorite;

    public bool IsRecent => Entry.Kind == FolderSwitcherEntryKind.Recent;

    public bool IsSelected => Entry.IsCurrent;

    public Visibility DefaultBadgeVisibility => Entry.IsDefault ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CheckVisibility => Entry.IsCurrent ? Visibility.Visible : Visibility.Collapsed;

    public Visibility StarVisibility => IsScratch ? Visibility.Collapsed : Visibility.Visible;

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value)
            {
                return;
            }

            _isHighlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHighlighted)));
        }
    }
}
