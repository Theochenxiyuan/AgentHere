using System.Windows;
using System.Windows.Input;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class ClipboardImageBubble : System.Windows.Controls.UserControl
{
    private int _pixelWidth;
    private int _pixelHeight;

    public ClipboardImageBubble()
    {
        InitializeComponent();
    }

    internal event Action? AcceptRequested;
    internal event Action? DismissRequested;

    internal void SetImage(ClipboardImage image)
    {
        _pixelWidth = image.PixelWidth;
        _pixelHeight = image.PixelHeight;
        ThumbnailBrush.ImageSource = image.Thumbnail;
        ToolTipPreviewImage.Source = image.Thumbnail;
        DimensionsText.Text = $"{image.PixelWidth} × {image.PixelHeight}";
        RefreshLocalizedText();
    }

    internal void Clear()
    {
        _pixelWidth = 0;
        _pixelHeight = 0;
        ThumbnailBrush.ImageSource = null;
        ToolTipPreviewImage.Source = null;
        DimensionsText.Text = string.Empty;
        ToolTipMetaText.Text = string.Empty;
    }

    internal void RefreshLocalizedText()
    {
        if (_pixelWidth > 0 && _pixelHeight > 0)
        {
            ToolTipMetaText.Text = Loc.Format("Str_Launcher_PendingImageToolTip", _pixelWidth, _pixelHeight);
        }
    }

    internal void SetPlacedBelow(bool placedBelow)
    {
        TopCaret.Visibility = placedBelow ? Visibility.Visible : Visibility.Collapsed;
        BottomCaret.Visibility = placedBelow ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ApplyShadowOpacity(bool isDark) =>
        BubbleShadowEffect.Opacity = isDark ? 0.46 : 0.18;

    private void OnAttachClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AcceptRequested?.Invoke();
    }

    private void OnDismissClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        DismissRequested?.Invoke();
    }

    private void OnBubbleCardMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DismissButton.IsMouseOver || AttachButton.IsMouseOver)
        {
            return;
        }

        e.Handled = true;
    }

    private void OnBubbleCardMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DismissButton.IsMouseOver || AttachButton.IsMouseOver)
        {
            return;
        }

        e.Handled = true;
        AcceptRequested?.Invoke();
    }
}
