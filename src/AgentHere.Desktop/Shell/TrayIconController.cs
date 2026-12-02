using System.Drawing;
using System.Windows.Forms;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Shell;

internal sealed class TrayIconController : IDisposable
{
    private readonly LanguageManager _languageManager;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly Icon _icon;
    private bool _disposed;

    public TrayIconController(
        LanguageManager languageManager,
        Action onOpenSettings,
        Action onExit,
        Action? onActivateQuickLaunch = null)
    {
        _languageManager = languageManager;
        _icon = AppIconFactory.CreateDrawingIcon(32);

        _menu = new ContextMenuStrip();
        _settingsItem = new ToolStripMenuItem(Loc.Get("Str_Tray_Settings"), null, (_, _) => onOpenSettings());
        _exitItem = new ToolStripMenuItem(Loc.Get("Str_Tray_Exit"), null, (_, _) => onExit());
        _menu.Items.Add(_settingsItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_exitItem);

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

        _languageManager.LanguageChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged(string _)
    {
        if (_disposed)
        {
            return;
        }

        _settingsItem.Text = Loc.Get("Str_Tray_Settings");
        _exitItem.Text = Loc.Get("Str_Tray_Exit");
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
        _languageManager.LanguageChanged -= OnLanguageChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
