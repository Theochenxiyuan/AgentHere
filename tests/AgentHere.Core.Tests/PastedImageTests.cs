using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class PastedImageTests : IDisposable
{
    private static readonly byte[] SamplePng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentHereTests", Guid.NewGuid().ToString("N"));

    public PastedImageTests()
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

    private string TempDir => Path.Combine(_root, "temp-images");

    private PastedImageSaveRequest Request(bool preferWorkspace, string? workspace, DateTimeOffset? now = null, int sequence = 1) =>
        new(SamplePng, sequence, workspace, preferWorkspace, TempDir, now ?? new DateTimeOffset(2026, 12, 5, 14, 23, 1, 123, TimeSpan.Zero));

    [Fact]
    public void Save_PrefersWorkspace_WritesSelfIgnoringAgentHereFolder()
    {
        Directory.CreateDirectory(Workspace);

        var path = PastedImageStore.Save(Request(preferWorkspace: true, Workspace, sequence: 3));

        var expectedDir = Path.Combine(Workspace, ".agenthere", "images");
        Assert.Equal(expectedDir, Path.GetDirectoryName(path));
        Assert.StartsWith("paste-3-", Path.GetFileName(path));
        Assert.EndsWith(".png", path);
        Assert.True(PastedImageStore.TryParseSequence(path, out var parsed));
        Assert.Equal(3, parsed);
        Assert.Equal(SamplePng, File.ReadAllBytes(path));
        Assert.Equal("*\n", File.ReadAllText(Path.Combine(Workspace, ".agenthere", ".gitignore")));
        Assert.True(new DirectoryInfo(Path.Combine(Workspace, ".agenthere")).Attributes.HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public void Save_KeepsExistingGitIgnoreUntouched()
    {
        var root = Path.Combine(Workspace, ".agenthere");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, ".gitignore"), "custom\n");

        PastedImageStore.Save(Request(preferWorkspace: true, Workspace));

        Assert.Equal("custom\n", File.ReadAllText(Path.Combine(root, ".gitignore")));
    }

    [Fact]
    public void Save_WhenWorkspaceNotPreferred_UsesTempDirectory()
    {
        Directory.CreateDirectory(Workspace);

        var path = PastedImageStore.Save(Request(preferWorkspace: false, Workspace));

        Assert.Equal(TempDir, Path.GetDirectoryName(path));
        Assert.False(Directory.Exists(Path.Combine(Workspace, ".agenthere")));
    }

    [Fact]
    public void Save_WhenWorkspaceMissingOrUnbound_FallsBackToTempDirectory()
    {
        var missing = PastedImageStore.Save(Request(preferWorkspace: true, Path.Combine(_root, "does-not-exist")));
        var unbound = PastedImageStore.Save(Request(preferWorkspace: true, workspace: null));

        Assert.Equal(TempDir, Path.GetDirectoryName(missing));
        Assert.Equal(TempDir, Path.GetDirectoryName(unbound));
        Assert.NotEqual(missing, unbound);
    }

    [Fact]
    public void Save_WhenWorkspaceIsNotWritable_FallsBackToTempDirectory()
    {
        Directory.CreateDirectory(Workspace);
        // A file named like the folder makes creating .agenthere fail with an IOException.
        File.WriteAllText(Path.Combine(Workspace, ".agenthere"), "blocker");

        var path = PastedImageStore.Save(Request(preferWorkspace: true, Workspace));

        Assert.Equal(TempDir, Path.GetDirectoryName(path));
    }

    [Fact]
    public void Save_SameTimestamp_DoesNotOverwritePreviousImage()
    {
        Directory.CreateDirectory(Workspace);

        var first = PastedImageStore.Save(Request(preferWorkspace: true, Workspace, sequence: 2));
        var second = PastedImageStore.Save(Request(preferWorkspace: true, Workspace, sequence: 2));

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.True(PastedImageStore.TryParseSequence(second, out var parsed));
        Assert.Equal(2, parsed);
    }

    [Fact]
    public void Save_PrunesOnlyExpiredPastedImages()
    {
        Directory.CreateDirectory(TempDir);
        var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
        var expired = Path.Combine(TempDir, "paste-old.png");
        var recent = Path.Combine(TempDir, "paste-recent.png");
        var foreign = Path.Combine(TempDir, "keep-me.png");
        foreach (var file in new[] { expired, recent, foreign })
        {
            File.WriteAllBytes(file, SamplePng);
            File.SetLastWriteTimeUtc(file, now.UtcDateTime.AddDays(-30));
        }

        File.SetLastWriteTimeUtc(recent, now.UtcDateTime.AddDays(-1));

        PastedImageStore.Save(Request(preferWorkspace: false, workspace: null, now));

        Assert.False(File.Exists(expired));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public void Compose_ListsImagesSeparatelyWithAbsolutePaths()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [
                @"D:\Projects\demo\src\App.cs",
                @"D:\Projects\demo\.agenthere\images\paste-1.png",
                @"E:\shots\bug.JPG",
            ],
            "为什么按钮错位了");

        var expected =
            "Selected paths (relative to current directory):\n" +
            "- src\\App.cs\n\n" +
            "Attached images (open and view each file):\n" +
            "- D:\\Projects\\demo\\.agenthere\\images\\paste-1.png\n" +
            "- E:\\shots\\bug.JPG\n\n" +
            "为什么按钮错位了";

        Assert.Equal(expected, prompt);
    }

    [Fact]
    public void Compose_ImagesOnly_OmitsSelectedPathsSection()
    {
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\.agenthere\images\paste-1.png"],
            "看看这个报错");

        Assert.Equal(
            "Attached images (open and view each file):\n- D:\\Projects\\demo\\.agenthere\\images\\paste-1.png\n\n看看这个报错",
            prompt);
    }

    [Fact]
    public void TemplateFilesPlaceholder_RendersImagesWithAbsolutePaths()
    {
        var templates = DefaultConfigFactory.CreateDefaultTemplates();
        var prompt = PromptComposer.Compose(
            @"D:\Projects\demo",
            [@"D:\Projects\demo\crash.log", @"D:\Projects\demo\.agenthere\images\paste-1.png"],
            "/compress 控制在 2 MB 以内",
            templates);

        Assert.Contains("- crash.log", prompt);
        Assert.Contains(@"- D:\Projects\demo\.agenthere\images\paste-1.png", prompt);
        Assert.DoesNotContain("Attached images", prompt);
    }

    [Theory]
    [InlineData(@"C:\a\b.png", true)]
    [InlineData(@"C:\a\b.JPEG", true)]
    [InlineData(@"C:\a\b.webp", true)]
    [InlineData(@"C:\a\b.svg", false)]
    [InlineData(@"C:\a\b.cs", false)]
    [InlineData("", false)]
    public void IsImagePath_MatchesCommonRasterFormats(string path, bool expected)
    {
        Assert.Equal(expected, ImageFileTypes.IsImagePath(path));
    }

    [Fact]
    public void BuildFileName_EmbedsImageNumberAndTimestamp()
    {
        var now = new DateTimeOffset(2026, 12, 5, 14, 23, 1, 123, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 5)));

        Assert.Equal("paste-2-20261205-142301-123.png", PastedImageStore.BuildFileName(2, now, attempt: 1));
        Assert.Equal("paste-2-20261205-142301-123-3.png", PastedImageStore.BuildFileName(2, now, attempt: 3));
        Assert.Equal("paste-1-20261205-142301-123.png", PastedImageStore.BuildFileName(0, now, attempt: 1));
    }

    [Theory]
    [InlineData(@"D:\repo\.agenthere\images\paste-4-20261205-142301-123.png", 4)]
    [InlineData(@"C:\Temp\AgentHere\images\PASTE-12-20261205-142301-123-2.png", 12)]
    [InlineData(@"D:\repo\paste-old.png", 0)]
    [InlineData(@"D:\repo\paste-4-20261205-142301-123.jpg", 0)]
    [InlineData(@"D:\repo\screenshot.png", 0)]
    [InlineData("", 0)]
    public void TryParseSequence_ReadsOnlyPastedImageFileNames(string path, int expected)
    {
        var parsed = PastedImageStore.TryParseSequence(path, out var sequence);

        Assert.Equal(expected > 0, parsed);
        Assert.Equal(expected, sequence);
    }

    [Theory]
    [InlineData(null, PastedImageLocations.Workspace)]
    [InlineData("", PastedImageLocations.Workspace)]
    [InlineData("workspace", PastedImageLocations.Workspace)]
    [InlineData("TEMP", PastedImageLocations.Temp)]
    [InlineData("unknown", PastedImageLocations.Workspace)]
    public void PastedImageLocations_NormalizeFallsBackToWorkspace(string? value, string expected)
    {
        Assert.Equal(expected, PastedImageLocations.Normalize(value));
    }

    [Fact]
    public void DefaultSettings_SavePastedImagesInWorkspace()
    {
        Assert.Equal(PastedImageLocations.Workspace, DefaultConfigFactory.CreateDefaultSettings().PastedImageLocation);
        Assert.Equal(PastedImageLocations.Workspace, new AppSettings().PastedImageLocation);
    }
}
