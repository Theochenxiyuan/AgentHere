using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PromptHistoryTests
{
    private static readonly DateTimeOffset BaseTime = new(2025, 6, 1, 12, 0, 0, TimeSpan.FromHours(8));

    private static PromptHistoryEntry Launch(
        string prompt,
        string cwd = @"D:\repo",
        string target = "codex",
        PromptLaunchResult result = PromptLaunchResult.Succeeded,
        string? error = null,
        IReadOnlyList<string>? paths = null) =>
        PromptHistoryEntry.FromLaunch(
            new InvocationPayload(cwd, paths ?? [], prompt, target),
            target.ToUpperInvariant(),
            isUnboundWorkspace: false,
            result,
            error);

    [Fact]
    public void Record_NewPrompt_InsertsAtTopWithFreshId()
    {
        var entries = PromptHistoryOperations.Record([], Launch("  fix the build  "), BaseTime, out var recorded);

        var entry = Assert.Single(entries);
        Assert.Same(recorded, entry);
        Assert.Equal("fix the build", entry.Prompt);
        Assert.False(string.IsNullOrEmpty(entry.Id));
        Assert.Equal(BaseTime, entry.LaunchedAt);
        Assert.Equal("CODEX", entry.TargetDisplayName);
    }

    [Fact]
    public void Record_SamePrompt_CreatesSeparateEntriesWithFreshIds()
    {
        var first = PromptHistoryOperations.Record([], Launch("review", cwd: @"D:\a", target: "pi"), BaseTime, out var original);
        var second = PromptHistoryOperations.Record(first, Launch("other"), BaseTime.AddMinutes(1), out _);
        var third = PromptHistoryOperations.Record(
            second,
            Launch("\n review \t", cwd: @"D:\b", target: "claude", result: PromptLaunchResult.Failed, error: "boom"),
            BaseTime.AddMinutes(2),
            out var recorded);

        Assert.Equal(3, third.Count);
        Assert.Same(recorded, third[0]);
        Assert.NotEqual(original!.Id, recorded!.Id);
        Assert.Equal(BaseTime.AddMinutes(2), recorded.LaunchedAt);
        Assert.Equal(@"D:\b", recorded.WorkingDirectory);
        Assert.Equal("claude", recorded.TargetId);
        Assert.True(recorded.LastLaunchFailed);
        Assert.Equal("boom", recorded.LastError);
        Assert.Equal("other", third[1].Prompt);
        Assert.Same(original, third[2]);
        Assert.Equal(@"D:\a", third[2].WorkingDirectory);
        Assert.Equal("pi", third[2].TargetId);
        Assert.False(third[2].LastLaunchFailed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    public void Record_EmptyPrompt_IsSkipped(string prompt)
    {
        var entries = PromptHistoryOperations.Record([], Launch(prompt), BaseTime, out var recorded);

        Assert.Empty(entries);
        Assert.Null(recorded);
    }

    [Fact]
    public void Record_TrimsOldestBeyondLimit()
    {
        IReadOnlyList<PromptHistoryEntry> entries = [];
        for (var i = 0; i < PromptHistoryOperations.MaxEntries + 5; i++)
        {
            entries = PromptHistoryOperations.Record(entries, Launch($"prompt {i}"), BaseTime.AddMinutes(i), out _);
        }

        Assert.Equal(PromptHistoryOperations.MaxEntries, entries.Count);
        Assert.Equal($"prompt {PromptHistoryOperations.MaxEntries + 4}", entries[0].Prompt);
        Assert.Equal("prompt 5", entries[^1].Prompt);
    }

    [Fact]
    public void RemoveAndRestore_PutsEntryBackInTimeOrder()
    {
        var entries = PromptHistoryOperations.Record([], Launch("a"), BaseTime, out _);
        entries = PromptHistoryOperations.Record(entries, Launch("b"), BaseTime.AddMinutes(1), out var b);
        entries = PromptHistoryOperations.Record(entries, Launch("c"), BaseTime.AddMinutes(2), out _);

        var removedList = PromptHistoryOperations.Remove(entries, b!.Id, out var removed);
        Assert.Equal(["c", "a"], removedList.Select(e => e.Prompt));

        var restored = PromptHistoryOperations.Restore(removedList, removed!);
        Assert.Equal(["c", "b", "a"], restored.Select(e => e.Prompt));
    }

    [Fact]
    public void Restore_AllowsSamePromptWhenIdIsDistinctAndSkipsDuplicateId()
    {
        var entries = PromptHistoryOperations.Record([], Launch("a"), BaseTime, out var a);
        entries = PromptHistoryOperations.Remove(entries, a!.Id, out var removed);
        entries = PromptHistoryOperations.Record(entries, Launch("a"), BaseTime.AddMinutes(1), out var again);

        var restored = PromptHistoryOperations.Restore(entries, removed!);
        Assert.Equal([again!.Id, removed!.Id], restored.Select(e => e.Id));

        var duplicateRestore = PromptHistoryOperations.Restore(restored, removed);
        Assert.Same(restored, duplicateRestore);
    }

    [Fact]
    public void Remove_UnknownId_ReturnsSameList()
    {
        var entries = PromptHistoryOperations.Record([], Launch("a"), BaseTime, out _);

        Assert.Same(entries, PromptHistoryOperations.Remove(entries, "missing", out var removed));
        Assert.Null(removed);
    }

    [Fact]
    public void Normalize_DropsEmptyAndUndatedPreservesDuplicatePromptsFillsIdsAndSorts()
    {
        PromptHistoryEntry?[] raw =
        [
            null,
            new PromptHistoryEntry { Id = "1", Prompt = "  ", LaunchedAt = BaseTime },
            new PromptHistoryEntry { Id = "undated", Prompt = "no timestamp" },
            new PromptHistoryEntry { Id = "2", Prompt = "older", LaunchedAt = BaseTime },
            new PromptHistoryEntry { Id = "3", Prompt = " dup ", LaunchedAt = BaseTime.AddMinutes(1) },
            new PromptHistoryEntry { Id = "4", Prompt = "dup", LaunchedAt = BaseTime.AddMinutes(5), LastError = "stale" },
            new PromptHistoryEntry { Id = "2", Prompt = "same id", LaunchedAt = BaseTime.AddMinutes(3) },
            new PromptHistoryEntry { Prompt = "no id", LaunchedAt = BaseTime.AddMinutes(2) },
        ];

        var entries = PromptHistoryOperations.Normalize(raw);

        Assert.Equal(["dup", "same id", "no id", "dup", "older"], entries.Select(e => e.Prompt));
        Assert.Equal("4", entries[0].Id);
        Assert.Null(entries[0].LastError);
        Assert.Equal("3", entries[3].Id);
        Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct().Count());
        Assert.All(entries, e => Assert.False(string.IsNullOrEmpty(e.Id)));
        Assert.Equal(BaseTime.AddMinutes(2), entries[2].LaunchedAt);
    }

    [Fact]
    public void Filter_BySearchAndTarget()
    {
        IReadOnlyList<PromptHistoryEntry> entries = [];
        entries = PromptHistoryOperations.Record(entries, Launch("Fix login bug", cwd: @"D:\web\", target: "codex"), BaseTime, out _);
        entries = PromptHistoryOperations.Record(entries, Launch("write tests", cwd: @"D:\api", target: "pi"), BaseTime.AddMinutes(1), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("refactor login", cwd: @"D:\api", target: "codex"), BaseTime.AddMinutes(2), out _);
        entries = PromptHistoryOperations.Record(
            entries,
            PromptHistoryEntry.FromLaunch(new InvocationPayload(@"C:\Temp\x", [], "scratch login", "codex"), null, true, PromptLaunchResult.Succeeded, null),
            BaseTime.AddMinutes(3),
            out _);

        Assert.Equal(["scratch login", "refactor login", "Fix login bug"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("LOGIN")).Select(e => e.Prompt));
        Assert.Equal(["refactor login", "write tests"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("api")).Select(e => e.Prompt));
        Assert.Equal(["Fix login bug"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter(@"d:\web")).Select(e => e.Prompt));
        Assert.Equal(["scratch login", "refactor login", "Fix login bug"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("login", "CODEX")).Select(e => e.Prompt));
        Assert.Equal(["refactor login"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("login api", "codex")).Select(e => e.Prompt));
        Assert.Equal(["write tests"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter(TargetId: "pi")).Select(e => e.Prompt));
        Assert.Empty(PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("temp")));
    }

    [Fact]
    public void DirectoryOptions_OrderByRecencyAndDisambiguateNames()
    {
        IReadOnlyList<PromptHistoryEntry> entries = [];
        entries = PromptHistoryOperations.Record(entries, Launch("one", cwd: @"D:\work\web\"), BaseTime, out _);
        entries = PromptHistoryOperations.Record(entries, Launch("two", cwd: @"E:\play\web"), BaseTime.AddMinutes(1), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("three", cwd: @"D:\api"), BaseTime.AddMinutes(2), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("four", cwd: @"D:\work\web"), BaseTime.AddMinutes(3), out _);
        entries = PromptHistoryOperations.Record(
            entries,
            PromptHistoryEntry.FromLaunch(new InvocationPayload(@"C:\Users\me", [], "five", "codex"), null, true, PromptLaunchResult.Succeeded, null),
            BaseTime.AddMinutes(4),
            out _);
        entries = PromptHistoryOperations.Record(entries, Launch("six", cwd: @"D:\x\b\site"), BaseTime.AddMinutes(5), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("seven", cwd: @"D:\y\b\site"), BaseTime.AddMinutes(6), out _);

        var options = PromptHistoryDirectories.GetOptions(entries);

        Assert.Equal(
            [@"D:\y\b\site", @"D:\x\b\site", @"D:\work\web", @"D:\api", @"E:\play\web", PromptHistoryDirectories.UnboundKey],
            options.Select(o => o.Key));
        Assert.Equal(
            [@"D:\y\b\site", @"D:\x\b\site", @"work\web", "api", @"play\web", string.Empty],
            options.Select(o => o.Label));
        Assert.True(options[^1].IsUnbound);
        Assert.All(options.Take(options.Count - 1), o => Assert.False(o.IsUnbound));

        Assert.Equal(["four", "one"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter(DirectoryKey: @"d:\WORK\web\")).Select(e => e.Prompt));
        Assert.Equal(["five"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter(DirectoryKey: PromptHistoryDirectories.UnboundKey)).Select(e => e.Prompt));
        Assert.Equal(["four"],
            PromptHistoryOperations.Filter(entries, new PromptHistoryFilter("four", DirectoryKey: @"D:\work\web")).Select(e => e.Prompt));
        Assert.Empty(PromptHistoryOperations.Filter(entries, new PromptHistoryFilter(DirectoryKey: @"D:\missing")));
    }

    [Fact]
    public void DirectoryOptions_SameLeafOnDifferentDrives_UseFullPath()
    {
        IReadOnlyList<PromptHistoryEntry> entries = [];
        entries = PromptHistoryOperations.Record(entries, Launch("a", cwd: @"D:\web"), BaseTime, out _);
        entries = PromptHistoryOperations.Record(entries, Launch("b", cwd: @"E:\web"), BaseTime.AddMinutes(1), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("c", cwd: @"E:\"), BaseTime.AddMinutes(2), out _);

        Assert.Equal([@"E:\", @"E:\web", @"D:\web"], PromptHistoryDirectories.GetOptions(entries).Select(o => o.Label));
    }

    [Theory]
    [InlineData(null, PromptHistoryRetentionModes.Forever, true)]
    [InlineData("", PromptHistoryRetentionModes.Forever, true)]
    [InlineData("unknown", PromptHistoryRetentionModes.Forever, true)]
    [InlineData("off", PromptHistoryRetentionModes.Off, false)]
    [InlineData("OFF", PromptHistoryRetentionModes.Off, false)]
    [InlineData("24h", PromptHistoryRetentionModes.Hours24, true)]
    [InlineData("7d", PromptHistoryRetentionModes.Days7, true)]
    [InlineData("30d", PromptHistoryRetentionModes.Days30, true)]
    [InlineData("forever", PromptHistoryRetentionModes.Forever, true)]
    public void RetentionModes_NormalizeAndEnabled(string? raw, string expected, bool expectedEnabled)
    {
        Assert.Equal(expected, PromptHistoryRetentionModes.Normalize(raw));
        Assert.Equal(expectedEnabled, PromptHistoryRetentionModes.IsEnabled(raw));
    }

    [Fact]
    public void PruneExpired_DropsEntriesOlderThanRetentionWindow()
    {
        IReadOnlyList<PromptHistoryEntry> entries = [];
        entries = PromptHistoryOperations.Record(entries, Launch("old 40d"), BaseTime.AddDays(-40), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("old 10d"), BaseTime.AddDays(-10), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("old 2d"), BaseTime.AddDays(-2), out _);
        entries = PromptHistoryOperations.Record(entries, Launch("recent 1h"), BaseTime.AddHours(-1), out _);

        Assert.Same(entries, PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Forever, BaseTime));
        Assert.Same(entries, PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Off, BaseTime));

        Assert.Equal(["recent 1h"],
            PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Hours24, BaseTime).Select(e => e.Prompt));
        Assert.Equal(["recent 1h", "old 2d"],
            PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Days7, BaseTime).Select(e => e.Prompt));
        Assert.Equal(["recent 1h", "old 2d", "old 10d"],
            PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Days30, BaseTime).Select(e => e.Prompt));

        var allFresh = PromptHistoryOperations.PruneExpired(entries, PromptHistoryRetentionModes.Days30, BaseTime.AddDays(-20));
        Assert.Same(entries, allFresh);
    }

    [Fact]
    public void LegacyPromptHistoryEnabled_SeedsRetentionOnLoadAndDropsLegacyKeyOnSave()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "settings.json"), """{"promptHistoryEnabled": false}""");
            var store = new LauncherConfigStore(directory);
            var snapshot = store.Load();

            Assert.Equal(PromptHistoryRetentionModes.Off, snapshot.Settings.PromptHistoryRetention);
            Assert.False(snapshot.Settings.IsPromptHistoryEnabled);
            Assert.Null(snapshot.Settings.PromptHistoryEnabled);

            store.SaveSettings(snapshot.Settings with { PromptHistoryRetention = PromptHistoryRetentionModes.Days7 });
            var savedJson = File.ReadAllText(Path.Combine(directory, "settings.json"));
            Assert.Contains("\"promptHistoryRetention\": \"7d\"", savedJson, StringComparison.Ordinal);
            Assert.DoesNotContain("promptHistoryEnabled", savedJson, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("first line\nsecond", "first line")]
    [InlineData("\r\n   \r\n  hello  \r\nworld", "hello")]
    [InlineData("", "")]
    public void GetFirstLine_SkipsBlankLines(string prompt, string expected)
    {
        Assert.Equal(expected, PromptHistoryOperations.GetFirstLine(prompt));
    }

    [Theory]
    [InlineData(0, RelativeTimeUnit.JustNow, 0)]
    [InlineData(5, RelativeTimeUnit.Minutes, 5)]
    [InlineData(150, RelativeTimeUnit.Hours, 2)]
    public void GetRelativeTime_SameDay(int minutesAgo, RelativeTimeUnit unit, int value)
    {
        var bucket = PromptHistoryOperations.GetRelativeTime(BaseTime.AddMinutes(-minutesAgo), BaseTime);

        Assert.Equal(new RelativeTimeBucket(unit, value), bucket);
    }

    [Fact]
    public void GetRelativeTime_UsesCalendarDays()
    {
        var now = BaseTime;
        Assert.Equal(RelativeTimeUnit.Yesterday, PromptHistoryOperations.GetRelativeTime(now.AddHours(-13), now).Unit);
        Assert.Equal(new RelativeTimeBucket(RelativeTimeUnit.Days, 3), PromptHistoryOperations.GetRelativeTime(now.AddDays(-3), now));
        Assert.Equal(RelativeTimeUnit.Date, PromptHistoryOperations.GetRelativeTime(now.AddDays(-8), now).Unit);
    }

    [Theory]
    [InlineData(PromptLaunchResult.Succeeded)]
    [InlineData(PromptLaunchResult.DeliveryUnconfirmed)]
    [InlineData(PromptLaunchResult.SentButNotOpened)]
    [InlineData(PromptLaunchResult.PrefillOnly)]
    public void File_SaveThenLoad_RoundTrips(PromptLaunchResult result)
    {
        var path = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"), PromptHistoryFile.FileName);
        try
        {
            var file = new PromptHistoryFile(path);
            var entries = PromptHistoryOperations.Record([], Launch("多行\n提示", paths: [@"D:\repo\a.cs"], result: PromptLaunchResult.Failed, error: "not found"), BaseTime, out _);
            entries = PromptHistoryOperations.Record(entries, Launch("second", result: result), BaseTime.AddMinutes(1), out _);

            file.Save(entries);
            var loaded = file.Load();

            Assert.Null(loaded.Error);
            Assert.Equal(entries.Select(e => e.Prompt), loaded.Entries.Select(e => e.Prompt));
            Assert.Equal(result, loaded.Entries[0].LastResult);
            Assert.False(loaded.Entries[0].LastLaunchFailed);
            var failed = loaded.Entries[1];
            Assert.Equal(entries[1].Id, failed.Id);
            Assert.True(failed.LastLaunchFailed);
            Assert.Equal("not found", failed.LastError);
            Assert.Equal([@"D:\repo\a.cs"], failed.SelectedPaths);
            Assert.Equal(BaseTime, failed.LaunchedAt);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void File_MissingOrCorrupt_LoadsEmpty()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, PromptHistoryFile.FileName);
            var missing = new PromptHistoryFile(path).Load();
            Assert.Empty(missing.Entries);
            Assert.Null(missing.Error);

            File.WriteAllText(path, "{ not json");
            var corrupt = new PromptHistoryFile(path).Load();
            Assert.Empty(corrupt.Entries);
            Assert.NotNull(corrupt.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Navigator_MovesThroughHistoryAndRestoresDraft()
    {
        var navigator = new PromptHistoryNavigator();
        string[] prompts = ["newest", "middle", "oldest"];

        Assert.Null(navigator.MoveNewer());
        Assert.Equal("newest", navigator.MoveOlder("draft", prompts));
        Assert.True(navigator.IsBrowsing);
        Assert.Equal("middle", navigator.MoveOlder("ignored", prompts));
        Assert.Equal("oldest", navigator.MoveOlder("ignored", prompts));
        Assert.Null(navigator.MoveOlder("ignored", prompts));
        Assert.Equal("middle", navigator.MoveNewer());
        Assert.Equal("newest", navigator.MoveNewer());
        Assert.Equal("draft", navigator.MoveNewer());
        Assert.False(navigator.IsBrowsing);
        Assert.Null(navigator.MoveNewer());
    }

    [Fact]
    public void Navigator_EmptyHistory_DoesNothing()
    {
        var navigator = new PromptHistoryNavigator();

        Assert.Null(navigator.MoveOlder("draft", ["", "  "]));
        Assert.False(navigator.IsBrowsing);
    }

    [Fact]
    public void Navigator_ResetDropsSnapshot()
    {
        var navigator = new PromptHistoryNavigator();
        navigator.MoveOlder("draft", ["a", "b"]);
        navigator.Reset();

        Assert.False(navigator.IsBrowsing);
        Assert.Equal("c", navigator.MoveOlder("new draft", ["c"]));
        Assert.Equal("new draft", navigator.MoveNewer());
    }

    [Fact]
    public void Navigator_SkipsDuplicatePrompts()
    {
        var navigator = new PromptHistoryNavigator();
        string[] prompts = ["same", "same", "older", "same"];

        Assert.Equal("same", navigator.MoveOlder("draft", prompts));
        Assert.Equal("older", navigator.MoveOlder("ignored", prompts));
        Assert.Null(navigator.MoveOlder("ignored", prompts));
        Assert.Equal("same", navigator.MoveNewer());
        Assert.Equal("draft", navigator.MoveNewer());
    }

    private static readonly TargetProfile Codex = new()
    {
        Id = "codex",
        DisplayName = "Codex",
        Executable = "codex",
        ModelFlag = "--model",
        Models = [new ModelOption { Id = "gpt-5" }],
    };

    private static readonly TargetProfile ClipboardTarget = new()
    {
        Id = "clip",
        DisplayName = "Clip",
        Executable = "clip",
        PromptMode = "clipboard",
    };

    [Fact]
    public void Replay_AllAvailable_BuildsPayload()
    {
        var entry = Launch("go", paths: [@"D:\repo\a.cs"]) with { ModelId = "GPT-5", Mode = LaunchMode.SendTask };

        var plan = PromptHistoryReplay.Plan(entry, [Codex], _ => true, _ => true);

        Assert.True(plan.CanLaunch);
        Assert.Equal("codex", plan.Payload!.TargetId);
        Assert.Equal("gpt-5", plan.Payload.ModelId);
        Assert.Equal(@"D:\repo", plan.Payload.Cwd);
        Assert.Equal([@"D:\repo\a.cs"], plan.Payload.SelectedPaths);
        Assert.Equal("go", plan.Payload.Prompt);
    }

    [Fact]
    public void Replay_UnknownModel_IsDropped()
    {
        var entry = Launch("go") with { ModelId = "retired" };

        var plan = PromptHistoryReplay.Plan(entry, [Codex], _ => true, _ => true);

        Assert.True(plan.CanLaunch);
        Assert.Null(plan.Payload!.ModelId);
    }

    [Fact]
    public void Replay_NoAutoSendTarget_FallsBackToOpenAgent()
    {
        var entry = Launch("go", target: "clip");

        var plan = PromptHistoryReplay.Plan(entry, [ClipboardTarget], _ => true, _ => true);

        Assert.Equal(LaunchMode.OpenAgent, plan.Payload!.Mode);
    }

    [Fact]
    public void Replay_ReportsBlockers()
    {
        var missingTarget = PromptHistoryReplay.Plan(Launch("go", target: "gone"), [Codex], _ => true, _ => true);
        var missingDirectory = PromptHistoryReplay.Plan(Launch("go"), [Codex], _ => false, _ => true);
        var missingFiles = PromptHistoryReplay.Plan(
            Launch("go", paths: [@"D:\repo\a.cs", @"D:\repo\b.cs"]),
            [Codex],
            _ => true,
            p => p.EndsWith("a.cs", StringComparison.Ordinal));

        Assert.Equal(PromptReplayBlocker.TargetUnavailable, missingTarget.Blocker);
        Assert.False(missingTarget.CanLaunch);
        Assert.Equal(PromptReplayBlocker.DirectoryMissing, missingDirectory.Blocker);
        Assert.Same(Codex, missingDirectory.Target);
        Assert.Equal(PromptReplayBlocker.FilesMissing, missingFiles.Blocker);
        Assert.Equal([@"D:\repo\b.cs"], missingFiles.MissingPaths);
    }
}
