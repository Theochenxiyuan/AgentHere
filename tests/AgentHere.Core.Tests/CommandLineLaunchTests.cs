using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class CommandLineLaunchTests
{
    private static readonly string?[] Ambient =
    [
        @"C:\Program Files\AgentHere",
        @"C:\Windows\System32",
        @"C:\Users\alice",
    ];

    [Theory]
    [InlineData(new[] { "--dir", @"D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--DIR", "\"D:\\My Projects\\repo\"" }, @"D:\My Projects\repo")]
    [InlineData(new[] { "--cwd", @"D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--CWD", "  \"D:\\Projects\\repo\" " }, @"D:\Projects\repo")]
    [InlineData(new[] { @"--dir=D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--dir=\"D:\\My Projects\\repo\"" }, @"D:\My Projects\repo")]
    [InlineData(new[] { "--CWD= \"D:\\My Projects\\repo\" " }, @"D:\My Projects\repo")]
    public void Parse_DirectoryFlag_AcceptsSpaceAndEqualsForms(string[] args, string expected)
    {
        var options = CommandLineLaunchOptions.Parse(args);

        Assert.Equal(expected, options.Directory);
        Assert.Empty(options.Paths);
    }

    [Fact]
    public void Parse_PositionalArguments_BecomePathsInOrderWithQuotesTrimmed()
    {
        var options = CommandLineLaunchOptions.Parse(
            ["", "   ", "\"\"", "--unknown-flag", "-v", "--background", @"D:\a.txt", "  \"D:\\My Files\\b.txt\"  "]);

        Assert.Null(options.Directory);
        Assert.Equal(new[] { @"D:\a.txt", @"D:\My Files\b.txt" }, options.Paths);
    }

    [Fact]
    public void Parse_BlankDirectoryValue_IsIgnoredAndFollowingPathStaysAPath()
    {
        var options = CommandLineLaunchOptions.Parse(["--dir", "   ", @"D:\fallback"]);

        Assert.Null(options.Directory);
        Assert.Equal(new[] { @"D:\fallback" }, options.Paths);
        Assert.Null(CommandLineLaunchOptions.Parse(["--dir="]).Directory);
        Assert.Null(CommandLineLaunchOptions.Parse(["--cwd"]).Directory);
    }

    [Fact]
    public void Parse_ActivationFileValue_IsNotAPath()
    {
        var options = CommandLineLaunchOptions.Parse(
            ["--activation-file", @"C:\temp\payload.json", @"D:\Projects\app"]);

        Assert.Equal(new[] { @"D:\Projects\app" }, options.Paths);
        Assert.Empty(CommandLineLaunchOptions.Parse(["--activation-file"]).Paths);
    }

    [Fact]
    public void Parse_FilesFlag_TakesPathsUntilTheNextOption()
    {
        var options = CommandLineLaunchOptions.Parse(
        [
            "--files", @"D:\a.txt", @"D:\b.txt", "--prompt", "explain", "--FILES=D:\\c.txt", @"D:\d.txt",
        ]);

        Assert.Equal(new[] { @"D:\a.txt", @"D:\b.txt", @"D:\c.txt", @"D:\d.txt" }, options.Paths);
        Assert.Equal("explain", options.Prompt);
    }

    [Fact]
    public void Parse_EndOfOptions_TreatsEverythingAfterAsPaths()
    {
        var options = CommandLineLaunchOptions.Parse(["--", "-notes.md", "--prompt"]);

        Assert.Equal(new[] { "-notes.md", "--prompt" }, options.Paths);
        Assert.Null(options.Prompt);
    }

    [Fact]
    public void Parse_PromptTargetTemplate_AcceptBothFormsAndLastValueWins()
    {
        var options = CommandLineLaunchOptions.Parse(
        [
            "--prompt", "first",
            "--PROMPT=  Fix the \"login\" bug  ",
            "--target", "\"claude\"",
            "--template=/review",
            "--template", "explain",
        ]);

        Assert.Equal("Fix the \"login\" bug", options.Prompt);
        Assert.Equal("claude", options.Target);
        Assert.Equal("explain", options.Template);
        Assert.Empty(options.Paths);
    }

    [Fact]
    public void Parse_ValueFlagFollowedByAnotherOption_LeavesTheValueEmpty()
    {
        var options = CommandLineLaunchOptions.Parse(["--prompt", "--target", "codex", "-single-dash prompt"]);

        Assert.Null(options.Prompt);
        Assert.Equal("codex", options.Target);
        Assert.Empty(options.Paths);

        var dashValue = CommandLineLaunchOptions.Parse(["--prompt", "-v means verbose"]);
        Assert.Equal("-v means verbose", dashValue.Prompt);
    }

    [Fact]
    public void Resolve_NoPaths_UsesTheCallersFolderUnlessItIsAnAmbientFolder()
    {
        var fs = new FakeFileSystem(directories: [@"D:\Projects\demo", @"C:\Users\alice"]);

        var fromProject = Resolve([], @"D:\Projects\demo\", fs);
        var fromProfile = Resolve([], @"C:\Users\alice", fs);

        Assert.Equal(@"D:\Projects\demo", fromProject.WorkingDirectory);
        Assert.Empty(fromProject.SelectedPaths);
        Assert.Null(fromProject.Prefill);
        Assert.Null(fromProfile.WorkingDirectory);
    }

    [Fact]
    public void Resolve_LoneFolder_BecomesTheWorkingFolder()
    {
        var fs = new FakeFileSystem(directories: [@"C:\Users\alice", @"C:\Users\alice\repo"]);

        var relative = Resolve(["."], @"C:\Users\alice", fs);
        var absolute = Resolve([@"C:\Users\alice\repo\"], @"C:\Windows\System32", fs);

        Assert.Equal(@"C:\Users\alice", relative.WorkingDirectory);
        Assert.Equal(@"C:\Users\alice\repo", absolute.WorkingDirectory);
        Assert.Empty(absolute.SelectedPaths);
    }

    [Fact]
    public void Resolve_Files_KeepTheCallersFolderWhenItContainsThem()
    {
        var fs = new FakeFileSystem(
            directories: [@"D:\repo", @"D:\repo\src"],
            files: [@"D:\repo\src\a.cs", @"D:\repo\README.md"]);

        var plan = Resolve([@"src\a.cs", "README.md"], @"D:\repo", fs);

        Assert.Equal(@"D:\repo", plan.WorkingDirectory);
        Assert.Equal(new[] { @"D:\repo\src\a.cs", @"D:\repo\README.md" }, plan.SelectedPaths);
        Assert.Equal(2, plan.TotalSelectedCount);
    }

    [Fact]
    public void Resolve_Files_UseTheirSharedParentWhenTheCallersFolderDoesNotContainThem()
    {
        var fs = new FakeFileSystem(
            directories: [@"C:\Users\alice", @"D:\other"],
            files: [@"D:\repo\src\a.cs", @"D:\repo\tests\b.cs", @"C:\Users\alice\notes.md"]);

        var sendTo = Resolve([@"D:\repo\src\a.cs", @"D:\repo\tests\b.cs"], @"C:\Windows\System32", fs);
        var outsideCaller = Resolve([@"D:\repo\src\a.cs"], @"D:\other", fs);
        var ambientCaller = Resolve([@"C:\Users\alice\notes.md", @"D:\repo\src\a.cs"], @"C:\Users\alice", fs);

        Assert.Equal(@"D:\repo", sendTo.WorkingDirectory);
        Assert.Equal(@"D:\repo\src", outsideCaller.WorkingDirectory);

        // Unrelated drives share no folder, so the first item's folder is used; the user profile is ambient.
        Assert.Equal(@"C:\Users\alice", ambientCaller.WorkingDirectory);
    }

    [Fact]
    public void Resolve_FilesOnTheSameDriveWithOnlyTheRootInCommon_UseTheFirstItemsFolder()
    {
        var fs = new FakeFileSystem(files: [@"D:\one\a.txt", @"D:\two\b.txt"]);

        var plan = Resolve([@"D:\one\a.txt", @"D:\two\b.txt"], processCurrentDirectory: null, fs);

        Assert.Equal(@"D:\one", plan.WorkingDirectory);
    }

    [Fact]
    public void Resolve_ExplicitDirectory_WinsForAttachments()
    {
        var fs = new FakeFileSystem(directories: [@"D:\repo"], files: [@"D:\logs\build.log"]);

        var plan = Resolve(new CommandLineLaunchOptions(@"D:\repo", [@"D:\logs\build.log"], null, null, null), @"C:\Windows\System32", fs);

        Assert.Equal(@"D:\repo", plan.WorkingDirectory);
        Assert.Equal(new[] { @"D:\logs\build.log" }, plan.SelectedPaths);
    }

    [Fact]
    public void Resolve_MissingPaths_AreSkippedAndReported()
    {
        var fs = new FakeFileSystem(directories: [@"D:\repo"], files: [@"D:\repo\a.txt"]);

        var plan = Resolve(
            new CommandLineLaunchOptions(@"D:\gone", ["typo.txt", "a.txt", @"D:\repo\A.TXT", "missing.md"], null, null, null),
            @"D:\repo",
            fs);

        Assert.Equal(@"D:\repo", plan.WorkingDirectory);
        Assert.Equal(new[] { @"D:\repo\a.txt" }, plan.SelectedPaths);
        Assert.NotNull(plan.Prefill);
        Assert.Equal(3, plan.Prefill!.MissingPathCount);
        Assert.Equal(@"D:\gone", plan.Prefill.FirstMissingPath);
    }

    [Fact]
    public void Resolve_MissingExplicitDirectoryWithoutPaths_LeavesTheFolderToQuickLaunch()
    {
        var fs = new FakeFileSystem(directories: [@"D:\repo"]);

        var plan = Resolve(new CommandLineLaunchOptions(@"D:\gone", [], null, null, null), @"D:\repo", fs);

        Assert.Null(plan.WorkingDirectory);
        Assert.Equal(1, plan.Prefill?.MissingPathCount);
    }

    [Fact]
    public void Resolve_TooManyFiles_AreCappedWithTheTotalKept()
    {
        var files = Enumerable.Range(0, 70).Select(i => $@"D:\repo\f{i}.txt").ToArray();
        var fs = new FakeFileSystem(directories: [@"D:\repo"], files: files);

        var plan = Resolve(files, @"D:\repo", fs);
        var request = CommandLineLaunchResolver.CreateRequest(plan, @"C:\Users\alice\AgentHere");

        Assert.Equal(ExplorerActivationProtocol.MaximumSelectedPathCount, plan.SelectedPaths.Count);
        Assert.Equal(70, plan.TotalSelectedCount);
        Assert.Equal(70, request.TotalSelectedCount);
    }

    [Fact]
    public void Resolve_PrefillText_IsSanitizedForTheActivationProtocol()
    {
        var fs = new FakeFileSystem(directories: [@"D:\repo"]);

        var plan = Resolve(
            new CommandLineLaunchOptions(null, [], "line one\r\nline two\0", "claude\u0007", new string('x', 400)),
            @"D:\repo",
            fs);

        Assert.Equal("line one\r\nline two", plan.Prefill?.Prompt);
        Assert.Equal("claude", plan.Prefill?.Target);
        Assert.Equal(LaunchPrefill.MaxNameLength, plan.Prefill?.Template?.Length);
    }

    [Fact]
    public void CreateRequest_WithoutAFolder_UsesTheFallbackKindAndRoundTripsThePrefill()
    {
        var plan = new CommandLineLaunchPlan(null, [], 0, new LaunchPrefill(Prompt: "hi", Target: "codex", Template: "/review"));

        var request = CommandLineLaunchResolver.CreateRequest(plan, @"C:\Users\alice\AgentHere");
        var decoded = ExplorerActivationCodec.Deserialize(ExplorerActivationCodec.Serialize(request));

        Assert.Equal(QuickLaunchInvocationKinds.Fallback, decoded.InvocationKind);
        Assert.Equal(@"C:\Users\alice\AgentHere", decoded.WorkingDirectory);
        Assert.Null(decoded.TotalSelectedCount);
        Assert.Equal(plan.Prefill, decoded.Prefill);
    }

    [Fact]
    public void CreateRequest_WithAFolderAndFiles_UsesTheQuickLaunchKind()
    {
        var plan = new CommandLineLaunchPlan(@"D:\repo", [@"D:\repo\a.txt"], 1, null);

        var decoded = ExplorerActivationCodec.Deserialize(
            ExplorerActivationCodec.Serialize(CommandLineLaunchResolver.CreateRequest(plan, @"C:\scratch")));

        Assert.True(QuickLaunchInvocationKinds.IsQuickLaunch(decoded.InvocationKind));
        Assert.Equal(QuickLaunchInvocationKinds.QuickLaunch, decoded.InvocationKind);
        Assert.Equal(@"D:\repo", decoded.WorkingDirectory);
        Assert.Equal(new[] { @"D:\repo\a.txt" }, decoded.SelectedPaths);
        Assert.Null(decoded.Prefill);
    }

    [Fact]
    public void NormalizePrefill_TrimsValuesAndDropsEmptyPrefill()
    {
        Assert.Null(ExplorerActivationValidator.NormalizePrefill(new LaunchPrefill(Prompt: "   ", Target: " ", FirstMissingPath: @"D:\x")));

        var normalized = ExplorerActivationValidator.NormalizePrefill(
            new LaunchPrefill(Prompt: "  keep spacing  ", Target: "  codex ", Template: " /review "));

        Assert.Equal("  keep spacing  ", normalized?.Prompt);
        Assert.Equal("codex", normalized?.Target);
        Assert.Equal("/review", normalized?.Template);
    }

    [Fact]
    public void NormalizePrefill_RejectsInvalidValues()
    {
        Assert.Throws<InvalidDataException>(() =>
            ExplorerActivationValidator.NormalizePrefill(new LaunchPrefill(Target: "co\ndex")));
        Assert.Throws<InvalidDataException>(() =>
            ExplorerActivationValidator.NormalizePrefill(new LaunchPrefill(Prompt: new string('x', LaunchPrefill.MaxPromptLength + 1))));
        Assert.Throws<InvalidDataException>(() =>
            ExplorerActivationValidator.NormalizePrefill(new LaunchPrefill(MissingPathCount: -1)));
    }

    [Fact]
    public void FindTarget_MatchesIdBeforeDisplayNameIgnoringCase()
    {
        TargetProfile[] targets =
        [
            new() { Id = "claude", DisplayName = "Claude Code" },
            new() { Id = "codex", DisplayName = "Codex CLI" },
            new() { Id = "my-agent", DisplayName = "claude" },
        ];

        Assert.Equal("claude", LaunchPrefillMatcher.FindTarget(targets, "CLAUDE")?.Id);
        Assert.Equal("codex", LaunchPrefillMatcher.FindTarget(targets, " codex cli ")?.Id);
        Assert.Null(LaunchPrefillMatcher.FindTarget(targets, "gemini"));
        Assert.Null(LaunchPrefillMatcher.FindTarget(targets, "  "));
    }

    [Fact]
    public void FindTemplate_AcceptsTriggerWithOrWithoutSlash()
    {
        PromptTemplate[] templates =
        [
            new() { Trigger = "/review", Template = "Review {{files}}" },
            new() { Trigger = "/explain", Template = "Explain {{input}}" },
        ];

        Assert.Equal("/review", LaunchPrefillMatcher.FindTemplate(templates, "review")?.Trigger);
        Assert.Equal("/explain", LaunchPrefillMatcher.FindTemplate(templates, "/EXPLAIN")?.Trigger);
        Assert.Null(LaunchPrefillMatcher.FindTemplate(templates, "/"));
        Assert.Null(LaunchPrefillMatcher.FindTemplate(templates, "summarize"));
    }

    [Fact]
    public void ComposePromptText_PutsTheTriggerBeforeThePrompt()
    {
        var template = new PromptTemplate { Trigger = "/review", Template = "Review" };

        Assert.Equal("/review focus on errors", LaunchPrefillMatcher.ComposePromptText(template, "focus on errors"));
        Assert.Equal("/review ", LaunchPrefillMatcher.ComposePromptText(template, null));
        Assert.Equal("just text", LaunchPrefillMatcher.ComposePromptText(null, "just text"));
        Assert.Equal(string.Empty, LaunchPrefillMatcher.ComposePromptText(null, null));
    }

    private static CommandLineLaunchPlan Resolve(string[] paths, string? processCurrentDirectory, FakeFileSystem fs) =>
        Resolve(new CommandLineLaunchOptions(null, paths, null, null, null), processCurrentDirectory, fs);

    private static CommandLineLaunchPlan Resolve(
        CommandLineLaunchOptions options,
        string? processCurrentDirectory,
        FakeFileSystem fs) =>
        CommandLineLaunchResolver.Resolve(options, processCurrentDirectory, Ambient, fs.DirectoryExists, fs.FileExists);

    private sealed class FakeFileSystem(IEnumerable<string>? directories = null, IEnumerable<string>? files = null)
    {
        private readonly HashSet<string> _directories = new(directories ?? [], StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _files = new(files ?? [], StringComparer.OrdinalIgnoreCase);

        public bool DirectoryExists(string path) => _directories.Contains(path);

        public bool FileExists(string path) => _files.Contains(path);
    }
}
