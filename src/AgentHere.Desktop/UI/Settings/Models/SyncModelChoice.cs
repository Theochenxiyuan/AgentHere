using System.ComponentModel;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class SyncModelChoice : INotifyPropertyChanged
{
    private bool _isChecked;

    public SyncModelChoice(ModelOption Option, string ProviderName, string DisplayName, string SubHint, bool IsChecked)
    {
        this.Option = Option;
        this.ProviderName = ProviderName;
        this.DisplayName = DisplayName;
        this.SubHint = SubHint;
        _isChecked = IsChecked;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ModelOption Option { get; }
    public string Id => Option.Id;
    public string ProviderName { get; }
    public string DisplayName { get; }
    public string SubHint { get; }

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
