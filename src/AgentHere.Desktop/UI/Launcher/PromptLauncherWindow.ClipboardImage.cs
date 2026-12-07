using AgentHere.Core.Execution;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private readonly ClipboardImageMonitor? _clipboardImageMonitor;
    private DateTimeOffset? _lastHiddenAt;

    private void InitializeClipboardImageOffers()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && !_isPrewarming)
            {
                _lastHiddenAt = DateTimeOffset.Now;
            }
        };
        CapsulesBar.PendingImageAcceptRequested += AcceptPendingClipboardImage;
        CapsulesBar.PendingImageDismissed += fingerprint => _clipboardImageMonitor?.MarkHandled(fingerprint);

        if (_clipboardImageMonitor is not null)
        {
            _clipboardImageMonitor.ImageCopied += OnClipboardImageCopiedWhileOpen;
            Closed += (_, _) => _clipboardImageMonitor.ImageCopied -= OnClipboardImageCopiedWhileOpen;
        }
    }

    /// <summary>Offers an image copied since the launcher last closed, right after a new activation reset the context.</summary>
    private void OfferClipboardImageOnShow()
    {
        var settings = _settings;
        var lastHiddenAt = _lastHiddenAt;
        var candidate = _clipboardImageMonitor?.TryTakeOffer(copiedAt => ClipboardImageOfferPolicy.Decide(
            copiedAt,
            lastHiddenAt,
            DateTimeOffset.Now,
            settings.ClipboardImageHintEnabled,
            settings.ClipboardImageAutoAttachSeconds));
        if (candidate is not null)
        {
            ApplyClipboardImageOffer(candidate);
        }
    }

    private void OnClipboardImageCopiedWhileOpen()
    {
        if (!IsVisible || _isPrewarming || IsInlineViewActive || _clipboardImageMonitor is null)
        {
            return;
        }

        var settings = _settings;
        var candidate = _clipboardImageMonitor.TryTakeOffer(_ => ClipboardImageOfferPolicy.DecideWhileOpen(
            settings.ClipboardImageHintEnabled,
            settings.ClipboardImageHintWhileOpen));
        if (candidate is not null)
        {
            ApplyClipboardImageOffer(candidate);
        }
    }

    private void ApplyClipboardImageOffer(ClipboardImageCandidate candidate)
    {
        // At the attachment limit an auto attach falls back to the pending capsule, which explains the limit on click.
        if (candidate.Offer == ClipboardImageOffer.AutoAttach && CapsulesBar.TryAddPastedImage(candidate.Image))
        {
            _clipboardImageMonitor?.MarkHandled(candidate.Fingerprint);
        }
        else
        {
            CapsulesBar.ShowPendingImage(candidate.Image, candidate.Fingerprint);
        }

        BottomBar.UpdateActionButtons();
    }

    private void AcceptPendingClipboardImage()
    {
        if (CapsulesBar.TryAcceptPendingImage(out var fingerprint))
        {
            _clipboardImageMonitor?.MarkHandled(fingerprint);
            BottomBar.UpdateActionButtons();
        }
        else
        {
            ShowAttachmentLimitBanner();
        }

        FocusPromptInput();
    }

    /// <summary>A pasted clipboard image is never offered again, and replaces the same image waiting as a pending capsule.</summary>
    private void OnClipboardImagePasted(ClipboardImage image)
    {
        var fingerprint = ClipboardImageTracker.ComputeFingerprint(image.PngBytes);
        _clipboardImageMonitor?.MarkHandled(fingerprint);
        CapsulesBar.RemovePendingImage(fingerprint);
    }

    private void SyncPendingClipboardImageWithSettings()
    {
        if (!_settings.ClipboardImageHintEnabled)
        {
            CapsulesBar.RemovePendingImage();
        }
    }
}
