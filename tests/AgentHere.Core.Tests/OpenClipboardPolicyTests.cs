using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class OpenClipboardPolicyTests
{
    private static TargetProfile FindPreset(string id) =>
        DefaultConfigFactory.CreateBuiltInPresets("zh-CN")
            .First(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    [Theory]
    [InlineData("pi")]
    [InlineData("opencode")]
    [InlineData("opencode-desktop")]
    [InlineData("openchamber")]
    [InlineData("codex")]
    [InlineData("claude")]
    [InlineData("antigravity")]
    [InlineData("omp")]
    [InlineData("devin")]
    [InlineData("droid")]
    [InlineData("grok")]
    public void OpenAgent_WithPrompt_CopiesRenderedPrompt(string targetId)
    {
        var target = FindPreset(targetId);
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: "帮我看下这个目录",
            TargetId: target.Id,
            Mode: LaunchMode.OpenAgent);

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.True(plan.ShouldCopyToClipboard);
        Assert.Equal("帮我看下这个目录", plan.ClipboardText);
        Assert.Equal(LaunchMode.OpenAgent, plan.EffectivePayload.Mode);
    }

    [Theory]
    [InlineData("pi")]
    [InlineData("opencode")]
    [InlineData("opencode-desktop")]
    [InlineData("openchamber")]
    [InlineData("codex")]
    [InlineData("claude")]
    [InlineData("antigravity")]
    [InlineData("omp")]
    [InlineData("devin")]
    [InlineData("droid")]
    [InlineData("grok")]
    public void OpenAgent_WithEmptyContent_DoesNotCopyToClipboard(string targetId)
    {
        var target = FindPreset(targetId);
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: "   ",
            TargetId: target.Id,
            Mode: LaunchMode.OpenAgent);

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.False(plan.ShouldCopyToClipboard);
        Assert.Null(plan.ClipboardText);
    }

    [Fact]
    public void OpenAgent_WithOnlySelectedFilesOrSelectedText_CopiesToClipboard()
    {
        var target = FindPreset("pi");
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [@"D:\Projects\demo\README.md"],
            Prompt: string.Empty,
            TargetId: target.Id,
            Mode: LaunchMode.OpenAgent,
            SelectedText: "var x = 1;");

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.True(plan.ShouldCopyToClipboard);
        Assert.Contains("README.md", plan.ClipboardText);
        Assert.Contains("var x = 1;", plan.ClipboardText);
    }

    [Theory]
    [InlineData("pi")]
    [InlineData("opencode-desktop")]
    [InlineData("openchamber")]
    public void SendTask_OnAutoSendTarget_DoesNotCopyToClipboard(string targetId)
    {
        var target = FindPreset(targetId);
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: "立即执行",
            TargetId: target.Id,
            Mode: LaunchMode.SendTask);

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.False(plan.ShouldCopyToClipboard);
        Assert.Null(plan.ClipboardText);
        Assert.Equal(LaunchMode.SendTask, plan.EffectivePayload.Mode);
    }

    [Theory]
    [InlineData("chatgpt-desktop")]
    [InlineData("claude-desktop")]
    public void PrefillDesktopTarget_DoesNotCopyToClipboard(string targetId)
    {
        var target = FindPreset(targetId);
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: "解释代码",
            TargetId: target.Id,
            Mode: LaunchMode.SendTask);

        var plan = OpenClipboardPolicy.Prepare(target, payload);

        Assert.False(plan.ShouldCopyToClipboard);
        Assert.Null(plan.ClipboardText);
        Assert.Equal(LaunchMode.OpenAgent, plan.EffectivePayload.Mode);
    }

    [Theory]
    [InlineData("clipboard")]
    [InlineData("none")]
    public void CustomClipboardTarget_NormalizesToOpenAgentAndCopiesOnlyWhenNonEmpty(string promptMode)
    {
        var target = new TargetProfile
        {
            Id = "custom-clip",
            DisplayName = "Custom Clip",
            Transport = TargetTransports.TerminalCli,
            Executable = "custom",
            PromptMode = promptMode,
            IsCustom = true,
        };

        var withContent = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [],
            Prompt: "hello",
            TargetId: target.Id,
            Mode: LaunchMode.SendTask);

        var planWithContent = OpenClipboardPolicy.Prepare(target, withContent);
        Assert.Equal(LaunchMode.OpenAgent, planWithContent.EffectivePayload.Mode);
        Assert.True(planWithContent.ShouldCopyToClipboard);
        Assert.Equal("hello", planWithContent.ClipboardText);

        var emptyPayload = withContent with { Prompt = string.Empty };
        var emptyPlan = OpenClipboardPolicy.Prepare(target, emptyPayload);
        Assert.Equal(LaunchMode.OpenAgent, emptyPlan.EffectivePayload.Mode);
        Assert.False(emptyPlan.ShouldCopyToClipboard);
    }
}
