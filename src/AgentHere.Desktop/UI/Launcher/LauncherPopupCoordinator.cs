using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AgentHere.Desktop.UI.Launcher;

internal sealed class LauncherPopupCoordinator
{
    private readonly List<PopupHandle> _entries = [];

    public LauncherPopupCoordinator()
    {
        // Watched at the input manager level because an open StaysOpen=False popup holds mouse capture
        // and closes itself while the press is routed, before the trigger button sees it.
        InputManager.Current.PreProcessInput += OnPreProcessInput;
        InputManager.Current.PostProcessInput += OnPostProcessInput;
    }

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

    private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
    {
        if (IsLeftButtonEvent(e.StagingItem.Input, Mouse.PreviewMouseDownEvent))
        {
            foreach (var entry in _entries)
            {
                entry.PressStartedWhileOpen = entry.IsOpen;
            }
        }
    }

    private void OnPostProcessInput(object sender, ProcessInputEventArgs e)
    {
        if (IsLeftButtonEvent(e.StagingItem.Input, Mouse.MouseUpEvent))
        {
            // Click is raised while the release is routed; clear afterwards so later keyboard toggles behave normally.
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                foreach (var entry in _entries)
                {
                    entry.PressStartedWhileOpen = false;
                }
            });
        }
    }

    private static bool IsLeftButtonEvent(InputEventArgs input, RoutedEvent routedEvent) =>
        input is MouseButtonEventArgs { ChangedButton: MouseButton.Left } args &&
        ReferenceEquals(args.RoutedEvent, routedEvent);

    private void Toggle(PopupHandle entry, Action? beforeOpen)
    {
        // The press that started while the popup was open already dismissed it; the Click that follows
        // on release must not open it again.
        if (entry.PressStartedWhileOpen)
        {
            entry.PressStartedWhileOpen = false;
            entry.Close();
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
        internal bool PressStartedWhileOpen { get; set; }

        public bool IsOpen => Popup.IsOpen;

        public void Close() => Popup.IsOpen = false;

        public void Toggle(Action? beforeOpen = null) => _coordinator.Toggle(this, beforeOpen);

        public void Open()
        {
            _coordinator.CloseOthers(Popup);
            Popup.IsOpen = true;
        }
    }
}
