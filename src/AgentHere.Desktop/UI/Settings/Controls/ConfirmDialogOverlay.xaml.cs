using System.Windows;
using System.Windows.Input;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class ConfirmDialogOverlay : System.Windows.Controls.UserControl
{
    private Action? _pendingConfirmAction;

    public ConfirmDialogOverlay()
    {
        InitializeComponent();
    }

    internal bool IsOpen => Visibility == Visibility.Visible;

    internal void Show(string title, string message, string actionText, Action onConfirm)
    {
        _pendingConfirmAction = onConfirm;
        ConfirmModalTitleText.Text = title;
        ConfirmModalMessageText.Text = message;
        ConfirmModalActionButton.Content = actionText;
        Visibility = Visibility.Visible;
    }

    internal void Close()
    {
        _pendingConfirmAction = null;
        Visibility = Visibility.Collapsed;
    }

    internal void UpdateShadow(bool isDark)
    {
        ConfirmModalShadow.Opacity = isDark ? 0.55 : 0.22;
    }

    private void OnConfirmModalBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private void OnCancelConfirmModalClick(object sender, RoutedEventArgs e) =>
        Close();

    private void OnAcceptConfirmModalClick(object sender, RoutedEventArgs e)
    {
        var action = _pendingConfirmAction;
        Close();
        action?.Invoke();
    }
}
