using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private IReadOnlyDictionary<string, GlobalHotkeySpec> _shortcuts = LauncherShortcutMap.Defaults;
    internal bool TargetShortcutHintPending { get; set; }

    private void OnPromptTextChanged(object sender, TextChangedEventArgs e)
    {
        UpdatePromptPlaceholder();
        OnPromptTextEditedForHistory();
        if (!_isSettingPromptText && !TemplateParameterBar.HasActiveTemplate)
        {
            if (TryLiftTemplateFromPromptText())
            {
                return;
            }

            TemplateSuggestions.UpdateSuggestions(PromptTextBox.Text, _templates);
        }
        else
        {
            TemplateSuggestions.Close();
        }

        BottomBar.UpdateActionButtons();
    }

    private void OnPromptPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (TemplateSuggestions.IsOpen)
        {
            if (e.Key == Key.Down)
            {
                TemplateSuggestions.MoveSelection(1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up)
            {
                TemplateSuggestions.MoveSelection(-1);
                e.Handled = true;
                return;
            }

            if (e.Key is Key.Enter or Key.Tab)
            {
                TemplateSuggestions.ApplySelected();
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Back &&
            !e.IsRepeat &&
            Keyboard.Modifiers == ModifierKeys.None &&
            TemplateParameterBar.HasActiveTemplate &&
            PromptTextBox.CaretIndex == 0 &&
            PromptTextBox.SelectionLength == 0)
        {
            ClearActiveTemplate(markManualEdit: true);
            e.Handled = true;
            return;
        }

        if (TryHandleHistoryKey(e))
        {
            e.Handled = true;
            return;
        }

        if (IsPasteGesture(e))
        {
            e.Handled = TryPasteClipboardAttachment();
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                var caret = PromptTextBox.CaretIndex;
                var current = PromptTextBox.Text;
                var selectionLength = PromptTextBox.SelectionLength;
                PromptTextBox.Text = current.Remove(caret, selectionLength).Insert(caret, "\n");
                PromptTextBox.CaretIndex = caret + 1;
                e.Handled = true;
                return;
            }

            e.Handled = true;
            var mode = Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
                ? LaunchMode.OpenAgent
                : LaunchMode.SendTask;
            SubmitPrompt(mode);
            return;
        }

        if (e.Key == Key.Tab)
        {
            e.Handled = true;
            if (TemplateParameterBar.HasParameters &&
                Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
            {
                if (Keyboard.Modifiers == ModifierKeys.Shift)
                {
                    _ = TemplateParameterBar.FocusLastParameter();
                }
                else
                {
                    _ = TemplateParameterBar.FocusFirstParameter();
                }

                return;
            }

            if (TargetShortcutHintPending && StatusBanner.Visibility != Visibility.Visible &&
                Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
            {
                TargetShortcutHintPending = false;
                var forward = _shortcuts[LauncherShortcutMap.CycleTarget];
                var gesture = Keyboard.Modifiers == ModifierKeys.Shift
                    ? LauncherShortcutMap.Get(_shortcuts, LauncherShortcutMap.PreviousTarget) ?? forward
                    : forward;
                var messageKey = _settings.GlobalHotkeyEnabled && gesture == _shortcuts[LauncherShortcutMap.Global]
                    ? "Str_Launcher_TargetShortcutConflict"
                    : "Str_Launcher_TargetShortcutChanged";
                ShowStatusBanner(Loc.Format(messageKey, gesture.CanonicalString), isWarning: true);
                OnboardingStateStore.DismissTargetShortcutHint();
            }
        }
    }

    private bool TryHandleSwitchShortcut(Key key, HotkeyModifiers modifiers)
    {
        if (LauncherShortcutMap.Match(_shortcuts, modifiers, (uint)KeyInterop.VirtualKeyFromKey(key)) is not { } action)
        {
            return false;
        }

        CloseAllPopups();
        switch (action)
        {
            case LauncherShortcutMap.CycleTarget: BottomBar.CycleTarget(1); break;
            case LauncherShortcutMap.PreviousTarget: BottomBar.CycleTarget(-1); break;
            case LauncherShortcutMap.CycleLaunchMode: BottomBar.CycleLaunchMode(1); break;
            case LauncherShortcutMap.PreviousLaunchMode: BottomBar.CycleLaunchMode(-1); break;
            case LauncherShortcutMap.CycleModel: BottomBar.CycleModel(1); break;
            case LauncherShortcutMap.PreviousModel: BottomBar.CycleModel(-1); break;
        }

        return true;
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (HeaderBar.TryHandleFolderDropdownKey(e))
        {
            e.Handled = true;
            return;
        }

        if (TryHandleInlineKey(e))
        {
            e.Handled = true;
            return;
        }

        if (!IsInlineViewActive && ComposePanel.IsKeyboardFocusWithin &&
            (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control)) != 0 &&
            TryHandleSwitchShortcut(e.Key == Key.System ? e.SystemKey : e.Key, HotkeyRecorderHelper.GetModifiers()))
        {
            e.Handled = true;
            return;
        }

        if (!IsInlineViewActive &&
            !_popupCoordinator.HasOpenPopup &&
            !PromptTextBox.IsKeyboardFocusWithin &&
            IsPasteGesture(e) &&
            HasPendingClipboardImage)
        {
            e.Handled = TryPasteClipboardAttachment();
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_popupCoordinator.HasOpenPopup)
            {
                CloseAllPopups();
                FocusPromptInput();
            }
            else if (TemplateParameterBar.TryCloseOpenDropdown())
            {
                // Keep focus on the ComboBox after closing its dropdown.
            }
            else if (TemplateSuggestions.IsPanelVisible)
            {
                TemplateSuggestions.Close();
            }
            else if (!IsInlineViewActive && TemplateParameterBar.HasActiveTemplate)
            {
                ClearActiveTemplateAndFocusPrompt();
            }
            else
            {
                HideLauncher();
            }
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isPrewarming || _suppressDeactivateHide || _popupCoordinator.HasOpenPopup)
        {
            return;
        }

        if (!_hideOnDeactivate || IsInlineViewActive)
        {
            CloseAllPopups();
            return;
        }

        HideLauncher();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideLauncher();
        }
    }

    private void OnCardMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        CloseAllPopups();
        SuspendClipboardImageBubbleForDrag();
        try
        {
            DragMove();
        }
        finally
        {
            ResumeClipboardImageBubbleAfterDrag();
        }
    }

    private void OnWindowPreviewDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (IsInlineViewActive)
        {
            e.Effects = System.Windows.DragDropEffects.None;
            FileDropOverlay.Visibility = Visibility.Collapsed;
            e.Handled = true;
            return;
        }

        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            FileDropOverlay.Visibility = Visibility.Visible;
            e.Handled = true;
        }
        else
        {
            FileDropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowPreviewDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        var position = e.GetPosition(LauncherCardBorder);
        if (position.X <= 0 ||
            position.Y <= 0 ||
            position.X >= LauncherCardBorder.ActualWidth ||
            position.Y >= LauncherCardBorder.ActualHeight)
        {
            FileDropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowPreviewDrop(object sender, System.Windows.DragEventArgs e)
    {
        FileDropOverlay.Visibility = Visibility.Collapsed;
        if (IsInlineViewActive || !e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            return;
        }

        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] droppedPaths &&
            droppedPaths.Length > 0)
        {
            AppendExternalPaths(droppedPaths);
            FocusPromptInput();
            e.Handled = true;
        }
    }
}
