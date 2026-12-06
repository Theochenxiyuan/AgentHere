using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class DefaultPromptInstructionsTests
{
    [Fact]
    public void PromptComposer_AppendsAdditionalInstructionsAfterPrompt_AndSkipsWhenEmpty()
    {
        var empty = PromptComposer.Compose(
            @"D:\Photos",
            [],
            "   ",
            additionalInstructions: "Keep original files untouched.");
        Assert.Equal(string.Empty, empty);

        var composed = PromptComposer.Compose(
            @"D:\Photos",
            [@"D:\Photos\clip.mp4"],
            "compress to 720p",
            additionalInstructions: "  Keep original files untouched.  ");

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- clip.mp4\n\n" +
            "compress to 720p\n\n" +
            "Additional instructions:\n" +
            "Keep original files untouched.";
        Assert.Equal(expected, composed);
    }

    [Fact]
    public void LaunchBuildersAndClipboard_ForwardAdditionalInstructions()
    {
        var payload = new InvocationPayload(
            Cwd: @"D:\Photos",
            SelectedPaths: [@"D:\Photos\clip.mp4"],
            Prompt: "convert to gif",
            TargetId: "pi",
            Mode: LaunchMode.SendTask,
            AdditionalInstructions: "Keep originals untouched.");

        var cliTarget = DefaultConfigFactory.CreateBuiltInPresets("en-US").First(t => t.Id == "pi");
        var cliExec = new TargetCommandBuilder().Build(cliTarget, payload);
        Assert.Contains("Additional instructions:\nKeep originals untouched.", cliExec.Arguments.Last());

        var clipboardPlan = OpenClipboardPolicy.Prepare(cliTarget, payload with { Mode = LaunchMode.OpenAgent });
        Assert.True(clipboardPlan.ShouldCopyToClipboard);
        Assert.Contains("Additional instructions:\nKeep originals untouched.", clipboardPlan.ClipboardText);

        var claudeDesktop = DefaultConfigFactory.CreateBuiltInPresets("en-US").First(t => t.Id == "claude-desktop");
        var deepLinkPlan = DesktopDeepLinkBuilder.Build(claudeDesktop, payload with { TargetId = "claude-desktop" });
        Assert.Contains("Additional instructions:\nKeep originals untouched.", deepLinkPlan.ComposedPrompt);

        var openCodeDesktop = DefaultConfigFactory.CreateBuiltInPresets("en-US").First(t => t.Id == "opencode-desktop");
        var openCodePlan = OpenCodeDesktopDeepLinkBuilder.Build(openCodeDesktop, payload with { TargetId = "opencode-desktop" });
        Assert.Contains("Additional instructions:\nKeep originals untouched.", openCodePlan.ComposedPrompt);

        var openChamberReq = OpenChamberLaunchHelper.BuildSessionRequest(payload with { TargetId = "openchamber" });
        Assert.Contains("Additional instructions:\nKeep originals untouched.", openChamberReq.ComposedPrompt);
    }

    [Fact]
    public void PromptHistoryEntry_DoesNotRecordAdditionalInstructions()
    {
        var payload = new InvocationPayload(
            Cwd: @"D:\Photos",
            SelectedPaths: [],
            Prompt: "resize all images to 1080p",
            TargetId: "pi",
            AdditionalInstructions: "Keep original files untouched.");

        var entry = PromptHistoryEntry.FromLaunch(payload, "Pi", isUnboundWorkspace: false, PromptLaunchResult.Succeeded, error: null);
        Assert.Equal("resize all images to 1080p", entry.Prompt);
        Assert.DoesNotContain("Additional instructions", entry.Prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConfigStore_PersistsAndNormalizesDefaultPromptInstructions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"agenthere-default-prompt-{Guid.NewGuid():N}");
        try
        {
            var store = new LauncherConfigStore(tempDir);
            var initial = store.Load();
            Assert.Null(initial.Settings.DefaultPromptInstructions);

            store.SaveSettings(initial.Settings with
            {
                DefaultPromptInstructions = "  Line 1\r\nLine 2  ",
            });

            var reloaded = store.Load();
            Assert.Equal("Line 1\nLine 2", reloaded.Settings.DefaultPromptInstructions);

            store.SaveSettings(reloaded.Settings with
            {
                DefaultPromptInstructions = "   ",
            });

            var cleared = store.Load();
            Assert.Null(cleared.Settings.DefaultPromptInstructions);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
