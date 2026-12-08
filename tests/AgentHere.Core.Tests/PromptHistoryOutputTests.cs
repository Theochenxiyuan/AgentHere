using AgentHere.Core.Execution;
using AgentHere.Core.History;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PromptHistoryOutputTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Files_WriteThenRead_RoundTripsUtf8AndOverwrites()
    {
        var files = new PromptHistoryOutputFiles(_root);

        files.Write("abc123", "第一版\n```cs\nvar x = 1;\n```");
        files.Write("abc123", "最终结果 ✓");

        Assert.Equal("最终结果 ✓", files.TryRead("abc123"));
        Assert.Equal([Path.Combine(_root, "abc123.md")], Directory.GetFiles(_root));
        Assert.Null(files.TryRead("missing1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..\\evil")]
    [InlineData("a/b")]
    [InlineData("id.md")]
    [InlineData("a b")]
    public void Files_RejectIdsThatAreNotPlainFileNames(string id)
    {
        var files = new PromptHistoryOutputFiles(_root);

        Assert.False(PromptHistoryOutputFiles.IsValidId(id));
        Assert.Throws<ArgumentException>(() => files.Write(id, "text"));
        Assert.Null(files.TryRead(id));
    }

    [Fact]
    public void Files_DeleteAllExcept_KeepsListedResultsOnly()
    {
        var files = new PromptHistoryOutputFiles(_root);
        files.Write("keep1", "a");
        files.Write("drop1", "b");
        File.WriteAllText(Path.Combine(_root, "keep1.md.0123.tmp"), "leftover");
        File.WriteAllText(Path.Combine(_root, "notes.txt"), "stray");

        var failures = files.DeleteAllExcept(["keep1", "..\\x", "absent"]);

        Assert.Empty(failures);
        Assert.Equal([Path.Combine(_root, "keep1.md")], Directory.GetFiles(_root));
        Assert.Equal("a", files.TryRead("keep1"));
    }

    [Fact]
    public void Files_DeleteAllExcept_MissingFolderIsNoOp()
    {
        var files = new PromptHistoryOutputFiles(Path.Combine(_root, "never-created"));

        Assert.Empty(files.DeleteAllExcept([]));
        Assert.False(Directory.Exists(files.DirectoryPath));
    }

    [Fact]
    public void ResolveHistoryOutput_KeepsStdoutOfCompletedRuns()
    {
        var capture = InlineOutputPolicy.ResolveHistoryOutput(
            InlineRunStage.Completed,
            "## Answer\n\nDone.\n\n",
            stdoutTruncated: true,
            TimeSpan.FromMilliseconds(12_345.6));

        Assert.NotNull(capture);
        Assert.Equal("## Answer\n\nDone.", capture.Text);
        Assert.False(capture.Info.Partial);
        Assert.True(capture.Info.Truncated);
        Assert.Equal(12_345, capture.Info.ElapsedMilliseconds);
    }

    [Fact]
    public void ResolveHistoryOutput_MarksStoppedRunsAsPartial()
    {
        var capture = InlineOutputPolicy.ResolveHistoryOutput(InlineRunStage.Stopped, "half an answer", false, TimeSpan.FromSeconds(3));

        Assert.NotNull(capture);
        Assert.True(capture.Info.Partial);
        Assert.False(capture.Info.Truncated);
    }

    [Theory]
    [InlineData(InlineRunStage.Failed, "partial before crash")]
    [InlineData(InlineRunStage.Waiting, "text")]
    [InlineData(InlineRunStage.Streaming, "text")]
    [InlineData(InlineRunStage.Completed, " \n\t")]
    [InlineData(InlineRunStage.Completed, null)]
    [InlineData(InlineRunStage.Stopped, "")]
    public void ResolveHistoryOutput_SkipsFailedUnfinishedAndEmptyRuns(InlineRunStage stage, string? stdout)
    {
        Assert.Null(InlineOutputPolicy.ResolveHistoryOutput(stage, stdout, false, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void HistoryFile_RoundTripsOutputInfo()
    {
        var path = Path.Combine(_root, PromptHistoryFile.FileName);
        var file = new PromptHistoryFile(path);
        var launch = PromptHistoryEntry.FromLaunch(
            new InvocationPayload(@"D:\repo", [], "explain", "codex"),
            "Codex",
            isUnboundWorkspace: false,
            PromptLaunchResult.Succeeded,
            error: null) with
        {
            Output = new PromptHistoryOutput { Partial = true, Truncated = false, ElapsedMilliseconds = 4200 },
        };
        var entries = PromptHistoryOperations.Record([], launch, DateTimeOffset.Now, out _);
        entries = PromptHistoryOperations.Record(entries, launch with { Output = null }, DateTimeOffset.Now.AddSeconds(1), out _);

        file.Save(entries);
        var loaded = file.Load();

        Assert.Null(loaded.Error);
        Assert.Null(loaded.Entries[0].Output);
        Assert.Equal(new PromptHistoryOutput { Partial = true, Truncated = false, ElapsedMilliseconds = 4200 }, loaded.Entries[1].Output);
        Assert.DoesNotContain("\"output\": null", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
