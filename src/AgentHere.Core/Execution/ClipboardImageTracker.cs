using System.Security.Cryptography;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

/// <summary>An image another app put on the clipboard, keyed by the clipboard sequence number that holds it.</summary>
public sealed record ClipboardImageRecord(uint Sequence, DateTimeOffset CopiedAt, string? Fingerprint = null, bool WasOffered = false);

public enum ClipboardImageOffer
{
    None,
    Pending,
    AutoAttach,
}

public static class ClipboardImageOfferPolicy
{
    /// <summary>Images copied longer ago than this are never offered.</summary>
    public static readonly TimeSpan FreshnessWindow = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Offers an image only when it was copied after the launcher last closed and within <see cref="FreshnessWindow"/>;
    /// images inside the auto attach window become regular capsules right away.
    /// </summary>
    public static ClipboardImageOffer Decide(
        DateTimeOffset copiedAt,
        DateTimeOffset? launcherLastHiddenAt,
        DateTimeOffset now,
        bool hintEnabled,
        int autoAttachSeconds)
    {
        if (!hintEnabled || (launcherLastHiddenAt is { } hiddenAt && copiedAt <= hiddenAt))
        {
            return ClipboardImageOffer.None;
        }

        var age = now - copiedAt;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        if (age > FreshnessWindow)
        {
            return ClipboardImageOffer.None;
        }

        var autoAttachWindow = ClipboardImageAutoAttachWindows.Normalize(autoAttachSeconds);
        return autoAttachWindow > 0 && age <= TimeSpan.FromSeconds(autoAttachWindow)
            ? ClipboardImageOffer.AutoAttach
            : ClipboardImageOffer.Pending;
    }

    /// <summary>
    /// Images copied while the launcher is open only show up when the user opted in,
    /// and never attach on their own so the draft does not change behind the user's back.
    /// </summary>
    public static ClipboardImageOffer DecideWhileOpen(bool hintEnabled, bool hintWhileOpen) =>
        hintEnabled && hintWhileOpen ? ClipboardImageOffer.Pending : ClipboardImageOffer.None;
}

/// <summary>
/// Follows clipboard change notifications to remember the latest image copied by another process,
/// and the images the user already attached, pasted, or dismissed.
/// </summary>
public sealed class ClipboardImageTracker
{
    public const int MaxHandledFingerprints = 32;

    private readonly HashSet<string> _handled = new(StringComparer.Ordinal);
    private readonly Queue<string> _handledOrder = new();
    private uint _lastProcessedSequence;

    public ClipboardImageRecord? Latest { get; private set; }

    /// <summary>Starts listening; whatever the clipboard holds now is not treated as newly copied.</summary>
    public void Start(uint currentSequence)
    {
        Latest = null;
        _lastProcessedSequence = currentSequence;
    }

    /// <returns>True when the change recorded a new image copied by another process.</returns>
    public bool OnClipboardChanged(uint sequence, bool hasImage, bool isOwnWrite, DateTimeOffset now)
    {
        if (sequence == _lastProcessedSequence)
        {
            return false;
        }

        _lastProcessedSequence = sequence;
        if (isOwnWrite)
        {
            // This app only writes an image back when it restores the clipboard after a selected-text capture,
            // and the restored content is the one that was there before, so it is still the latest image.
            if (hasImage && Latest is not null)
            {
                Latest = Latest with { Sequence = sequence };
            }

            return false;
        }

        if (!hasImage)
        {
            return false;
        }

        Latest = new ClipboardImageRecord(sequence, now);
        return true;
    }

    /// <summary>The latest recorded image, when the clipboard still holds it.</summary>
    public ClipboardImageRecord? GetCurrent(uint currentSequence) =>
        Latest is { } latest && latest.Sequence == currentSequence ? latest : null;

    /// <summary>
    /// Reading delay-rendered clipboard data can raise the sequence number without new content,
    /// so the record follows the image this app just read.
    /// </summary>
    public void OnOwnRead(uint sequenceBefore, uint sequenceAfter)
    {
        if (sequenceBefore == sequenceAfter || _lastProcessedSequence != sequenceBefore)
        {
            return;
        }

        _lastProcessedSequence = sequenceAfter;
        if (Latest is { } latest && latest.Sequence == sequenceBefore)
        {
            Latest = latest with { Sequence = sequenceAfter };
        }
    }

    public void RememberFingerprint(uint currentSequence, string fingerprint)
    {
        if (GetCurrent(currentSequence) is { } current)
        {
            Latest = current with { Fingerprint = fingerprint };
        }
    }

    /// <summary>Each copied image is offered at most once, even when the launcher shows again without closing.</summary>
    public void MarkOffered(uint currentSequence)
    {
        if (GetCurrent(currentSequence) is { } current)
        {
            Latest = current with { WasOffered = true };
        }
    }

    public bool IsHandled(string? fingerprint) =>
        !string.IsNullOrEmpty(fingerprint) && _handled.Contains(fingerprint);

    public void MarkHandled(string fingerprint)
    {
        if (string.IsNullOrEmpty(fingerprint) || !_handled.Add(fingerprint))
        {
            return;
        }

        _handledOrder.Enqueue(fingerprint);
        while (_handledOrder.Count > MaxHandledFingerprints)
        {
            _handled.Remove(_handledOrder.Dequeue());
        }
    }

    public static string ComputeFingerprint(ReadOnlySpan<byte> pngBytes) =>
        Convert.ToHexString(SHA256.HashData(pngBytes));
}
