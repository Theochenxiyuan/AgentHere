using System.Drawing;
using System.Windows.Forms;
using AgentHere.Desktop.UI;

namespace AgentHere.Desktop.Shell;

internal sealed class TrayIconController : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly TrayContextMenuWindow _menuWindow;
    private readonly Icon _icon;
    private bool _disposed;

    public TrayIconController(
        ThemeManager themeManager,
        UiScaleManager uiScaleManager,
        Action onOpenSettings,
        Action onOpenHistory,
        Action onExit,
        Action? onActivateQuickLaunch = null,
        Action? onOpenUpdate = null)
    {
        _icon = AppIconFactory.CreateDrawingIcon(32);
        _menuWindow = new TrayContextMenuWindow(
            themeManager: themeManager,
            uiScaleManager: uiScaleManager,
            onOpenSettings: onOpenSettings,
            onOpenHistory: onOpenHistory,
            onExit: onExit,
            onActivateQuickLaunch: onActivateQuickLaunch,
            onOpenUpdate: onOpenUpdate);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "AgentHere",
            Visible = false,
        };

        _notifyIcon.MouseUp += OnNotifyIconMouseUp;

        if (onActivateQuickLaunch is not null)
        {
            _notifyIcon.DoubleClick += (_, _) =>
            {
                _menuWindow.HideMenu();
                onActivateQuickLaunch();
            };
        }
    }

    private void OnNotifyIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (_disposed || e.Button != MouseButtons.Right)
        {
            return;
        }

        _menuWindow.ShowAtCursor();
    }

    public void UpdateHotkeyHint(string? displayGesture)
    {
        if (_disposed)
        {
            return;
        }

        _menuWindow.UpdateHotkeyHint(displayGesture);
    }

    public void SetUpdateVersion(string? version)
    {
        if (_disposed)
        {
            return;
        }

        _menuWindow.SetUpdateVersion(version);
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.Visible = visible;
        if (!visible)
        {
            _menuWindow.HideMenu();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.MouseUp -= OnNotifyIconMouseUp;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menuWindow.AllowClose = true;
        _menuWindow.Close();
        _icon.Dispose();
    }
}
