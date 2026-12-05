using System.Collections.ObjectModel;
using System.Windows;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class RecentPromptsPanel : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<RecentPromptItem> _items = [];
    private string? _pendingReplaceId;

    public RecentPromptsPanel()
    {
        InitializeComponent();
        RecentItems.ItemsSource = _items;
    }

    internal event Action<string>? ItemSelected;
    internal event Action<string>? ReplaceConfirmed;
    internal event Action? ViewAllRequested;

    internal void SetItems(IReadOnlyList<RecentPromptItem> items, bool historyEnabled)
    {
        HideReplaceConfirm();
        _items.Clear();
        foreach (var item in items)
        {
            _items.Add(item);
        }

        var isEmpty = _items.Count == 0;
        RecentItemsScrollViewer.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        RecentItemsScrollViewer.ScrollToTop();
        EmptyStatePanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateText.Text = historyEnabled
            ? Loc.Get("Str_Launcher_Recent_Empty")
            : Loc.Get("Str_Launcher_Recent_Disabled");
        EnableHistoryButton.Visibility = historyEnabled ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowReplaceConfirm(string id)
    {
        _pendingReplaceId = id;
        ReplaceConfirmBar.Visibility = Visibility.Visible;
    }

    internal void HideReplaceConfirm()
    {
        _pendingReplaceId = null;
        ReplaceConfirmBar.Visibility = Visibility.Collapsed;
    }

    private void OnRecentItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string id })
        {
            ItemSelected?.Invoke(id);
        }
    }

    private void OnReplaceConfirmClick(object sender, RoutedEventArgs e)
    {
        var id = _pendingReplaceId;
        HideReplaceConfirm();
        if (id is not null)
        {
            ReplaceConfirmed?.Invoke(id);
        }
    }

    private void OnReplaceCancelClick(object sender, RoutedEventArgs e) => HideReplaceConfirm();

    private void OnEnableHistoryClick(object sender, RoutedEventArgs e) => ViewAllRequested?.Invoke();

    private void OnViewAllClick(object sender, RoutedEventArgs e) => ViewAllRequested?.Invoke();
}
