using System.Windows;
using System.Windows.Input;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class ConfirmDialogOverlay : System.Windows.Controls.UserControl
{
    private Action? _pendingConfirmAction;
    private Action? _pendingCancelAction;

    public ConfirmDialogOverlay()
    {
        InitializeComponent();
    }

    internal bool IsOpen => Visibility == Visibility.Visible;

    internal void Show(
        string title,
        string message,
        string actionText,
        Action onConfirm,
        bool isDestructive = true,
        Action? onCancel = null)
    {
        _pendingConfirmAction = onConfirm;
        _pendingCancelAction = onCancel;
        ConfirmModalTitleText.Text = title;
        ConfirmModalMessageText.Text = message;
        ConfirmModalActionButton.Content = actionText;
        ConfirmModalActionButton.SetResourceReference(
            StyleProperty,
            isDestructive ? "DangerSmallButtonStyle" : "PrimaryButtonStyle");
        ConfirmModalActionButton.Padding = isDestructive
            ? new Thickness(14, 5.5, 14, 5.5)
            : new Thickness(14, 6.5, 14, 6.5);
        Visibility = Visibility.Visible;
    }

    internal void Close()
    {
        var cancelAction = _pendingCancelAction;
        _pendingConfirmAction = null;
        _pendingCancelAction = null;
        Visibility = Visibility.Collapsed;
        cancelAction?.Invoke();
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
        _pendingConfirmAction = null;
        _pendingCancelAction = null;
        Visibility = Visibility.Collapsed;
        action?.Invoke();
    }
}
