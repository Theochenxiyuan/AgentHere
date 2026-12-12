using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class ShortcutRow : System.Windows.Controls.UserControl
{
    private string _beforeRecording = string.Empty;

    internal ShortcutRow(string action)
    {
        ActionId = action;
        InitializeComponent();
        ActionLabel.SetResourceReference(TextBlock.TextProperty, $"Str_Shortcuts_{action}");
        SetGesture(LauncherShortcutMap.Defaults[action]);
    }

    internal string ActionId { get; }
    internal bool IsRecording => Recorder.IsKeyboardFocused;
    internal event Action? Changed;
    internal event Action<bool>? RecordingChanged;

    internal GlobalHotkeySpec? Gesture { get; private set; }

    internal string InvalidGestureMessage =>
        LauncherShortcutMap.GetInvalidGestureConflict(Recorder.Text) is { } conflict
            ? HotkeyRecorderHelper.DescribeConflict(conflict)
            : Loc.Get(ActionId == LauncherShortcutMap.Global
                ? "Str_Settings_General_Hotkey_InvalidCombo"
                : "Str_Shortcuts_modifiers");

    internal void SetGesture(GlobalHotkeySpec gesture) => Recorder.Text = gesture.DisplayString;

    internal void RefreshReverseHint()
    {
        var hint = ActionId == LauncherShortcutMap.Global || Gesture is not { } gesture
            ? null
            : LauncherShortcutMap.GetReverse(ActionId, gesture) is { } reverse
                ? Loc.Format("Str_Shortcuts_Reverse", reverse.DisplayString)
                : Loc.Get("Str_Shortcuts_NoReverse");
        ReverseHint.Text = hint;
        ReverseHint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowFeedback(string? message, bool error)
    {
        Feedback.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerFg" : "WarningFg");
        Feedback.Text = message;
        Feedback.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnResetClick(object sender, RoutedEventArgs e) => SetGesture(LauncherShortcutMap.Defaults[ActionId]);

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        Gesture = GlobalHotkeySpec.TryParse(Recorder.Text, out var spec) ? spec : null;
        ResetButton.IsEnabled = Gesture != LauncherShortcutMap.Defaults[ActionId];
        RefreshReverseHint();
        Changed?.Invoke();
    }

    private void OnRecorderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsRecording)
        {
            e.Handled = true;
            Recorder.Focus();
        }
    }

    private void OnRecorderFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        _beforeRecording = Recorder.Text;
        Recorder.SelectAll();
        RecordingChanged?.Invoke(true);
    }

    private void OnRecorderBlurred(object sender, KeyboardFocusChangedEventArgs e)
    {
        RecordingChanged?.Invoke(false);
        if (Gesture is { } gesture)
        {
            SetGesture(gesture);
        }
    }

    private void OnRecorderKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // A global binding held by another app may never reach this window. Allow typing its name.
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            if (e.Key == Key.Escape)
            {
                Recorder.Text = _beforeRecording;
            }
            else if (e.Key != Key.Enter)
            {
                return;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key is Key.Enter or Key.Insert)
        {
            Recorder.Text = e.Key == Key.Enter ? "Shift + Enter" : "Shift + Insert";
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key is not (>= Key.F1 and <= Key.F12))
        {
            return;
        }
        else
        {
            e.Handled = true;
            var capture = HotkeyRecorderHelper.TryCapture(e);
            if (capture.Spec is null)
            {
                if (capture.Outcome == HotkeyCaptureOutcome.InvalidCombo)
                {
                    ShowFeedback(Loc.Get("Str_Shortcuts_Unsupported"), true);
                }

                return;
            }

            SetGesture(capture.Spec);
        }

        e.Handled = true;
        Focus();
    }
}
