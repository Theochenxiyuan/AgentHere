using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ContextSelectionNormalizerTests
{
    [Fact]
    public void SingleSelectedDirectory_IsPromotedToCwdWithNoSelectedPaths()
    {
        var result = ContextSelectionNormalizer.Normalize(
            @"D:\Projects",
            [@"D:\Projects\my-app"],
            isDirectory: path => path.Equals(@"D:\Projects\my-app", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(@"D:\Projects\my-app", result.WorkingDirectory);
        Assert.Empty(result.SelectedPaths);
    }

    [Fact]
    public void SingleSelectedFile_KeepsWorkingDirectoryAndFile()
    {
        var result = ContextSelectionNormalizer.Normalize(
            @"D:\Projects\my-app",
            [@"D:\Projects\my-app\src\Program.cs"],
            isDirectory: _ => false);

        Assert.Equal(@"D:\Projects\my-app", result.WorkingDirectory);
        Assert.Equal([@"D:\Projects\my-app\src\Program.cs"], result.SelectedPaths);
    }

    [Fact]
    public void MultipleSelectedDirectories_KeepsWorkingDirectoryAndListsBoth()
    {
        var result = ContextSelectionNormalizer.Normalize(
            @"D:\Projects",
            [@"D:\Projects\api", @"D:\Projects\web"],
            isDirectory: _ => true);

        Assert.Equal(@"D:\Projects", result.WorkingDirectory);
        Assert.Equal([@"D:\Projects\api", @"D:\Projects\web"], result.SelectedPaths);
    }

    [Theory]
    [InlineData(@"D:\Projects\demo", @"D:\Projects\demo\error.log", "error.log")]
    [InlineData(@"D:\Projects\demo", @"D:\Projects\demo\sub dir\中文 文件.txt", @"sub dir\中文 文件.txt")]
    [InlineData(@"D:\Projects\demo", @"D:\Projects\other\readme.md", @"D:\Projects\other\readme.md")]
    [InlineData(@"D:\Projects\demo", @"E:\Data\report.csv", @"E:\Data\report.csv")]
    public void ToContextDisplayPath_HandlesRelativeChineseSpacesOutsideAndCrossDrive(
        string cwd,
        string fullPath,
        string expected)
    {
        var actual = ContextSelectionNormalizer.ToContextDisplayPath(cwd, fullPath);
        Assert.Equal(expected, actual);
    }
}
