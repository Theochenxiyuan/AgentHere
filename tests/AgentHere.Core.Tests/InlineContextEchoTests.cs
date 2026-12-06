using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class InlineContextEchoTests
{
    private const string Cwd = @"C:\work\shop";

    private static InvocationPayload Payload(
        IReadOnlyList<string>? paths = null,
        string? selectedText = null,
        IReadOnlyList<PastedTextSnippet>? pastedTexts = null) =>
        new(Cwd, paths ?? [], "explain", "pi", SelectedText: selectedText, PastedTexts: pastedTexts);

    private static IReadOnlyList<InlineContextItem> Echo(
        InvocationPayload payload,
        Func<string, bool>? isDirectory = null,
        Func<string, string?>? readText = null) =>
        InlineContextEcho.FromPayload(payload, isDirectory ?? (_ => false), readText ?? (_ => null));

    [Fact]
    public void FromPayload_NoContext_ReturnsEmpty()
    {
        Assert.Empty(Echo(Payload()));
    }

    [Fact]
    public void FromPayload_ListsEveryAttachmentInCapsuleOrder()
    {
        var items = Echo(
            Payload(
                paths: [@"C:\work\shop\scripts\export-webp.ps1", @"C:\work\shop\images"],
                selectedText: "a\nb\n",
                pastedTexts: [new PastedTextSnippet(2, "x\ny\nz")]),
            isDirectory: path => path.EndsWith("images", StringComparison.Ordinal));

        Assert.Equal(
            [InlineContextKind.SelectedText, InlineContextKind.File, InlineContextKind.Directory, InlineContextKind.PastedText],
            items.Select(i => i.Kind));
        Assert.Equal(2, items[0].LineCount);
        Assert.Equal(4, items[0].CharCount);
        Assert.Equal(@"scripts\export-webp.ps1", items[1].DisplayPath);
        Assert.Equal(@"C:\work\shop\scripts\export-webp.ps1", items[1].FullPath);
        Assert.Equal(@"images\", items[2].DisplayPath);
        Assert.Equal(2, items[3].Number);
        Assert.Equal(3, items[3].LineCount);
    }

    [Fact]
    public void FromPayload_PathOutsideWorkingFolder_KeepsFullPath()
    {
        var item = Assert.Single(Echo(Payload(paths: [@"D:\other\notes.md"])));

        Assert.Equal(InlineContextKind.File, item.Kind);
        Assert.Equal(@"D:\other\notes.md", item.DisplayPath);
    }

    [Fact]
    public void FromPayload_SavedPastedImage_UsesImageNumber()
    {
        var path = @"C:\work\shop\.agenthere\images\paste-3-20261206-101500-123.png";

        var item = Assert.Single(Echo(Payload(paths: [path])));

        Assert.Equal(InlineContextKind.Image, item.Kind);
        Assert.Equal(3, item.Number);
        Assert.Equal(path, item.FullPath);
    }

    [Fact]
    public void FromPayload_SavedPastedTextFile_ReadsLineCount()
    {
        var path = @"C:\work\shop\.agenthere\texts\paste-text-4-20261206-101500-123.txt";

        var item = Assert.Single(Echo(Payload(paths: [path]), readText: _ => "one\r\ntwo\r\nthree\r\n"));

        Assert.Equal(InlineContextKind.PastedText, item.Kind);
        Assert.Equal(4, item.Number);
        Assert.Equal(3, item.LineCount);
        Assert.Equal(path, item.FullPath);
        Assert.Equal("one\ntwo\nthree", item.PreviewText);
    }

    [Fact]
    public void FromPayload_UnreadablePastedTextFile_FallsBackToFile()
    {
        var path = @"C:\work\shop\.agenthere\texts\paste-text-4-20261206-101500-123.txt";

        var item = Assert.Single(Echo(Payload(paths: [path])));

        Assert.Equal(InlineContextKind.File, item.Kind);
        Assert.Equal(@".agenthere\texts\paste-text-4-20261206-101500-123.txt", item.DisplayPath);
    }

    [Fact]
    public void FromPayload_SkipsBlankEntries()
    {
        var items = Echo(Payload(paths: ["  "], selectedText: " \n ", pastedTexts: [new PastedTextSnippet(1, "   ")]));

        Assert.Empty(items);
    }
}
