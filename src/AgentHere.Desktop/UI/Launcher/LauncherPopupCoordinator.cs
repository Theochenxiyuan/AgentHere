using System.Windows.Controls.Primitives;
using System.Windows.Media.Effects;

namespace AgentHere.Desktop.UI.Launcher;

internal sealed class LauncherPopupCoordinator
{
    private const long ReopenDebounceMs = 180;
    private readonly List<PopupHandle> _entries = [];

    public bool HasOpenPopup => _entries.Any(entry => entry.IsOpen);

    public PopupHandle Register(Popup popup, DropShadowEffect shadowEffect)
    {
        var handle = new PopupHandle(this, popup, shadowEffect);
        _entries.Add(handle);
        return handle;
    }

    public void CloseAll()
    {
        foreach (var entry in _entries)
        {
            entry.Close();
        }
    }

    public void CloseOthers(Popup except)
    {
        foreach (var entry in _entries)
        {
            if (!ReferenceEquals(entry.Popup, except))
            {
                entry.Close();
            }
        }
    }

    public void ApplyShadowOpacity(bool isDark)
    {
        var opacity = isDark ? 0.46 : 0.16;
        foreach (var entry in _entries)
        {
            entry.ShadowEffect.Opacity = opacity;
        }
    }

    private void Toggle(PopupHandle entry, Action? beforeOpen)
    {
        // Prevent immediately re-opening a StaysOpen=False popup when its trigger button was clicked to dismiss it.
        if (Environment.TickCount64 - entry.ClosedTick < ReopenDebounceMs)
        {
            return;
        }

        CloseOthers(entry.Popup);
        if (!entry.IsOpen)
        {
            beforeOpen?.Invoke();
        }

        entry.Popup.IsOpen = !entry.Popup.IsOpen;
    }

    internal sealed class PopupHandle
    {
        private readonly LauncherPopupCoordinator _coordinator;

        internal PopupHandle(LauncherPopupCoordinator coordinator, Popup popup, DropShadowEffect shadowEffect)
        {
            _coordinator = coordinator;
            Popup = popup;
            ShadowEffect = shadowEffect;
        }

        internal Popup Popup { get; }
        internal DropShadowEffect ShadowEffect { get; }
        internal long ClosedTick { get; private set; }

        public bool IsOpen => Popup.IsOpen;

        public void Close() => Popup.IsOpen = false;

        public void Toggle(Action? beforeOpen = null) => _coordinator.Toggle(this, beforeOpen);

        public void Open()
        {
            _coordinator.CloseOthers(Popup);
            Popup.IsOpen = true;
        }

        public void NotifyClosed() => ClosedTick = Environment.TickCount64;
    }
}
