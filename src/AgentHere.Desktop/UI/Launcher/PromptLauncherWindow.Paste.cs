using System.Windows.Input;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private static bool IsPasteGesture(System.Windows.Input.KeyEventArgs e) =>
        (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) ||
        (e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Shift);

    /// <summary>
    /// Handles pastes the text box cannot: copied files become file capsules and bitmaps become image capsules.
    /// Returns false when the clipboard holds text, so the default text paste runs.
    /// </summary>
    private bool TryPasteClipboardAttachment()
    {
        var attachment = ClipboardAttachmentReader.Read();
        switch (attachment.Kind)
        {
            case ClipboardAttachmentKind.Files:
                AppendExternalPaths(attachment.Paths!);
                return true;
            case ClipboardAttachmentKind.Image:
                if (CapsulesBar.TryAddPastedImage(attachment.Image!))
                {
                    BottomBar.UpdateActionButtons();
                }
                else
                {
                    ShowStatusBanner(
                        Loc.Format("Str_Launcher_AttachmentLimitReached", ExplorerActivationProtocol.MaximumSelectedPathCount),
                        isWarning: true);
                }

                return true;
            case ClipboardAttachmentKind.UnreadableImage:
                ShowStatusBanner(Loc.Get("Str_Launcher_PasteImageFailed"), isWarning: true);
                return true;
            default:
                return false;
        }
    }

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

    private string SavePastedImage(byte[] pngBytes, int imageNumber) =>
        PastedImageStore.Save(new PastedImageSaveRequest(
            PngBytes: pngBytes,
            Sequence: imageNumber,
            WorkspaceDirectory: _isUnboundWorkspace ? null : _workingDirectory,
            PreferWorkspace: PastedImageLocations.Normalize(_settings.PastedImageLocation) == PastedImageLocations.Workspace,
            TempDirectory: PastedImageStore.DefaultTempDirectory,
            Now: DateTimeOffset.Now));
}
