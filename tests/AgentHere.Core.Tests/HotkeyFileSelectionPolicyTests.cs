using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class HotkeyFileSelectionPolicyTests
{
    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        @"D:\Work\a.txt",
        @"D:\Work\b.cs",
    };

    private static readonly HashSet<string> Directories = new(StringComparer.OrdinalIgnoreCase)
    {
        @"D:\Work\src",
        @"D:\Work\docs",
    };

    private static CapturedFileSelection? Select(IReadOnlyList<string?> paths, int total) =>
        HotkeyFileSelectionPolicy.Select(paths, total, Files.Contains, Directories.Contains);

    [Fact]
    public void Select_KeepsExistingFileSystemPathsInOrder()
    {
        var result = Select([@"D:\Work\b.cs", @"D:\Work\src\", @"D:\Work\a.txt"], 3);

        Assert.NotNull(result);
        Assert.Equal([@"D:\Work\b.cs", @"D:\Work\src", @"D:\Work\a.txt"], result.Paths);
        Assert.Equal(3, result.TotalSelectedCount);
        Assert.False(HotkeyFileSelectionPolicy.IsTruncated(result));
    }

    [Fact]
    public void Select_SkipsVirtualMissingRelativeAndDuplicateItems()
    {
        var result = Select(
            [
                "::{645FF040-5081-101B-9F08-00AA002F954E}",
                @"D:\Work\archive.zip\inner.txt",
                @"relative\a.txt",
                "",
                null,
                @"D:\Work\a.txt",
                @"d:\work\A.TXT",
                @"D:\Work\b.cs",
            ],
            8);

        Assert.NotNull(result);
        Assert.Equal([@"D:\Work\a.txt", @"D:\Work\b.cs"], result.Paths);
        Assert.Equal(8, result.TotalSelectedCount);
    }

    [Fact]
    public void Select_ReturnsNullWhenNothingUsableIsSelected()
    {
        Assert.Null(Select([], 0));
        Assert.Null(Select(["::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"], 1));
    }

    [Fact]
    public void Select_IgnoresALoneFolderButKeepsALoneFile()
    {
        Assert.Null(Select([@"D:\Work\src"], 1));

        var singleFile = Select([@"D:\Work\a.txt"], 1);
        Assert.NotNull(singleFile);
        Assert.Equal([@"D:\Work\a.txt"], singleFile.Paths);

        var twoFolders = Select([@"D:\Work\src", @"D:\Work\docs"], 2);
        Assert.NotNull(twoFolders);
        Assert.Equal(2, twoFolders.Paths.Count);
    }

    [Fact]
    public void Select_CapsAtProtocolLimitAndReportsTruncation()
    {
        var many = Enumerable.Range(0, 100).Select(i => (string?)$@"D:\Many\f{i}.txt").ToArray();
        var result = HotkeyFileSelectionPolicy.Select(many, 500, _ => true, _ => false);

        Assert.NotNull(result);
        Assert.Equal(ExplorerActivationProtocol.MaximumSelectedPathCount, result.Paths.Count);
        Assert.Equal(500, result.TotalSelectedCount);
        Assert.True(HotkeyFileSelectionPolicy.IsTruncated(result));
    }

    [Fact]
    public void IsFocusInFileList_RequiresShellViewAncestorAndRejectsRenameBox()
    {
        Assert.True(HotkeyFileSelectionPolicy.IsFocusInFileList(
            ["DirectUIHWND", "SHELLDLL_DefView", "DUIViewWndClassName", "ShellTabWindowClass", "CabinetWClass"]));
        Assert.True(HotkeyFileSelectionPolicy.IsFocusInFileList(["SysListView32", "SHELLDLL_DefView", "Progman"]));

        Assert.False(HotkeyFileSelectionPolicy.IsFocusInFileList(
            ["Edit", "DirectUIHWND", "SHELLDLL_DefView", "CabinetWClass"]));
        Assert.False(HotkeyFileSelectionPolicy.IsFocusInFileList(
            ["SysTreeView32", "NamespaceTreeControl", "CtrlNotifySink", "CabinetWClass"]));
        Assert.False(HotkeyFileSelectionPolicy.IsFocusInFileList(
            ["Microsoft.UI.Content.DesktopChildSiteBridge", "CabinetWClass"]));
        Assert.False(HotkeyFileSelectionPolicy.IsFocusInFileList([]));
    }
}
