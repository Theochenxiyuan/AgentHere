using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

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
    public static string DescribeConflict(string conflict) =>
        conflict is "modifiers" or "system"
            ? Loc.Get($"Str_Shortcuts_{conflict}")
            : Loc.Format("Str_Shortcuts_Conflict", Loc.Get($"Str_Shortcuts_{conflict}"));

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

        return GlobalHotkeySpec.TryCreate(GetModifiers(), (uint)KeyInterop.VirtualKeyFromKey(key), out var spec) && spec is not null
            ? new HotkeyCaptureResult(HotkeyCaptureOutcome.Captured, spec)
            : new HotkeyCaptureResult(HotkeyCaptureOutcome.InvalidCombo);
    }

    public static HotkeyModifiers GetModifiers()
    {
        // WPF ModifierKeys and the RegisterHotKey flags use the same four bits.
        var modifiers = (HotkeyModifiers)Keyboard.Modifiers;
        return Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)
            ? modifiers | HotkeyModifiers.Win
            : modifiers;
    }
}
