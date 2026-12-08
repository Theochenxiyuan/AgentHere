using System.Windows;
using System.Windows.Controls.Primitives;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private const double ClipboardBubbleShadowMargin = 10;
    private const double ClipboardBubbleGap = 4;

    private readonly ClipboardImageMonitor? _clipboardImageMonitor;
    private DateTimeOffset? _lastHiddenAt;
    private PendingClipboardImageOffer? _pendingClipboardOffer;
    private bool _isDraggingWindow;

    private bool HasPendingClipboardImage => _pendingClipboardOffer is not null;

    private void InitializeClipboardImageOffers()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && !_isPrewarming)
            {
                _lastHiddenAt = DateTimeOffset.Now;
                ClipboardImagePopup.IsOpen = false;
            }
        };

        LocationChanged += (_, _) => RepositionClipboardImagePopup();

        ClipboardImagePopup.CustomPopupPlacementCallback = PlaceClipboardImageBubble;
        ClipboardImageBubbleContent.AcceptRequested += AcceptPendingClipboardImage;
        ClipboardImageBubbleContent.DismissRequested += DismissPendingClipboardImage;

        if (_clipboardImageMonitor is not null)
        {
            _clipboardImageMonitor.ImageCopied += OnClipboardImageCopiedWhileOpen;
            _clipboardImageMonitor.ClipboardImageCleared += OnClipboardImageCleared;
            Closed += (_, _) =>
            {
                _clipboardImageMonitor.ImageCopied -= OnClipboardImageCopiedWhileOpen;
                _clipboardImageMonitor.ClipboardImageCleared -= OnClipboardImageCleared;
            };
        }
    }

    private void ApplyClipboardImageBubbleTheme(bool isDark) =>
        ClipboardImageBubbleContent.ApplyShadowOpacity(isDark);

    private void RefreshPendingClipboardImageLocalization() =>
        ClipboardImageBubbleContent.RefreshLocalizedText();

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
        else
        {
            // Another image replaced the clipboard; close any stale offer so Ctrl+V always matches the bubble.
            ClearPendingClipboardImage();
        }
    }

    private void OnClipboardImageCleared()
    {
        if (_pendingClipboardOffer is not null)
        {
            ClearPendingClipboardImage();
        }
    }

    private void ApplyClipboardImageOffer(ClipboardImageCandidate candidate)
    {
        // At the attachment limit an auto attach falls back to the suggestion bubble, which explains the limit on confirm.
        if (candidate.Offer == ClipboardImageOffer.AutoAttach && CapsulesBar.TryAddPastedImage(candidate.Image))
        {
            _clipboardImageMonitor?.MarkHandled(candidate.Fingerprint);
            ClearPendingClipboardImage();
        }
        else
        {
            ShowPendingClipboardImage(candidate.Image, candidate.Fingerprint);
        }

        BottomBar.UpdateActionButtons();
    }

    private void ShowPendingClipboardImage(ClipboardImage image, string fingerprint)
    {
        _pendingClipboardOffer = new PendingClipboardImageOffer(image, fingerprint);
        ClipboardImageBubbleContent.SetImage(image);
        ClipboardImageBubbleContent.SetPlacedBelow(false);
        SyncClipboardImageBubbleOpenState();
    }

    private void SyncClipboardImageBubbleOpenState()
    {
        var shouldShow = _pendingClipboardOffer is not null &&
            IsVisible &&
            !_isPrewarming &&
            !_isWindowCloaked &&
            !IsInlineViewActive &&
            !_isDraggingWindow;

        if (!shouldShow)
        {
            ClipboardImagePopup.IsOpen = false;
            return;
        }

        if (!ClipboardImagePopup.IsOpen)
        {
            ClipboardImagePopup.IsOpen = true;
        }
        else
        {
            RepositionClipboardImagePopup();
        }
    }

    private void ClearPendingClipboardImage(string? fingerprint = null)
    {
        if (_pendingClipboardOffer is null ||
            (fingerprint is not null && !string.Equals(_pendingClipboardOffer.Fingerprint, fingerprint, StringComparison.Ordinal)))
        {
            return;
        }

        _pendingClipboardOffer = null;
        ClipboardImagePopup.IsOpen = false;
        ClipboardImageBubbleContent.Clear();
    }

    private void AcceptPendingClipboardImage()
    {
        if (_pendingClipboardOffer is not { } offer)
        {
            return;
        }

        if (CapsulesBar.TryAddPastedImage(offer.Image))
        {
            _clipboardImageMonitor?.MarkHandled(offer.Fingerprint);
            ClearPendingClipboardImage();
            BottomBar.UpdateActionButtons();
        }
        else
        {
            ShowAttachmentLimitBanner();
        }

        FocusPromptInput();
    }

    private void DismissPendingClipboardImage()
    {
        if (_pendingClipboardOffer is { } offer)
        {
            _clipboardImageMonitor?.MarkHandled(offer.Fingerprint);
            ClearPendingClipboardImage();
        }

        FocusPromptInput();
    }

    /// <summary>A pasted clipboard image is never offered again, and closes any open suggestion bubble.</summary>
    private void OnClipboardImagePasted(ClipboardImage image)
    {
        var fingerprint = ClipboardImageTracker.ComputeFingerprint(image.PngBytes);
        _clipboardImageMonitor?.MarkHandled(fingerprint);
        ClearPendingClipboardImage();
    }

    private void SyncPendingClipboardImageWithSettings()
    {
        if (!_settings.ClipboardImageHintEnabled)
        {
            ClearPendingClipboardImage();
        }
    }

    private void SuspendClipboardImageBubbleForDrag()
    {
        _isDraggingWindow = true;
        ClipboardImagePopup.IsOpen = false;
    }

    private void ResumeClipboardImageBubbleAfterDrag()
    {
        _isDraggingWindow = false;
        SyncClipboardImageBubbleOpenState();
    }

    private CustomPopupPlacement[] PlaceClipboardImageBubble(
        System.Windows.Size popupSize,
        System.Windows.Size targetSize,
        System.Windows.Point offset)
    {
        var scale = LauncherCardBorder.ActualWidth > 0
            ? targetSize.Width / LauncherCardBorder.ActualWidth
            : 1d;
        var marginOffset = (ClipboardBubbleShadowMargin - ClipboardBubbleGap) * scale;
        var x = -ClipboardBubbleShadowMargin * scale;
        var aboveY = -popupSize.Height + marginOffset;
        var belowY = targetSize.Height - marginOffset;
        return
        [
            new CustomPopupPlacement(new System.Windows.Point(x, aboveY), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new System.Windows.Point(x, belowY), PopupPrimaryAxis.Horizontal),
        ];
    }

    private void OnClipboardImagePopupOpened(object? sender, EventArgs e) =>
        UpdateClipboardImageBubbleCaretDirection();

    private void RepositionClipboardImagePopup()
    {
        if (!ClipboardImagePopup.IsOpen)
        {
            return;
        }

        var offset = ClipboardImagePopup.HorizontalOffset;
        ClipboardImagePopup.HorizontalOffset = offset + 0.1;
        ClipboardImagePopup.HorizontalOffset = offset;
        UpdateClipboardImageBubbleCaretDirection();
    }

    private void UpdateClipboardImageBubbleCaretDirection()
    {
        if (!ClipboardImagePopup.IsOpen ||
            ClipboardImagePopup.Child is not FrameworkElement child ||
            PresentationSource.FromVisual(child) is null ||
            PresentationSource.FromVisual(LauncherCardBorder) is null)
        {
            return;
        }

        var popupTop = child.PointToScreen(new System.Windows.Point(0, 0)).Y;
        var cardTop = LauncherCardBorder.PointToScreen(new System.Windows.Point(0, 0)).Y;
        ClipboardImageBubbleContent.SetPlacedBelow(popupTop >= cardTop);
    }

    private sealed record PendingClipboardImageOffer(ClipboardImage Image, string Fingerprint);
}
