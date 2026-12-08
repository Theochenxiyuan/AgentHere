using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PastedTextTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 23, 1, 123, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));

    public PastedTextTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Workspace => Path.Combine(_root, "repo");

    private string TempDir => Path.Combine(_root, "temp-texts");

    private static string Lines(int count, string newline = "\n") =>
        string.Join(newline, Enumerable.Range(1, count).Select(i => $"line {i}"));

    [Theory]
    [InlineData(10, false)]
    [InlineData(11, true)]
    public void ShouldCollapse_UsesLineThreshold(int lineCount, bool expected)
    {
        Assert.Equal(expected, PastedTextPolicy.ShouldCollapse(Lines(lineCount)));
        Assert.Equal(expected, PastedTextPolicy.ShouldCollapse(Lines(lineCount, "\r\n")));
    }

    [Theory]
    [InlineData(800, false)]
    [InlineData(801, true)]
    public void ShouldCollapse_UsesLengthThreshold(int length, bool expected)
    {
        Assert.Equal(expected, PastedTextPolicy.ShouldCollapse(new string('x', length)));
    }

    [Fact]
    public void ShouldCollapse_IgnoresTrailingLineBreaksAndBlankText()
    {
        Assert.False(PastedTextPolicy.ShouldCollapse(Lines(10) + "\r\n\r\n"));
        Assert.False(PastedTextPolicy.ShouldCollapse(null));
        Assert.False(PastedTextPolicy.ShouldCollapse(new string('\n', 40)));
        Assert.Equal(10, PastedTextPolicy.CountLines(Lines(10, "\r\n") + "\r\n"));
        Assert.Equal(1, PastedTextPolicy.CountLines("single"));
    }

    [Fact]
    public void ShouldCollapse_CountsCrLfAsOneCharacter()
    {
        // 6 lines of 132 chars joined by CRLF are 802 raw characters but 797 once normalized.
        var text = string.Join("\r\n", Enumerable.Repeat(new string('x', 132), 6));
        Assert.Equal(802, text.Length);
        Assert.Equal(797, PastedTextPolicy.Normalize(text).Length);
        Assert.False(PastedTextPolicy.ShouldCollapse(text));
    }

    [Theory]
    [InlineData(PastedTextPolicy.MaxInlineLength, false)]
    [InlineData(PastedTextPolicy.MaxInlineLength + 1, true)]
    public void RequiresFile_AboveInlineLimit(int length, bool expected)
    {
        Assert.Equal(expected, PastedTextPolicy.RequiresFile(new string('x', length)));
    }

    [Fact]
    public void Save_PrefersWorkspace_WritesUtf8TextIntoSelfIgnoringFolder()
    {
        Directory.CreateDirectory(Workspace);
        const string text = "第一行\n```\nsecond line";

        var path = PastedTextStore.Save(new PastedTextSaveRequest(text, 4, Workspace, PreferWorkspace: true, TempDir, Now));

        Assert.Equal(Path.Combine(Workspace, ".agenthere", "texts"), Path.GetDirectoryName(path));
        Assert.StartsWith("paste-text-4-", Path.GetFileName(path));
        Assert.EndsWith(".txt", path);
        Assert.True(PastedTextStore.TryParseSequence(path, out var parsed));
        Assert.Equal(4, parsed);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
        Assert.Equal("*\n", File.ReadAllText(Path.Combine(Workspace, ".agenthere", ".gitignore")));
        Assert.True(new DirectoryInfo(Path.Combine(Workspace, ".agenthere")).Attributes.HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public void Save_WithoutWorkspace_UsesTempDirectory()
    {
        var path = PastedTextStore.Save(new PastedTextSaveRequest("hello", 1, null, PreferWorkspace: true, TempDir, Now));

        Assert.Equal(TempDir, Path.GetDirectoryName(path));
    }

    [Fact]
    public void Save_SameSecond_DoesNotOverwrite()
    {
        var first = PastedTextStore.Save(new PastedTextSaveRequest("a", 1, null, PreferWorkspace: false, TempDir, Now));
        var second = PastedTextStore.Save(new PastedTextSaveRequest("b", 1, null, PreferWorkspace: false, TempDir, Now));

        Assert.NotEqual(first, second);
        Assert.True(PastedTextStore.TryParseSequence(second, out var parsed));
        Assert.Equal(1, parsed);
        Assert.Equal("a", File.ReadAllText(first));
    }

    [Fact]
    public void Prune_KeepsOldFilesThatHistoryStillPointsTo()
    {
        Directory.CreateDirectory(TempDir);
        var referenced = Path.Combine(TempDir, PastedTextStore.BuildFileName(1, Now.AddDays(-30), 1));
        var orphan = Path.Combine(TempDir, PastedTextStore.BuildFileName(2, Now.AddDays(-30), 1));
        var referencedImage = Path.Combine(TempDir, PastedImageStore.BuildFileName(1, Now.AddDays(-30), 1));
        foreach (var path in new[] { referenced, orphan, referencedImage })
        {
            File.WriteAllText(path, "x");
            File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-30));
        }

        var entry = PromptHistoryEntry.FromLaunch(
            new InvocationPayload(_root, [referenced.ToUpperInvariant(), referencedImage, @"D:\elsewhere\notes.md"], "review", "codex"),
            "Codex",
            isUnboundWorkspace: false,
            PromptLaunchResult.Succeeded,
            error: null);
        var keep = PromptHistoryOperations.GetAttachedPaths([entry]);

        var saved = PastedTextStore.Save(new PastedTextSaveRequest("new", 3, null, PreferWorkspace: false, TempDir, Now, keep));
        PastedImageStore.PruneExpired(TempDir, Now, keep);

        Assert.True(File.Exists(referenced));
        Assert.True(File.Exists(referencedImage));
        Assert.False(File.Exists(orphan));
        Assert.True(File.Exists(saved));

        PastedTextStore.PruneExpired(TempDir, Now, PromptHistoryOperations.GetAttachedPaths([]));
        Assert.False(File.Exists(referenced));
    }

    [Fact]
    public void Prune_KeepsImagesAndTextsApart()
    {
        Directory.CreateDirectory(TempDir);
        var oldText = Path.Combine(TempDir, PastedTextStore.BuildFileName(1, Now.AddDays(-10), 1));
        var oldImage = Path.Combine(TempDir, PastedImageStore.BuildFileName(1, Now.AddDays(-10), 1));
        File.WriteAllText(oldText, "x");
        File.WriteAllText(oldImage, "x");
        File.SetLastWriteTimeUtc(oldText, Now.UtcDateTime.AddDays(-10));
        File.SetLastWriteTimeUtc(oldImage, Now.UtcDateTime.AddDays(-10));

        PastedTextStore.PruneExpired(TempDir, Now);
        Assert.False(File.Exists(oldText));
        Assert.True(File.Exists(oldImage));
    }

    [Fact]
    public void TryParseSequence_DistinguishesTextAndImageFiles()
    {
        var textName = PastedTextStore.BuildFileName(3, Now, 2);
        var imageName = PastedImageStore.BuildFileName(3, Now, 1);

        Assert.True(PastedTextStore.TryParseSequence(textName, out var sequence));
        Assert.Equal(3, sequence);
        Assert.False(PastedTextStore.IsPastedTextFile(imageName));
        Assert.False(PastedImageStore.TryParseSequence(textName, out _));
        Assert.False(PastedTextStore.IsPastedTextFile(@"D:\repo\notes.txt"));
    }

    [Fact]
    public void Compose_PlacesPastedTextsAfterSelectedTextInNumberOrder()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\Program.cs"],
            "看下文本 1 的报错",
            templates: null,
            selectedText: "var x = 1;",
            pastedTexts: [new PastedTextSnippet(2, "second\r\nblock\r\n"), new PastedTextSnippet(1, "has ``` fence")]);

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- Program.cs\n\n" +
            "Selected text:\n```\nvar x = 1;\n```\n\n" +
            "Pasted text 1:\n````\nhas ``` fence\n````\n\n" +
            "Pasted text 2:\n```\nsecond\nblock\n```\n\n" +
            "看下文本 1 的报错";

        Assert.Equal(expected, prompt);
    }

    [Fact]
    public void Compose_ListsPastedTextFilesSeparatelyWithAbsolutePaths()
    {
        var textFile = @"D:\Projects\demo\.agenthere\texts\" + PastedTextStore.BuildFileName(3, Now, 1);
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\notes.txt", textFile],
            "总结");

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- notes.txt\n\n" +
            "Pasted text files (read each file in full):\n" +
            $"- {textFile}\n\n" +
            "总结";

        Assert.Equal(expected, prompt);
    }

    [Fact]
    public void Compose_WithOnlyPastedText_IsNotEmpty()
    {
        var prompt = PromptComposer.Compose(@"D:\Projects\demo", [], "  ", pastedTexts: [new PastedTextSnippet(1, "log")]);

        Assert.Equal("Pasted text 1:\n```\nlog\n```", prompt);
    }

    [Fact]
    public void OpenAgent_WithOnlyPastedText_CopiesToClipboard()
    {
        var target = DefaultConfigFactory.CreateBuiltInPresets("zh-CN")
            .First(p => string.Equals(p.Id, "pi", StringComparison.OrdinalIgnoreCase));
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: string.Empty,
            TargetId: target.Id,
            Mode: LaunchMode.OpenAgent,
            PastedTexts: [new PastedTextSnippet(1, "stack trace")]);

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.True(plan.ShouldCopyToClipboard);
        Assert.Contains("stack trace", plan.ClipboardText);
    }

    [Fact]
    public void TerminalCommand_IncludesPastedText()
    {
        var target = new TargetProfile
        {
            Id = "codex",
            DisplayName = "Codex",
            Executable = @"C:\Tools\codex.exe",
            PromptMode = "positional",
        };
        var payload = new InvocationPayload(
            @"D:\Projects\demo",
            [],
            "fix it",
            "codex",
            PastedTexts: [new PastedTextSnippet(1, "boom")]);

        var execution = new TargetCommandBuilder().Build(target, payload);

        Assert.Equal("Pasted text 1:\n```\nboom\n```\n\nfix it", execution.Arguments[^1]);
    }

    [Fact]
    public void HistoryEntry_KeepsPastedTextsThroughFileAndReplay()
    {
        var payload = new InvocationPayload(
            @"D:\repo",
            [],
            "go",
            "codex",
            PastedTexts: [new PastedTextSnippet(2, "kept"), new PastedTextSnippet(3, "   ")]);
        var entry = PromptHistoryEntry.FromLaunch(payload, "Codex", false, PromptLaunchResult.Succeeded, null);
        Assert.Equal([new PastedTextSnippet(2, "kept")], entry.PastedTexts);

        var file = new PromptHistoryFile(Path.Combine(_root, PromptHistoryFile.FileName));
        file.Save(PromptHistoryOperations.Record([], entry, Now, out _));
        var loaded = Assert.Single(file.Load().Entries);
        Assert.Equal([new PastedTextSnippet(2, "kept")], loaded.PastedTexts);

        var codex = new TargetProfile { Id = "codex", DisplayName = "Codex", Executable = "codex" };
        var plan = PromptHistoryReplay.Plan(loaded, [codex], _ => true, _ => true);
        Assert.True(plan.CanLaunch);
        Assert.Equal([new PastedTextSnippet(2, "kept")], plan.Payload!.PastedTexts);
    }

    [Fact]
    public void HistoryEntry_WithoutPastedTexts_LoadsAsEmpty()
    {
        var path = Path.Combine(_root, PromptHistoryFile.FileName);
        var file = new PromptHistoryFile(path);
        file.Save(PromptHistoryOperations.Record(
            [],
            PromptHistoryEntry.FromLaunch(new InvocationPayload(@"D:\repo", [], "go", "codex"), null, false, PromptLaunchResult.Succeeded, null),
            Now,
            out _));

        Assert.Empty(Assert.Single(file.Load().Entries).PastedTexts);
    }

    [Fact]
    public void Settings_CollapseLongPastedText_DefaultsToOnAndPersists()
    {
        var directory = Path.Combine(_root, "config");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "{}");
        var store = new LauncherConfigStore(directory);

        var snapshot = store.Load();
        Assert.True(snapshot.Settings.CollapseLongPastedText);
        Assert.True(DefaultConfigFactory.CreateDefaultSettings().CollapseLongPastedText);

        store.SaveSettings(snapshot.Settings with { CollapseLongPastedText = false });
        Assert.False(new LauncherConfigStore(directory).Load().Settings.CollapseLongPastedText);
    }
}
