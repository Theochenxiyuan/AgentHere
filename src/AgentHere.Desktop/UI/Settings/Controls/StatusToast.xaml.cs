using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class StatusToast : System.Windows.Controls.UserControl
{
    private readonly DispatcherTimer _clearTimer;
    private Action? _pendingAction;

    public StatusToast()
    {
        _clearTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.6),
        };
        _clearTimer.Tick += (_, _) => Hide();

        InitializeComponent();
    }

    internal void ShowProgress(string message)
    {
        _clearTimer.Stop();
        ClearAction();
        StatusToastText.Text = message;
        Visibility = Visibility.Visible;
        IsHitTestVisible = false;
        StatusToastDismissButton.Visibility = Visibility.Collapsed;
        StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "BgPopup");
        StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "BgPopup");
        StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "BorderOuter");
        StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
    }

    internal void ShowStatus(string message, bool isError)
    {
        _clearTimer.Stop();
        ClearAction();
        StatusToastText.Text = message;
        Visibility = Visibility.Visible;

        if (isError)
        {
            IsHitTestVisible = true;
            StatusToastDismissButton.Visibility = Visibility.Visible;
            StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
            StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
            _clearTimer.Interval = TimeSpan.FromSeconds(5.5);
            _clearTimer.Start();
        }
        else
        {
            IsHitTestVisible = false;
            StatusToastDismissButton.Visibility = Visibility.Collapsed;
            StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "BgPopup");
            StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "BgPopup");
            StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "BorderOuter");
            StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            _clearTimer.Interval = TimeSpan.FromSeconds(2.6);
            _clearTimer.Start();
        }
    }

    /// <summary>Shows a neutral message with one action button (for example, undo) that stays a little longer.</summary>
    internal void ShowAction(string message, string actionText, Action onAction)
    {
        ShowStatus(message, isError: false);
        _pendingAction = onAction;
        StatusToastActionButton.Content = actionText;
        StatusToastActionButton.Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        _clearTimer.Stop();
        _clearTimer.Interval = TimeSpan.FromSeconds(6);
        _clearTimer.Start();
    }

    internal void UpdateShadow(bool isDark)
    {
        StatusToastShadow.Opacity = isDark ? 0.42 : 0.16;
    }

    internal void StopTimer()
    {
        _clearTimer.Stop();
    }

    private void OnDismissStatusToastClick(object sender, RoutedEventArgs e) => Hide();

    private void OnStatusToastActionClick(object sender, RoutedEventArgs e)
    {
        var action = _pendingAction;
        Hide();
        action?.Invoke();
    }

    private void Hide()
    {
        _clearTimer.Stop();
        ClearAction();
        Visibility = Visibility.Collapsed;
    }

    private void ClearAction()
    {
        _pendingAction = null;
        StatusToastActionButton.Visibility = Visibility.Collapsed;
    }
}
