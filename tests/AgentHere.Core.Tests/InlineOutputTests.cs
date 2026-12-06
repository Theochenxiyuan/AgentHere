using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class InlineOutputTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentHereInlineTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static TargetProfile FindPreset(string id) =>
        DefaultConfigFactory.CreateBuiltInPresets("en-US")
            .First(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    [Theory]
    [InlineData("\u001B[1;32mDone\u001B[0m", "Done")]
    [InlineData("\u001B]0;window title\u0007answer", "answer")]
    [InlineData("\u001B]8;;https://example.com\u001B\\link\u001B]8;;\u001B\\", "link")]
    [InlineData("\u001BP1$r0m\u001B\\text", "text")]
    [InlineData("\u001B[?25l\u001B[2K\u001B[1Gready\u001B[?25h", "ready")]
    [InlineData("\u001B7saved\u001B8", "saved")]
    [InlineData("\u009B31mred\u009B0m", "red")]
    [InlineData("a\u0007b\u0000c", "abc")]
    public void Strip_RemovesEscapeAndControlSequences(string input, string expected) =>
        Assert.Equal(expected, AnsiTextStripper.Strip(input));

    [Fact]
    public void Strip_KeepsCrLfLineBreaksAndTabs()
    {
        Assert.Equal("line 1\nline 2\n\tindented", AnsiTextStripper.Strip("line 1\r\nline 2\r\n\tindented"));
    }

    [Fact]
    public void Strip_LoneCarriageReturnOverwritesTheCurrentLine()
    {
        Assert.Equal("header\nDone!\nnext", AnsiTextStripper.Strip("header\nWorking 10%\rWorking 80%\rDone!\nnext"));
    }

    [Fact]
    public void Strip_BackspaceRemovesThePreviousCharacterOnTheLine()
    {
        Assert.Equal("ab\nxz", AnsiTextStripper.Strip("abc\b\nxy\bz"));
        Assert.Equal("a\n", AnsiTextStripper.Strip("a\n\b"));
    }

    [Fact]
    public void Append_HandlesSequencesAndCrLfSplitAcrossChunks()
    {
        var stripper = new AnsiTextStripper();
        stripper.Append("first\r");
        stripper.Append("\nsec\u001B[3");
        stripper.Append("1mond\u001B]0;ti");
        stripper.Append("tle\u0007!");

        Assert.Equal("first\nsecond!", stripper.Text);
    }

    [Fact]
    public void Append_StopsAtTheLimitAndReportsTruncation()
    {
        var stripper = new AnsiTextStripper(maxLength: 5);
        stripper.Append("\u001B[1m12345");
        Assert.False(stripper.IsTruncated);

        stripper.Append("678");
        Assert.True(stripper.IsTruncated);
        Assert.Equal("12345", stripper.Text);
        Assert.Equal(5, stripper.Length);
    }

    [Fact]
    public void HasVisibleText_IgnoresWhitespaceAndEscapes()
    {
        var stripper = new AnsiTextStripper();
        stripper.Append("\u001B[2K\r\n \t\n");
        Assert.False(stripper.HasVisibleText());

        stripper.Append("x");
        Assert.True(stripper.HasVisibleText());
        Assert.Equal("x", stripper.GetTail(1));
        Assert.Equal(stripper.Text, stripper.GetTail(1000));
        Assert.Equal(string.Empty, stripper.GetTail(0));
    }

    [Theory]
    [InlineData("pi", "print")]
    [InlineData("opencode", "run")]
    [InlineData("codex", "exec")]
    [InlineData("claude", "print")]
    [InlineData("antigravity", "print")]
    [InlineData("omp", "print")]
    [InlineData("devin", "print")]
    [InlineData("droid", "exec")]
    [InlineData("grok", "print")]
    public void ShouldRouteInline_OneShotModesWhenEnabled(string targetId, string modeId)
    {
        var target = FindPreset(targetId);

        Assert.True(InlineOutputPolicy.ShouldRouteInline(true, target, modeId, LaunchMode.SendTask));
        Assert.True(InlineOutputPolicy.UsesTerminalRunSlot(true, target, modeId));
        Assert.False(InlineOutputPolicy.ShouldRouteInline(false, target, modeId, LaunchMode.SendTask));
        Assert.False(InlineOutputPolicy.UsesTerminalRunSlot(false, target, modeId));
        // Ctrl+Enter / "Run in Terminal" asks for OpenAgent and keeps the terminal path.
        Assert.False(InlineOutputPolicy.ShouldRouteInline(true, target, modeId, LaunchMode.OpenAgent));
    }

    [Theory]
    [InlineData("pi", "interactive")]
    [InlineData("opencode", "tui")]
    [InlineData("opencode", "mini")]
    [InlineData("codex", "interactive")]
    [InlineData("claude", "interactive")]
    [InlineData("antigravity", "interactive")]
    [InlineData("omp", "interactive")]
    [InlineData("devin", "interactive")]
    [InlineData("droid", "interactive")]
    [InlineData("grok", "interactive")]
    [InlineData("opencode-desktop", null)]
    [InlineData("openchamber", null)]
    [InlineData("chatgpt-desktop", null)]
    [InlineData("claude-desktop", null)]
    public void ShouldRouteInline_InteractiveModesAndDesktopTargetsStayUnchanged(string targetId, string? modeId)
    {
        var target = FindPreset(targetId);

        Assert.False(InlineOutputPolicy.ShouldRouteInline(true, target, modeId, LaunchMode.SendTask));
        Assert.False(InlineOutputPolicy.UsesTerminalRunSlot(true, target, modeId));
    }

    [Fact]
    public void ShouldRouteInline_RequiresTerminalCliTransportAndATarget()
    {
        var desktopLike = FindPreset("pi") with { Transport = TargetTransports.OpenCodeDesktop };

        Assert.False(InlineOutputPolicy.ShouldRouteInline(true, desktopLike, "print", LaunchMode.SendTask));
        Assert.False(InlineOutputPolicy.ShouldRouteInline(true, null, "print", LaunchMode.SendTask));
        Assert.False(InlineOutputPolicy.UsesTerminalRunSlot(true, null, "print"));
    }

    [Theory]
    [InlineData("Authentication required. Please visit the URL to log in: https://example.com/device")]
    [InlineData("Error: auth required")]
    [InlineData("Please sign in to continue")]
    [InlineData("Do you trust the files in this folder?")]
    [InlineData("This workspace is not trusted.")]
    [InlineData("Error: Refusing to run in an untrusted workspace: D:\\Work\\demo")]
    [InlineData("Error: Not logged in. Run `devin.exe auth login` to authenticate.")]
    [InlineData("Error: Not signed in. To authenticate without a browser, run:\n  grok login --device-code")]
    [InlineData("permission required: Write `D:\\Work\\demo\\a.txt` was not run, as a headless run cannot ask for approval")]
    [InlineData("Approve this command?")]
    [InlineData("Overwrite existing file? [y/N]")]
    [InlineData("Continue (y/n)")]
    [InlineData("Press Enter to continue")]
    [InlineData("This command requires an interactive terminal")]
    public void ContainsInteractiveHint_DetectsLoginTrustAndConfirmationPrompts(string stderr) =>
        Assert.True(InlineOutputPolicy.ContainsInteractiveHint(stderr));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Reading additional input from stdin...")]
    [InlineData("Working...")]
    [InlineData("> build · gpt-5")]
    [InlineData("Running in non-interactive mode")]
    [InlineData("non interactive session started")]
    public void ContainsInteractiveHint_IgnoresNormalProgress(string? stderr) =>
        Assert.False(InlineOutputPolicy.ContainsInteractiveHint(stderr));

    [Fact]
    public void StderrSummary_UsesTheLastNonEmptyLineCollapsedAndShortened()
    {
        Assert.Equal("second   line", InlineOutputPolicy.GetLastNonEmptyLine("first\n  second   line  \n\n \n"));
        Assert.Null(InlineOutputPolicy.GetLastNonEmptyLine(" \n\n"));
        Assert.Null(InlineOutputPolicy.GetLastNonEmptyLine(null));

        Assert.Equal("second line", InlineOutputPolicy.SummarizeStderrLine("second \t  line"));
        Assert.Null(InlineOutputPolicy.SummarizeStderrLine("   "));

        var summary = InlineOutputPolicy.SummarizeStderrLine(new string('x', 400));
        Assert.NotNull(summary);
        Assert.Equal(InlineOutputPolicy.StderrSummaryMaxLength, summary.Length);
        Assert.EndsWith("…", summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, false, InlineRunStage.Completed)]
    [InlineData(1, false, InlineRunStage.Failed)]
    [InlineData(null, false, InlineRunStage.Failed)]
    [InlineData(0, true, InlineRunStage.Stopped)]
    [InlineData(-1, true, InlineRunStage.Stopped)]
    public void ResolveFinalStage_MapsExitCodeAndCancellation(int? exitCode, bool cancelled, InlineRunStage expected) =>
        Assert.Equal(expected, InlineOutputPolicy.ResolveFinalStage(exitCode, cancelled));

    [Fact]
    public void ResolveDisplayText_PrefersStdoutAndFallsBackToStderr()
    {
        Assert.Equal("answer", InlineOutputPolicy.ResolveDisplayText(InlineRunStage.Completed, "answer\n\n", "warn"));
        Assert.Equal("boom: missing key", InlineOutputPolicy.ResolveDisplayText(InlineRunStage.Failed, " \n", "\nboom: missing key\n"));
        Assert.Equal("only stderr", InlineOutputPolicy.ResolveDisplayText(InlineRunStage.Completed, string.Empty, "only stderr"));
        Assert.Equal(string.Empty, InlineOutputPolicy.ResolveDisplayText(InlineRunStage.Stopped, string.Empty, "Working..."));
        Assert.Equal("partial", InlineOutputPolicy.ResolveDisplayText(InlineRunStage.Stopped, "partial", "Working..."));
    }

    [Fact]
    public void FirstOutputTimeout_AppliesOnlyWithoutStdout()
    {
        Assert.False(InlineOutputPolicy.HasFirstOutputTimedOut(TimeSpan.FromSeconds(14.9), hasStdout: false));
        Assert.True(InlineOutputPolicy.HasFirstOutputTimedOut(InlineOutputPolicy.FirstOutputTimeout, hasStdout: false));
        Assert.False(InlineOutputPolicy.HasFirstOutputTimedOut(TimeSpan.FromMinutes(2), hasStdout: true));
    }

    [Theory]
    [InlineData(0, "0.0s")]
    [InlineData(1290, "1.2s")]
    [InlineData(59990, "59.9s")]
    [InlineData(65000, "1m 05s")]
    [InlineData(600000, "10m 00s")]
    [InlineData(-5, "0.0s")]
    public void FormatElapsed_UsesSecondsThenMinutes(int milliseconds, string expected) =>
        Assert.Equal(expected, InlineOutputPolicy.FormatElapsed(TimeSpan.FromMilliseconds(milliseconds)));

    [Fact]
    public void Settings_InlinePrintOutputEnabled_DefaultsToOnAndPersists()
    {
        var directory = Path.Combine(_root, "config");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "{}");
        var store = new LauncherConfigStore(directory);

        var snapshot = store.Load();
        Assert.True(snapshot.Settings.InlinePrintOutputEnabled);
        Assert.True(DefaultConfigFactory.CreateDefaultSettings().InlinePrintOutputEnabled);

        store.SaveSettings(snapshot.Settings with { InlinePrintOutputEnabled = false });
        Assert.False(new LauncherConfigStore(directory).Load().Settings.InlinePrintOutputEnabled);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_IncludesSourceModelPromptAndOutput()
    {
        var text = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Claude Code · Print",
            modelLabel: "sonnet",
            previousPrompt: "Explain what this does",
            outputText: "Line 1\r\nLine 2\r\n");

        Assert.Equal(
            "[Previous turn attached for follow-up — Source: Claude Code · Print, sonnet]\n" +
            "Previous prompt:\n" +
            "Explain what this does\n\n" +
            "Previous output:\n" +
            "Line 1\nLine 2",
            text);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_MarksPartialStoppedRuns()
    {
        var text = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: null,
            previousPrompt: "First line\r\nSecond line",
            outputText: "Partial answer",
            isPartial: true);

        Assert.Equal(
            "[Previous turn attached for follow-up — Source: Pi · Print; partial, stopped early]\n" +
            "Previous prompt:\n" +
            "First line\nSecond line\n\n" +
            "Previous output:\n" +
            "Partial answer",
            text);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_OmitsPromptBlockWhenPreviousPromptIsEmpty()
    {
        var text = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Codex CLI · Exec",
            modelLabel: "gpt-5.4",
            previousPrompt: "   ",
            outputText: "Summary text");

        Assert.Equal(
            "[Previous turn attached for follow-up — Source: Codex CLI · Exec, gpt-5.4]\n\n" +
            "Previous output:\n" +
            "Summary text",
            text);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_FromPayload_ExpandsTemplatesAndIncludesAttachmentsWithoutDefaultInstructions()
    {
        var templates = new[]
        {
            new PromptTemplate
            {
                Trigger = "/explain",
                Title = "Explain",
                Template = "Explain this concisely:\n{{files}}\n{{input}}",
            },
        };

        var payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [@"D:\repo\src\App.cs"],
            Prompt: "/explain focus on edge cases",
            TargetId: "pi",
            Mode: LaunchMode.SendTask,
            ModelId: "sonnet",
            CliLaunchModeId: "print",
            SelectedText: "var x = 1;",
            PastedTexts: [new PastedTextSnippet(1, "extra log")],
            AdditionalInstructions: "Never touch git files.");

        var text = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: "sonnet",
            payload: payload,
            templates: templates,
            outputText: "It initializes x to 1.");

        Assert.Contains("[Previous turn attached for follow-up — Source: Pi · Print, sonnet]", text);
        Assert.Contains("Explain this concisely:", text);
        Assert.Contains($"- {Path.Combine("src", "App.cs")}", text);
        Assert.Contains("focus on edge cases", text);
        Assert.Contains("Selected text:", text);
        Assert.Contains("var x = 1;", text);
        Assert.Contains("Pasted text 1:", text);
        Assert.Contains("extra log", text);
        Assert.Contains("Previous output:\nIt initializes x to 1.", text);
        Assert.DoesNotContain("/explain", text);
        Assert.DoesNotContain("Never touch git files.", text);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_FlattensConsecutiveInlineFollowUpsIntoNumberedTurns()
    {
        var turn1Payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [@"D:\repo\src\App.cs"],
            Prompt: "What does App.cs do?",
            TargetId: "pi",
            Mode: LaunchMode.SendTask,
            ModelId: "sonnet",
            CliLaunchModeId: "print");

        var capsule1 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: "sonnet",
            payload: turn1Payload,
            templates: null,
            outputText: "It starts the WPF app.\n\n```csharp\n// sample\n```");

        var turn2Payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [],
            Prompt: "How does single-instance work?",
            TargetId: "codex",
            Mode: LaunchMode.SendTask,
            ModelId: "gpt-5.4",
            CliLaunchModeId: "exec",
            PastedTexts: [new PastedTextSnippet(1, capsule1)]);

        var capsule2 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Codex CLI · Exec",
            modelLabel: "gpt-5.4",
            payload: turn2Payload,
            templates: null,
            outputText: "It uses a mutex and named pipe.\n---\nOutput:\nkept verbatim");

        Assert.Equal(
            "[Previous conversation attached for follow-up (2 turns)]\n\n" +
            "--- Turn 1 (Pi · Print, sonnet) ---\n" +
            "Prompt:\n" +
            "Selected paths (relative to current directory):\n" +
            $"- {Path.Combine("src", "App.cs")}\n\n" +
            "What does App.cs do?\n\n" +
            "Output:\n" +
            "It starts the WPF app.\n\n" +
            "```csharp\n" +
            "// sample\n" +
            "```\n\n" +
            "--- Turn 2 (Codex CLI · Exec, gpt-5.4) ---\n" +
            "Prompt:\n" +
            "How does single-instance work?\n\n" +
            "Output:\n" +
            "It uses a mutex and named pipe.\n" +
            "---\n" +
            "Output:\n" +
            "kept verbatim",
            capsule2);
        Assert.DoesNotContain("Pasted text 1:", capsule2);

        var turn3Payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [],
            Prompt: "List edge cases",
            TargetId: "claude",
            Mode: LaunchMode.SendTask,
            ModelId: "opus",
            CliLaunchModeId: "print",
            PastedTexts: [new PastedTextSnippet(1, capsule2)]);

        var capsule3 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Claude Code · Print",
            modelLabel: "opus",
            payload: turn3Payload,
            templates: null,
            outputText: "1. Pipe timeout",
            isPartial: true);

        Assert.StartsWith("[Previous conversation attached for follow-up (3 turns)]\n\n--- Turn 1 (Pi · Print, sonnet) ---", capsule3);
        Assert.Contains("--- Turn 2 (Codex CLI · Exec, gpt-5.4) ---\nPrompt:\nHow does single-instance work?\n\nOutput:\nIt uses a mutex and named pipe.\n---\nOutput:\nkept verbatim", capsule3);
        Assert.EndsWith(
            "--- Turn 3 (Claude Code · Print, opus; partial, stopped early) ---\n" +
            "Prompt:\n" +
            "List edge cases\n\n" +
            "Output:\n" +
            "1. Pipe timeout",
            capsule3);
        Assert.DoesNotContain("Pasted text 1:", capsule3);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_PreservesOtherAttachmentsAlongsideFlattenedPriorTurn()
    {
        var capsule1 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: null,
            previousPrompt: "Summarize the error",
            outputText: "NullReferenceException in Main.");

        var turn2Payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [@"D:\repo\src\Main.cs"],
            Prompt: "Compare with this stack trace",
            TargetId: "codex",
            Mode: LaunchMode.SendTask,
            CliLaunchModeId: "exec",
            PastedTexts:
            [
                new PastedTextSnippet(1, capsule1),
                new PastedTextSnippet(2, "at App.Main() line 42"),
            ]);

        var capsule2 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Codex CLI · Exec",
            modelLabel: null,
            payload: turn2Payload,
            templates: null,
            outputText: "Line 42 dereferences config.");

        Assert.StartsWith("[Previous conversation attached for follow-up (2 turns)]", capsule2);
        Assert.DoesNotContain("Pasted text 1:", capsule2);
        Assert.Contains("--- Turn 2 (Codex CLI · Exec) ---", capsule2);
        Assert.Contains($"- {Path.Combine("src", "Main.cs")}", capsule2);
        Assert.Contains("Pasted text 2:\n```\nat App.Main() line 42\n```", capsule2);
        Assert.Contains("Compare with this stack trace", capsule2);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_HandlesEmptyPromptsWhenFlattening()
    {
        var capsule1 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: null,
            previousPrompt: "",
            outputText: "First summary");

        var turn2Payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [],
            Prompt: "   ",
            TargetId: "codex",
            Mode: LaunchMode.SendTask,
            CliLaunchModeId: "exec",
            PastedTexts: [new PastedTextSnippet(1, capsule1)]);

        var capsule2 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Codex CLI · Exec",
            modelLabel: "gpt-5.4",
            payload: turn2Payload,
            templates: null,
            outputText: "Refined summary");

        Assert.Equal(
            "[Previous conversation attached for follow-up (2 turns)]\n\n" +
            "--- Turn 1 (Pi · Print) ---\n" +
            "Output:\n" +
            "First summary\n\n" +
            "--- Turn 2 (Codex CLI · Exec, gpt-5.4) ---\n" +
            "Output:\n" +
            "Refined summary",
            capsule2);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_FlattensFileBackedPriorFollowUpAndOmitsItsTempPath()
    {
        var capsule1 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: "sonnet",
            previousPrompt: "Draft a plan",
            outputText: "Step 1\nStep 2");

        var tempDir = Path.Combine(_root, "texts");
        var savedPriorPath = PastedTextStore.Save(new PastedTextSaveRequest(
            Text: capsule1,
            Sequence: 1,
            WorkspaceDirectory: null,
            PreferWorkspace: false,
            TempDirectory: tempDir,
            Now: new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero)));
        var savedNormalPath = PastedTextStore.Save(new PastedTextSaveRequest(
            Text: "unrelated long log content",
            Sequence: 2,
            WorkspaceDirectory: null,
            PreferWorkspace: false,
            TempDirectory: tempDir,
            Now: new DateTimeOffset(2026, 12, 6, 20, 0, 1, TimeSpan.Zero)));

        var turn2Payload = new InvocationPayload(
            Cwd: _root,
            SelectedPaths: [savedPriorPath, savedNormalPath],
            Prompt: "Incorporate this log",
            TargetId: "claude",
            Mode: LaunchMode.SendTask,
            CliLaunchModeId: "print");

        var capsule2 = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Claude Code · Print",
            modelLabel: "opus",
            payload: turn2Payload,
            templates: null,
            outputText: "Updated plan with log details.",
            tryReadText: File.ReadAllText);

        Assert.StartsWith("[Previous conversation attached for follow-up (2 turns)]", capsule2);
        Assert.Contains("--- Turn 1 (Pi · Print, sonnet) ---\nPrompt:\nDraft a plan\n\nOutput:\nStep 1\nStep 2", capsule2);
        Assert.DoesNotContain(savedPriorPath, capsule2);
        Assert.Contains(savedNormalPath, capsule2);
        Assert.Contains("Incorporate this log", capsule2);
        Assert.EndsWith("Output:\nUpdated plan with log details.", capsule2);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_DoesNotMergeMultipleParallelFollowUpCapsules()
    {
        var capsuleA = InlineOutputPolicy.FormatFollowUpCapsuleText("Pi · Print", null, "Question", "Answer A");
        var capsuleB = InlineOutputPolicy.FormatFollowUpCapsuleText("Codex CLI · Exec", null, "Question", "Answer B");

        var payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [],
            Prompt: "Compare both answers",
            TargetId: "claude",
            Mode: LaunchMode.SendTask,
            CliLaunchModeId: "print",
            PastedTexts:
            [
                new PastedTextSnippet(1, capsuleA),
                new PastedTextSnippet(2, capsuleB),
            ]);

        var result = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Claude Code · Print",
            modelLabel: "opus",
            payload: payload,
            templates: null,
            outputText: "Answer A is shorter.");

        Assert.StartsWith("[Previous turn attached for follow-up — Source: Claude Code · Print, opus]", result);
        Assert.Contains("Pasted text 1:", result);
        Assert.Contains("Pasted text 2:", result);
        Assert.Contains("Answer A", result);
        Assert.Contains("Answer B", result);
    }

    [Fact]
    public void FormatFollowUpCapsuleText_IgnoresMalformedFollowUpLikeText()
    {
        var editedText = "[Previous turn attached for follow-up — Source: Pi · Print]\nUser deleted the output section";
        var payload = new InvocationPayload(
            Cwd: @"D:\repo",
            SelectedPaths: [],
            Prompt: "Continue",
            TargetId: "pi",
            Mode: LaunchMode.SendTask,
            CliLaunchModeId: "print",
            PastedTexts: [new PastedTextSnippet(1, editedText)]);

        var result = InlineOutputPolicy.FormatFollowUpCapsuleText(
            sourceLabel: "Pi · Print",
            modelLabel: null,
            payload: payload,
            templates: null,
            outputText: "Done");

        Assert.StartsWith("[Previous turn attached for follow-up — Source: Pi · Print]", result);
        Assert.Contains("Pasted text 1:", result);
        Assert.Contains("User deleted the output section", result);
    }
}
