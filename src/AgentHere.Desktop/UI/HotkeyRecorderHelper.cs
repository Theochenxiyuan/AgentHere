using System.Windows.Input;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI;

internal enum HotkeyCaptureOutcome
{
    Cancel,
    IgnoreModifierOnly,
    InvalidCombo,
    Captured,
}

internal readonly record struct HotkeyCaptureResult(
    HotkeyCaptureOutcome Outcome,
    GlobalHotkeySpec? Spec = null);

internal static class HotkeyRecorderHelper
{
    public static HotkeyCaptureResult TryCapture(System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            return new HotkeyCaptureResult(HotkeyCaptureOutcome.Cancel);
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return new HotkeyCaptureResult(HotkeyCaptureOutcome.IgnoreModifierOnly);
        }

        var modifiers = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows) ||
            Keyboard.IsKeyDown(Key.LWin) ||
            Keyboard.IsKeyDown(Key.RWin))
        {
            modifiers |= HotkeyModifiers.Win;
        }

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        return GlobalHotkeySpec.TryCreate(modifiers, virtualKey, out var spec) && spec is not null
            ? new HotkeyCaptureResult(HotkeyCaptureOutcome.Captured, spec)
            : new HotkeyCaptureResult(HotkeyCaptureOutcome.InvalidCombo);
    }
}
