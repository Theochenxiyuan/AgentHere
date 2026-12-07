using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ClipboardImageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Decide_OffersAFreshImageAsPendingByDefault()
    {
        Assert.Equal(
            ClipboardImageOffer.Pending,
            ClipboardImageOfferPolicy.Decide(Now.AddSeconds(-20), Now.AddMinutes(-1), Now, hintEnabled: true, autoAttachSeconds: 0));
    }

    [Fact]
    public void Decide_OffersNothingWhenTheHintIsOff()
    {
        Assert.Equal(
            ClipboardImageOffer.None,
            ClipboardImageOfferPolicy.Decide(Now.AddSeconds(-5), null, Now, hintEnabled: false, autoAttachSeconds: 60));
    }

    [Fact]
    public void Decide_RequiresTheImageToBeCopiedAfterTheLauncherLastClosed()
    {
        var copiedAt = Now.AddSeconds(-30);
        Assert.Equal(ClipboardImageOffer.None, ClipboardImageOfferPolicy.Decide(copiedAt, copiedAt.AddSeconds(1), Now, true, 0));
        Assert.Equal(ClipboardImageOffer.None, ClipboardImageOfferPolicy.Decide(copiedAt, copiedAt, Now, true, 0));
        Assert.Equal(ClipboardImageOffer.Pending, ClipboardImageOfferPolicy.Decide(copiedAt, copiedAt.AddSeconds(-1), Now, true, 0));
    }

    [Fact]
    public void Decide_TreatsALauncherThatNeverClosedAsClosedBeforeTheCopy()
    {
        Assert.Equal(ClipboardImageOffer.Pending, ClipboardImageOfferPolicy.Decide(Now.AddMinutes(-2), null, Now, true, 0));
    }

    [Fact]
    public void Decide_IgnoresImagesOlderThanTheFreshnessWindow()
    {
        var window = ClipboardImageOfferPolicy.FreshnessWindow;
        Assert.Equal(ClipboardImageOffer.Pending, ClipboardImageOfferPolicy.Decide(Now - window, null, Now, true, 0));
        Assert.Equal(ClipboardImageOffer.None, ClipboardImageOfferPolicy.Decide(Now - window - TimeSpan.FromSeconds(1), null, Now, true, 0));
    }

    [Theory]
    [InlineData(15, 15, ClipboardImageOffer.AutoAttach)]
    [InlineData(15, 16, ClipboardImageOffer.Pending)]
    [InlineData(30, 29, ClipboardImageOffer.AutoAttach)]
    [InlineData(60, 61, ClipboardImageOffer.Pending)]
    [InlineData(0, 1, ClipboardImageOffer.Pending)]
    [InlineData(20, 1, ClipboardImageOffer.Pending)]
    public void Decide_AutoAttachesInsideTheChosenWindow(int autoAttachSeconds, int ageSeconds, ClipboardImageOffer expected)
    {
        Assert.Equal(
            expected,
            ClipboardImageOfferPolicy.Decide(Now.AddSeconds(-ageSeconds), Now.AddMinutes(-10), Now, true, autoAttachSeconds));
    }

    [Fact]
    public void Decide_TreatsACopyTimeInTheFutureAsJustCopied()
    {
        Assert.Equal(ClipboardImageOffer.AutoAttach, ClipboardImageOfferPolicy.Decide(Now.AddSeconds(5), null, Now, true, 15));
    }

    [Theory]
    [InlineData(true, true, ClipboardImageOffer.Pending)]
    [InlineData(true, false, ClipboardImageOffer.None)]
    [InlineData(false, true, ClipboardImageOffer.None)]
    public void DecideWhileOpen_NeverAutoAttaches(bool hintEnabled, bool hintWhileOpen, ClipboardImageOffer expected) =>
        Assert.Equal(expected, ClipboardImageOfferPolicy.DecideWhileOpen(hintEnabled, hintWhileOpen));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 15)]
    [InlineData(30, 30)]
    [InlineData(60, 60)]
    [InlineData(45, 0)]
    [InlineData(-15, 0)]
    public void AutoAttachWindows_NormalizeToKnownOptions(int value, int expected) =>
        Assert.Equal(expected, ClipboardImageAutoAttachWindows.Normalize(value));

    [Fact]
    public void Tracker_RecordsImagesCopiedByOtherApps()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(10);

        Assert.True(tracker.OnClipboardChanged(11, hasImage: true, isOwnWrite: false, Now));
        var current = Assert.IsType<ClipboardImageRecord>(tracker.GetCurrent(11));
        Assert.Equal(11u, current.Sequence);
        Assert.Equal(Now, current.CopiedAt);
    }

    [Fact]
    public void Tracker_IgnoresWhatTheClipboardHeldWhenItStarted()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(10);

        Assert.False(tracker.OnClipboardChanged(10, hasImage: true, isOwnWrite: false, Now));
        Assert.Null(tracker.Latest);
    }

    [Fact]
    public void Tracker_ProcessesEachSequenceOnce()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);

        Assert.True(tracker.OnClipboardChanged(2, true, false, Now));
        Assert.False(tracker.OnClipboardChanged(2, true, false, Now.AddSeconds(30)));
        Assert.Equal(Now, tracker.Latest!.CopiedAt);
    }

    [Fact]
    public void Tracker_StopsOfferingAnImageOnceOtherContentReplacesIt()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        Assert.False(tracker.OnClipboardChanged(3, hasImage: false, isOwnWrite: false, Now.AddSeconds(1)));
        Assert.Null(tracker.GetCurrent(3));
    }

    [Fact]
    public void Tracker_KeepsTheRecordWhenThisAppRestoresTheImage()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        // A selected-text capture copies text in the foreground app, then puts the previous image back.
        tracker.OnClipboardChanged(3, hasImage: false, isOwnWrite: false, Now.AddSeconds(5));
        Assert.False(tracker.OnClipboardChanged(4, hasImage: true, isOwnWrite: true, Now.AddSeconds(5)));

        var current = Assert.IsType<ClipboardImageRecord>(tracker.GetCurrent(4));
        Assert.Equal(Now, current.CopiedAt);
    }

    [Fact]
    public void Tracker_DoesNotTreatOwnWritesAsNewImages()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);

        Assert.False(tracker.OnClipboardChanged(2, hasImage: true, isOwnWrite: true, Now));
        Assert.Null(tracker.Latest);

        tracker.OnClipboardChanged(3, true, false, Now);
        Assert.False(tracker.OnClipboardChanged(4, hasImage: false, isOwnWrite: true, Now));
        Assert.Null(tracker.GetCurrent(4));
    }

    [Fact]
    public void Tracker_FollowsSequenceBumpsCausedByItsOwnRead()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        tracker.OnOwnRead(2, 3);
        Assert.False(tracker.OnClipboardChanged(3, true, false, Now.AddSeconds(10)));
        var current = Assert.IsType<ClipboardImageRecord>(tracker.GetCurrent(3));
        Assert.Equal(Now, current.CopiedAt);
    }

    [Fact]
    public void Tracker_LeavesUnprocessedChangesAloneOnRead()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        tracker.OnOwnRead(5, 6);
        Assert.True(tracker.OnClipboardChanged(6, true, false, Now.AddSeconds(10)));
        Assert.Equal(6u, tracker.Latest!.Sequence);
    }

    [Fact]
    public void Tracker_RemembersTheFingerprintOfTheCurrentImageOnly()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        tracker.RememberFingerprint(3, "stale");
        Assert.Null(tracker.Latest!.Fingerprint);

        tracker.RememberFingerprint(2, "abc");
        Assert.Equal("abc", tracker.GetCurrent(2)!.Fingerprint);
    }

    [Fact]
    public void Tracker_RemembersThatAnImageWasOffered()
    {
        var tracker = new ClipboardImageTracker();
        tracker.Start(1);
        tracker.OnClipboardChanged(2, true, false, Now);

        tracker.MarkOffered(3);
        Assert.False(tracker.Latest!.WasOffered);

        tracker.MarkOffered(2);
        Assert.True(tracker.GetCurrent(2)!.WasOffered);

        // Restoring the image after a selected-text capture keeps it offered.
        tracker.OnClipboardChanged(3, hasImage: true, isOwnWrite: true, Now.AddSeconds(5));
        Assert.True(tracker.GetCurrent(3)!.WasOffered);

        tracker.OnClipboardChanged(4, true, false, Now.AddSeconds(10));
        Assert.False(tracker.GetCurrent(4)!.WasOffered);
    }

    [Fact]
    public void Tracker_ForgetsTheOldestHandledImagesPastTheLimit()
    {
        var tracker = new ClipboardImageTracker();
        for (var i = 0; i <= ClipboardImageTracker.MaxHandledFingerprints; i++)
        {
            tracker.MarkHandled($"fp-{i}");
        }

        tracker.MarkHandled("fp-1");
        Assert.False(tracker.IsHandled("fp-0"));
        Assert.True(tracker.IsHandled("fp-1"));
        Assert.True(tracker.IsHandled($"fp-{ClipboardImageTracker.MaxHandledFingerprints}"));
        Assert.False(tracker.IsHandled(null));
        Assert.False(tracker.IsHandled(string.Empty));
    }

    [Fact]
    public void Fingerprint_DependsOnlyOnTheImageBytes()
    {
        var first = ClipboardImageTracker.ComputeFingerprint([1, 2, 3]);
        Assert.Equal(first, ClipboardImageTracker.ComputeFingerprint([1, 2, 3]));
        Assert.NotEqual(first, ClipboardImageTracker.ComputeFingerprint([1, 2, 4]));
    }

    [Fact]
    public void Settings_ClipboardImageOptions_DefaultAndNormalize()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, LauncherConfigStore.SettingsFileName), "{}");
        var store = new LauncherConfigStore(_root);

        var snapshot = store.Load();
        Assert.True(snapshot.Settings.ClipboardImageHintEnabled);
        Assert.Equal(ClipboardImageAutoAttachWindows.Never, snapshot.Settings.ClipboardImageAutoAttachSeconds);
        Assert.False(snapshot.Settings.ClipboardImageHintWhileOpen);
        var defaults = DefaultConfigFactory.CreateDefaultSettings();
        Assert.True(defaults.ClipboardImageHintEnabled);
        Assert.False(defaults.ClipboardImageHintWhileOpen);

        store.SaveSettings(snapshot.Settings with
        {
            ClipboardImageHintEnabled = false,
            ClipboardImageAutoAttachSeconds = 30,
            ClipboardImageHintWhileOpen = true,
        });
        var saved = new LauncherConfigStore(_root).Load().Settings;
        Assert.False(saved.ClipboardImageHintEnabled);
        Assert.Equal(30, saved.ClipboardImageAutoAttachSeconds);
        Assert.True(saved.ClipboardImageHintWhileOpen);

        File.WriteAllText(Path.Combine(_root, LauncherConfigStore.SettingsFileName), """{ "clipboardImageAutoAttachSeconds": 45 }""");
        Assert.Equal(ClipboardImageAutoAttachWindows.Never, new LauncherConfigStore(_root).Load().Settings.ClipboardImageAutoAttachSeconds);
    }
}
