using AgentHere.Core.Config;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class WorkspaceDirectoriesTests
{
    private const string Scratch = @"C:\Users\alice\AgentHere";

    [Fact]
    public void ScratchDirectory_ResolvesUnderUserProfile()
    {
        Assert.Equal(Scratch, ScratchDirectory.ResolvePath(@"C:\Users\alice\"));
    }

    [Fact]
    public void Normalize_DedupesDropsScratchAndKeepsDefaultAsFavorite()
    {
        var settings = new AppSettings
        {
            FavoriteDirectories = [@"D:\A\", @"d:\a", "", @"C:\Users\alice\AgentHere", @"D:\B"],
            QuickLaunchDefaultDirectory = @"E:\Project\",
        };

        var normalized = FavoriteDirectoryList.Normalize(settings, Scratch);

        Assert.Equal([@"D:\A", @"D:\B", @"E:\Project"], normalized.FavoriteDirectories);
        Assert.Equal(@"E:\Project", normalized.QuickLaunchDefaultDirectory);
    }

    [Fact]
    public void Normalize_ScratchAsDefaultBecomesNull()
    {
        var normalized = FavoriteDirectoryList.Normalize(
            new AppSettings { QuickLaunchDefaultDirectory = Scratch + @"\" },
            Scratch);

        Assert.Null(normalized.QuickLaunchDefaultDirectory);
        Assert.Empty(normalized.FavoriteDirectories);
    }

    [Fact]
    public void AddRemoveToggle_RespectScratchAndDefault()
    {
        var settings = new AppSettings();
        settings = FavoriteDirectoryList.Add(settings, @"D:\A\", Scratch);
        settings = FavoriteDirectoryList.Add(settings, @"d:\a", Scratch);
        settings = FavoriteDirectoryList.Add(settings, Scratch, Scratch);
        Assert.Equal([@"D:\A"], settings.FavoriteDirectories);

        settings = FavoriteDirectoryList.SetDefault(settings, @"D:\A", Scratch);
        Assert.Equal(@"D:\A", settings.QuickLaunchDefaultDirectory);
        Assert.True(FavoriteDirectoryList.IsDefault(settings, @"d:\a\", Scratch));
        Assert.False(FavoriteDirectoryList.IsDefault(settings, Scratch, Scratch));

        settings = FavoriteDirectoryList.Toggle(settings, @"D:\A", Scratch);
        Assert.Empty(settings.FavoriteDirectories);
        Assert.Null(settings.QuickLaunchDefaultDirectory);
        Assert.True(FavoriteDirectoryList.IsDefault(settings, Scratch, Scratch));

        settings = FavoriteDirectoryList.Toggle(settings, @"D:\B", Scratch);
        Assert.Equal([@"D:\B"], settings.FavoriteDirectories);
    }

    [Fact]
    public void SetDefault_AddsMissingFavoriteAndScratchResetsToNull()
    {
        var settings = FavoriteDirectoryList.SetDefault(new AppSettings(), @"D:\New\", Scratch);
        Assert.Equal([@"D:\New"], settings.FavoriteDirectories);
        Assert.Equal(@"D:\New", settings.QuickLaunchDefaultDirectory);

        settings = FavoriteDirectoryList.SetDefault(settings, Scratch, Scratch);
        Assert.Null(settings.QuickLaunchDefaultDirectory);
        Assert.Equal([@"D:\New"], settings.FavoriteDirectories);
    }

    [Fact]
    public void Move_ReordersWithinBounds()
    {
        var settings = new AppSettings { FavoriteDirectories = [@"D:\A", @"D:\B", @"D:\C"] };

        Assert.Equal([@"D:\B", @"D:\A", @"D:\C"], FavoriteDirectoryList.Move(settings, @"D:\B", -1).FavoriteDirectories);
        Assert.Equal([@"D:\A", @"D:\C", @"D:\B"], FavoriteDirectoryList.Move(settings, @"D:\B", 1).FavoriteDirectories);
        Assert.Same(settings, FavoriteDirectoryList.Move(settings, @"D:\A", -1));
        Assert.Same(settings, FavoriteDirectoryList.Move(settings, @"D:\Missing", 1));
    }

    [Fact]
    public void FolderSwitcher_GroupsScratchFavoritesAndRecents()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"D:\Fav1", @"D:\Fav2", @"D:\Recent1", @"D:\Recent2", @"D:\Current",
        };

        var list = FolderSwitcherListBuilder.Build(
            new FolderSwitcherInput(
                ScratchDirectory: Scratch,
                ScratchDisplayName: "Scratch",
                Favorites: [@"D:\Fav1", @"D:\Gone", @"D:\Fav2"],
                DefaultDirectory: @"D:\Fav2",
                RecentDirectories: [@"D:\Fav1", Scratch, @"D:\Recent1", @"D:\Recent2"],
                CurrentDirectory: @"D:\Current\",
                IsUnbound: false),
            existing.Contains);

        Assert.Equal([Scratch, @"D:\Fav1", @"D:\Fav2"], list.Favorites.Select(e => e.Path));
        Assert.Equal(FolderSwitcherEntryKind.Scratch, list.Favorites[0].Kind);
        Assert.Equal("Scratch", list.Favorites[0].DisplayName);
        Assert.False(list.Favorites[0].IsDefault);
        Assert.True(list.Favorites[2].IsDefault);

        Assert.Equal([@"D:\Current", @"D:\Recent1", @"D:\Recent2"], list.Recents.Select(e => e.Path));
        Assert.True(list.Recents[0].IsCurrent);
        Assert.Equal(6, list.UnfilteredCount);
    }

    [Fact]
    public void FolderSwitcher_ScratchIsDefaultAndCurrentWhenNoDefault()
    {
        var list = FolderSwitcherListBuilder.Build(
            new FolderSwitcherInput(Scratch, "Scratch", [], null, [], Scratch, IsUnbound: false),
            _ => true);

        var scratch = Assert.Single(list.All);
        Assert.True(scratch.IsDefault);
        Assert.True(scratch.IsCurrent);
    }

    [Fact]
    public void FolderSwitcher_UnboundHasNoCurrentEntry()
    {
        var list = FolderSwitcherListBuilder.Build(
            new FolderSwitcherInput(Scratch, "Scratch", [], null, [@"D:\R"], @"D:\Other", IsUnbound: true),
            _ => true);

        Assert.DoesNotContain(list.All, e => e.IsCurrent);
        Assert.Equal([@"D:\R"], list.Recents.Select(e => e.Path));
    }

    [Fact]
    public void FolderSwitcher_CapsRecentEntries()
    {
        var recents = Enumerable.Range(0, 20).Select(i => $@"D:\R{i}").ToArray();
        var list = FolderSwitcherListBuilder.Build(
            new FolderSwitcherInput(Scratch, "Scratch", [], null, recents, null, IsUnbound: false),
            _ => true);

        Assert.Equal(FolderSwitcherListBuilder.MaxRecentEntries, list.Recents.Count);
    }

    [Fact]
    public void FolderSwitcher_FilterMatchesAllTokensOnNameOrPath()
    {
        var input = new FolderSwitcherInput(
            Scratch,
            "Scratch",
            [@"D:\Dev\web-app", @"D:\Dev\api"],
            null,
            [@"E:\Notes\web"],
            null,
            IsUnbound: false,
            Filter: "  dev  web ");

        var list = FolderSwitcherListBuilder.Build(input, _ => true);

        Assert.Equal([@"D:\Dev\web-app"], list.All.Select(e => e.Path));
        Assert.Equal(4, list.UnfilteredCount);

        var byScratchName = FolderSwitcherListBuilder.Build(input with { Filter = "scr" }, _ => true);
        Assert.Equal([Scratch], byScratchName.All.Select(e => e.Path));
    }
}
