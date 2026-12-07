using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class WorkspacePathMatcherTests
{
    private const string Root = @"C:\work\shop";

    private static string? Resolve(string candidate, string root = Root) =>
        WorkspacePathMatcher.TryResolve(candidate, WorkspacePathMatcher.NormalizeWorkspaceRoot(root));

    [Theory]
    [InlineData("src/Foo.cs", @"C:\work\shop\src\Foo.cs")]
    [InlineData(@"src\Foo.cs", @"C:\work\shop\src\Foo.cs")]
    [InlineData("./src/Foo.cs", @"C:\work\shop\src\Foo.cs")]
    [InlineData("README.md", @"C:\work\shop\README.md")]
    [InlineData(".gitignore", @"C:\work\shop\.gitignore")]
    [InlineData("src/", @"C:\work\shop\src")]
    [InlineData("docs/../src/a.cs", @"C:\work\shop\src\a.cs")]
    [InlineData(@"C:\work\shop\src\Foo.cs", @"C:\work\shop\src\Foo.cs")]
    [InlineData("C:/work/shop/src/Foo.cs", @"C:\work\shop\src\Foo.cs")]
    [InlineData(@"c:\WORK\shop\a.txt", @"c:\WORK\shop\a.txt")]
    [InlineData("\"src/My File.cs\"", @"C:\work\shop\src\My File.cs")]
    [InlineData("<src/a.cs>", @"C:\work\shop\src\a.cs")]
    [InlineData("file:///C:/work/shop/src/a.cs", @"C:\work\shop\src\a.cs")]
    [InlineData("file:///C:/work/shop/My%20File.md", @"C:\work\shop\My File.md")]
    [InlineData("src/文档/说明.md", @"C:\work\shop\src\文档\说明.md")]
    public void TryResolve_AcceptsWorkspacePaths(string candidate, string expected)
    {
        Assert.Equal(expected, Resolve(candidate));
    }

    [Theory]
    [InlineData("src/Foo.cs:42")]
    [InlineData("src/Foo.cs:42:10")]
    [InlineData("src/Foo.cs:42-50")]
    [InlineData("src/Foo.cs#L42")]
    [InlineData("src/Foo.cs#L42-L50")]
    [InlineData("src/Foo.cs#L42C3")]
    [InlineData(@"C:\work\shop\src\Foo.cs:42")]
    public void TryResolve_DropsLineSuffix(string candidate)
    {
        Assert.Equal(@"C:\work\shop\src\Foo.cs", Resolve(candidate));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("true")]
    [InlineData("main")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../other/a.cs")]
    [InlineData(@"C:\work\shopping\a.cs")]
    [InlineData(@"C:\work\shop")]
    [InlineData(@"C:\work\shop\")]
    [InlineData(@"D:\elsewhere\a.cs")]
    [InlineData(@"\\server\share\a.cs")]
    [InlineData("//server/share/a.cs")]
    [InlineData("file://server/share/a.cs")]
    [InlineData("https://example.com/a.cs")]
    [InlineData("mailto:someone@example.com")]
    [InlineData(@"\src\a.cs")]
    [InlineData("C:src\\a.cs")]
    [InlineData("src/a.cs:stream.exe")]
    [InlineData("src/*.cs")]
    [InlineData("a.cs | b.cs")]
    [InlineData("src/a.cs\nsrc/b.cs")]
    public void TryResolve_RejectsNonWorkspaceOrUnsafeText(string candidate)
    {
        Assert.Null(Resolve(candidate));
    }

    [Fact]
    public void TryResolve_DriveRootWorkspace_ResolvesChildren()
    {
        Assert.Equal(@"D:\notes\a.md", Resolve("notes/a.md", @"D:\"));
        Assert.Null(Resolve(@"D:\", @"D:\"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative\\dir")]
    [InlineData(@"\\server\share\proj")]
    [InlineData("//server/share/proj")]
    public void NormalizeWorkspaceRoot_RejectsUnprobeableRoots(string? root)
    {
        Assert.Null(WorkspacePathMatcher.NormalizeWorkspaceRoot(root));
    }

    [Fact]
    public void NormalizeWorkspaceRoot_TrimsTrailingSeparatorExceptDriveRoot()
    {
        Assert.Equal(@"C:\work\shop", WorkspacePathMatcher.NormalizeWorkspaceRoot(@"C:\work\shop\"));
        Assert.Equal(@"D:\", WorkspacePathMatcher.NormalizeWorkspaceRoot(@"D:\"));
    }

    [Fact]
    public void GetLinkTargetCandidates_AddsDecodedFormOnlyWhenDifferent()
    {
        Assert.Equal(["src/a.cs"], WorkspacePathMatcher.GetLinkTargetCandidates("src/a.cs"));
        Assert.Equal(["src/My%20File.cs", "src/My File.cs"], WorkspacePathMatcher.GetLinkTargetCandidates("src/My%20File.cs"));
        Assert.Empty(WorkspacePathMatcher.GetLinkTargetCandidates(" "));
    }

    [Theory]
    [InlineData(@"C:\work\shop\run.exe", true)]
    [InlineData(@"C:\work\shop\run.EXE.", true)]
    [InlineData(@"C:\work\shop\build.ps1", true)]
    [InlineData(@"C:\work\shop\README.md", false)]
    [InlineData(@"C:\work\shop\Makefile", false)]
    public void OpenPolicy_RevealsDangerousTypes(string path, bool expected)
    {
        Assert.Equal(expected, LocalPathOpenPolicy.ShouldRevealInsteadOfOpen(path, ext => string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase)));
    }
}
