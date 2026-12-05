using System.ComponentModel;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class SyncModelGroup : INotifyPropertyChanged
{
    public SyncModelGroup(string providerName, IReadOnlyList<SyncModelChoice> items, bool isMissingGroup = false)
    {
        ProviderName = providerName;
        Items = items;
        IsMissingGroup = isMissingGroup;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ProviderName { get; }
    public IReadOnlyList<SyncModelChoice> Items { get; }

    /// <summary>Saved models that this discovery did not return.</summary>
    public bool IsMissingGroup { get; }

    public string CountText => Items.Count.ToString();
    public bool AreAllChecked => Items.Count > 0 && Items.All(i => i.IsChecked);
    public string ToggleGroupLabel => AreAllChecked
        ? Loc.Get("Str_Settings_Agents_Models_GroupUnselect")
        : Loc.Get("Str_Settings_Agents_Models_GroupSelect");

    public void NotifySelectionChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AreAllChecked)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ToggleGroupLabel)));
    }
}
