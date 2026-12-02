using System.Drawing;
using System.Windows.Forms;

namespace AgentHere.Desktop.Shell;

internal sealed class TrayIconController : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _icon;
    private bool _disposed;

    public TrayIconController(
        Action onOpenSettings,
        Action onExit,
        Action? onActivateQuickLaunch = null)
    {
        _icon = AppIconFactory.CreateDrawingIcon(32);

        _menu = new ContextMenuStrip();
        _menu.Items.Add("设置...", null, (_, _) => onOpenSettings());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出", null, (_, _) => onExit());

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "AgentHere",
            ContextMenuStrip = _menu,
            Visible = false,
        };

        if (onActivateQuickLaunch is not null)
        {
            _notifyIcon.DoubleClick += (_, _) => onActivateQuickLaunch();
        }
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.Visible = visible;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
