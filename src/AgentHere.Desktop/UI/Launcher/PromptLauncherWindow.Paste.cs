using System.Windows;
using System.Windows.Input;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private static bool IsPasteGesture(System.Windows.Input.KeyEventArgs e) =>
        (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) ||
        (e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Shift);

    private void InitializePasteHandling()
    {
        // The Pasting event covers every paste route (keyboard and the text box context menu).
        System.Windows.DataObject.AddPastingHandler(PromptTextBox, OnPromptTextPasting);
        CapsulesBar.PastedTextExpandRequested += InsertPromptText;
    }

    /// <summary>
    /// Handles pastes the text box cannot: copied files become file capsules and bitmaps become image capsules.
    /// Returns false when the clipboard holds text, so the default text paste runs.
    /// </summary>
    private bool TryPasteClipboardAttachment()
    {
        var attachment = _clipboardImageMonitor?.ReadAttachment() ?? ClipboardAttachmentReader.Read();
        switch (attachment.Kind)
        {
            case ClipboardAttachmentKind.Files:
                ClearPendingClipboardImage();
                AppendExternalPaths(attachment.Paths!);
                return true;
            case ClipboardAttachmentKind.Image:
                if (CapsulesBar.TryAddPastedImage(attachment.Image!))
                {
                    OnClipboardImagePasted(attachment.Image!);
                    BottomBar.UpdateActionButtons();
                }
                else
                {
                    ShowAttachmentLimitBanner();
                }

                return true;
            case ClipboardAttachmentKind.UnreadableImage:
                ShowStatusBanner(Loc.Get("Str_Launcher_PasteImageFailed"), isWarning: true);
                return true;
            default:
                ClearPendingClipboardImage();
                return false;
        }
    }

    /// <summary>
    /// Long text becomes a pasted-text capsule. Other multi-line text is inserted by hand,
    /// because a single-line text box drops everything after the first line break.
    /// </summary>
    private void OnPromptTextPasting(object sender, DataObjectPastingEventArgs e)
    {
        var text = ReadPastedText(e.SourceDataObject);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var normalized = PastedTextPolicy.Normalize(text);
        if (_settings.CollapseLongPastedText && PastedTextPolicy.ShouldCollapse(normalized))
        {
            e.CancelCommand();
            if (CapsulesBar.TryAddPastedText(normalized))
            {
                BottomBar.UpdateActionButtons();
            }
            else
            {
                ShowAttachmentLimitBanner();
            }

            return;
        }

        if (normalized.Contains('\n'))
        {
            e.CancelCommand();
            InsertPromptText(normalized);
        }
    }

    private static string? ReadPastedText(System.Windows.IDataObject data)
    {
        try
        {
            return data.GetData(System.Windows.DataFormats.UnicodeText, autoConvert: true) as string
                ?? data.GetData(System.Windows.DataFormats.Text, autoConvert: true) as string;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    /// <summary>Inserts text at the caret, replacing the current selection, without the single-line paste filter.</summary>
    private void InsertPromptText(string text)
    {
        var start = PromptTextBox.SelectionStart;
        var length = PromptTextBox.SelectionLength;
        PromptTextBox.Text = PromptTextBox.Text.Remove(start, length).Insert(start, text);
        if (!TemplateParameterBar.IsKeyboardFocusWithin)
        {
            _ = Keyboard.Focus(PromptTextBox);
            PromptTextBox.CaretIndex = Math.Min(start + text.Length, PromptTextBox.Text.Length);
        }
    }

    private void ShowAttachmentLimitBanner() =>
        ShowStatusBanner(
            Loc.Format("Str_Launcher_AttachmentLimitReached", ExplorerActivationProtocol.MaximumSelectedPathCount),
            isWarning: true);

    private void AppendExternalPaths(IReadOnlyList<string> paths)
    {
        var result = CapsulesBar.AppendDroppedPaths(paths, _workingDirectory, _isUnboundWorkspace);
        if (!result.HasCandidates)
        {
            return;
        }

        if (result.TruncatedAttemptedTotal is int attemptedTotal)
        {
            ShowStatusBanner(
                Loc.Format("Str_Launcher_SelectionTruncated", ExplorerActivationProtocol.MaximumSelectedPathCount, attemptedTotal),
                isWarning: true);
        }

        BottomBar.UpdateActionButtons();
    }

    private bool PrefersWorkspaceForPastedFiles =>
        PastedImageLocations.Normalize(_settings.PastedImageLocation) == PastedImageLocations.Workspace;

    private string SavePastedImage(byte[] pngBytes, int imageNumber) =>
        PastedImageStore.Save(new PastedImageSaveRequest(
            PngBytes: pngBytes,
            Sequence: imageNumber,
            WorkspaceDirectory: _isUnboundWorkspace ? null : _workingDirectory,
            PreferWorkspace: PrefersWorkspaceForPastedFiles,
            TempDirectory: PastedImageStore.DefaultTempDirectory,
            Now: DateTimeOffset.Now,
            KeepPaths: PromptHistoryOperations.GetAttachedPaths(_history.Entries)));

    private string SavePastedText(string text, int textNumber) =>
        PastedTextStore.Save(new PastedTextSaveRequest(
            Text: text,
            Sequence: textNumber,
            WorkspaceDirectory: _isUnboundWorkspace ? null : _workingDirectory,
            PreferWorkspace: PrefersWorkspaceForPastedFiles,
            TempDirectory: PastedTextStore.DefaultTempDirectory,
            Now: DateTimeOffset.Now,
            KeepPaths: PromptHistoryOperations.GetAttachedPaths(_history.Entries)));
}
