using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PromptAndTemplateTests
{
    [Fact]
    public void DirectoryOnlyWithPrompt_DoesNotPrependRedundantFileList()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [],
            "帮我检查项目结构");

        Assert.Equal("帮我检查项目结构", prompt);
    }

    [Fact]
    public void DirectoryOnlyWithEmptyPrompt_ReturnsEmptyForInteractiveLaunch()
    {
        var prompt = PromptComposer.Compose(@"D:\Projects\demo", [], "   ");
        Assert.Equal(string.Empty, prompt);
    }

    [Fact]
    public void SelectedFilesWithPrompt_PrependsRelativeAndFallbackAbsolutePaths()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [
                @"D:\Projects\demo\src\我的 文件.cs",
                @"D:\Projects\demo\error.log",
                @"E:\external\notes.md",
            ],
            "分析这几个文件");

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- src\\我的 文件.cs\n" +
            "- error.log\n" +
            "- E:\\external\\notes.md\n\n" +
            "分析这几个文件";

        Assert.Equal(expected, prompt);
    }

    [Fact]
    public void TemplateWithFilesPlaceholder_DoesNotDuplicateFileList()
    {
        var templates = DefaultConfigFactory.CreateDefaultTemplates();
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\crash.log"],
            "/debug NullReferenceException on startup",
            templates);

        Assert.Contains(@"D:\Projects\demo", prompt);
        Assert.Contains("- crash.log", prompt);
        Assert.Contains("NullReferenceException on startup", prompt);
        Assert.DoesNotContain("Selected paths (relative to current directory):", prompt);
    }

    [Fact]
    public void TemplateWithoutFilesPlaceholder_StillPrependsSelectedFiles()
    {
        var templates = new[]
        {
            new PromptTemplate
            {
                Trigger = "/brief",
                Title = "Brief",
                Template = "Keep it brief: {{input}}",
            },
        };

        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\README.md"],
            "/brief focus on CLI flags",
            templates);

        Assert.StartsWith("Selected paths (relative to current directory):\n- README.md\n\nKeep it brief: focus on CLI flags", prompt);
    }

    [Fact]
    public void SelectedText_IsComposedWithSafeMarkdownFenceAlongsideFilesAndPrompt()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\Program.cs"],
            "解释这段代码",
            templates: null,
            selectedText: "```csharp\nvar x = 1;\n```");

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- Program.cs\n\n" +
            "Selected text:\n" +
            "````\n" +
            "```csharp\nvar x = 1;\n```\n" +
            "````\n\n" +
            "解释这段代码";

        Assert.Equal(expected, prompt);
    }
}
