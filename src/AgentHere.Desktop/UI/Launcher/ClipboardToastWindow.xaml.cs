using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Launcher;

public partial class ClipboardToastWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;

    private static readonly Geometry SuccessIconGeometry =
        Geometry.Parse("M1.5,6.2 L4.5,9.2 L10.5,2.8");
    private static readonly Geometry FailureIconGeometry =
        Geometry.Parse("M6,1.2 A4.8,4.8 0 1 1 5.99,1.2 Z M6,3.6 L6,6.5 M6,8.2 L6,8.5");

    private static readonly TimeSpan SuccessDuration = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FailureDuration = TimeSpan.FromSeconds(1.5);
    private static readonly Duration FadeInDuration = new(TimeSpan.FromMilliseconds(120));
    private static readonly Duration FadeOutDuration = new(TimeSpan.FromMilliseconds(220));

    private readonly ThemeManager _themeManager;
    private readonly UiScaleManager _uiScaleManager;
    private readonly DispatcherTimer _hideTimer;
    private long _animationVersion;

    internal ClipboardToastWindow(ThemeManager themeManager, UiScaleManager uiScaleManager)
    {
        _themeManager = themeManager;
        _uiScaleManager = uiScaleManager;
        _hideTimer = new DispatcherTimer();
        _hideTimer.Tick += OnHideTimerTick;

        InitializeComponent();
        ApplyThemeEffects(_themeManager.IsDark);
        OnUiScaleChanged(_uiScaleManager.Scale);
        _themeManager.ThemeChanged += OnThemeChanged;
        _uiScaleManager.ScaleChanged += OnUiScaleChanged;
        Closed += (_, _) =>
        {
            _hideTimer.Stop();
            _themeManager.ThemeChanged -= OnThemeChanged;
            _uiScaleManager.ScaleChanged -= OnUiScaleChanged;
        };
    }

    public bool AllowClose { get; set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            var exStyle = GetWindowStyleEx(handle);
            exStyle |= WsExNoActivate | WsExToolWindow | WsExTransparent;
            SetWindowStyleEx(handle, exStyle);
        }
    }

    internal void ShowCopyResult(bool succeeded, ScreenPixelRect? anchorBounds)
    {
        _animationVersion++;
        _hideTimer.Stop();
        var startOpacity = IsVisible ? Opacity : 0d;
        BeginAnimation(OpacityProperty, null);
        Opacity = startOpacity;

        if (succeeded)
        {
            ToastIconPath.Data = SuccessIconGeometry;
            ToastText.Text = Loc.Get("Str_Launcher_ClipboardCopied");
            ToastStatusBorder.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "SuccessBg");
            ToastStatusBorder.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "SuccessBorder");
            ToastIconPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "SuccessFg");
            ToastText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessFg");
        }
        else
        {
            ToastIconPath.Data = FailureIconGeometry;
            ToastText.Text = Loc.Get("Str_Launcher_ClipboardCopyFailed");
            ToastStatusBorder.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "DangerBg");
            ToastStatusBorder.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "DangerBorder");
            ToastIconPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "DangerFg");
            ToastText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "DangerFg");
        }

        if (!IsVisible)
        {
            Left = -20000;
            Top = -20000;
            Opacity = 0;
            Show();
        }

        UpdateLayout();
        WindowPlacementHelper.PlaceFloatingToastCentered(this, anchorBounds);
        UpdateLayout();
        WindowPlacementHelper.PlaceFloatingToastCentered(this, anchorBounds);

        var fadeIn = new DoubleAnimation(Opacity, 1d, FadeInDuration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        BeginAnimation(OpacityProperty, fadeIn);

        _hideTimer.Interval = succeeded ? SuccessDuration : FailureDuration;
        _hideTimer.Start();
    }

    internal void HideImmediate()
    {
        _animationVersion++;
        _hideTimer.Stop();
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (IsVisible)
        {
            Hide();
        }
    }

    private void OnHideTimerTick(object? sender, EventArgs e)
    {
        _hideTimer.Stop();
        var fadeVersion = ++_animationVersion;
        var fadeOut = new DoubleAnimation(Opacity, 0d, FadeOutDuration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
        };
        fadeOut.Completed += (_, _) =>
        {
            if (fadeVersion == _animationVersion && IsVisible)
            {
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    private void OnThemeChanged(bool isDark) => ApplyThemeEffects(isDark);

    private void ApplyThemeEffects(bool isDark)
    {
        ToastShadowEffect.Opacity = isDark ? 0.44 : 0.16;
    }

    private void OnUiScaleChanged(double scale) =>
        ToastRootGrid.LayoutTransform = UiScaleManager.CreateTransform(scale);

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideImmediate();
        }
    }

    private static long GetWindowStyleEx(IntPtr handle) =>
        IntPtr.Size == 8
            ? GetWindowLongPtr64(handle, GwlExStyle).ToInt64()
            : GetWindowLong32(handle, GwlExStyle);

    private static void SetWindowStyleEx(IntPtr handle, long value)
    {
        if (IntPtr.Size == 8)
        {
            _ = SetWindowLongPtr64(handle, GwlExStyle, new IntPtr(value));
        }
        else
        {
            _ = SetWindowLong32(handle, GwlExStyle, unchecked((int)value));
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial IntPtr GetWindowLongPtr64(IntPtr handle, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr64(IntPtr handle, int index, IntPtr newLong);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong32(IntPtr handle, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static partial int SetWindowLong32(IntPtr handle, int index, int newLong);
}
