using System.ComponentModel;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class SyncModelChoice : INotifyPropertyChanged
{
    private bool _isChecked;

    public SyncModelChoice(
        ModelOption Option,
        string ProviderName,
        string DisplayName,
        string SubHint,
        bool IsChecked,
        bool IsProviderMissing = false)
    {
        this.Option = Option;
        this.ProviderName = ProviderName;
        this.DisplayName = DisplayName;
        this.SubHint = SubHint;
        this.IsProviderMissing = IsProviderMissing;
        _isChecked = IsChecked;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ModelOption Option { get; }
    public string Id => Option.Id;
    public string ProviderName { get; }
    public string DisplayName { get; }
    public string SubHint { get; }

    /// <summary>The saved model's provider returned no models at all in this discovery.</summary>
    public bool IsProviderMissing { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value)
            {
                return;
            }

            _isChecked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
        }
    }
}
