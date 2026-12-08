using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class LaunchArgumentsTests
{
    [Fact]
    public void Parse_EmptyArgs_ReturnsAllDefaults()
    {
        var parsed = LaunchArguments.Parse([]);

        Assert.False(parsed.StartInBackground);
        Assert.Null(parsed.OpenSettingsTabIndex);
        Assert.Null(parsed.ExplorerRepairResultPath);
        Assert.Null(parsed.DirectDirectory);
        Assert.False(parsed.RegisterExplorer);
        Assert.False(parsed.EnableAutoStart);
        Assert.False(parsed.UnregisterExplorer);
        Assert.False(parsed.RefreshExplorer);
        Assert.False(parsed.SyncCliAlias);
        Assert.Null(parsed.ExplorerMode);
        Assert.False(parsed.Welcome);
    }

    [Theory]
    [InlineData("--welcome")]
    [InlineData("--WELCOME")]
    public void Parse_WelcomeFlag_IsCaseInsensitiveAndNotTreatedAsDirectory(string flag)
    {
        var parsed = LaunchArguments.Parse([flag]);

        Assert.True(parsed.Welcome);
        Assert.False(parsed.StartInBackground);
        Assert.Null(parsed.DirectDirectory);
    }

    [Fact]
    public void Parse_AfterUpdateFlag_IsRecognizedAlongsideBackground()
    {
        var parsed = LaunchArguments.Parse(["--background", "--after-update"]);

        Assert.True(parsed.StartInBackground);
        Assert.True(parsed.AfterUpdate);
        Assert.Null(parsed.DirectDirectory);
        Assert.False(LaunchArguments.Parse(["--background"]).AfterUpdate);
    }

    [Theory]
    [InlineData("--background")]
    [InlineData("--BACKGROUND")]
    [InlineData("--BackGround")]
    public void Parse_BackgroundFlag_IsCaseInsensitiveAndNotTreatedAsDirectory(string flag)
    {
        var parsed = LaunchArguments.Parse([flag]);

        Assert.True(parsed.StartInBackground);
        Assert.Null(parsed.DirectDirectory);
    }

    [Theory]
    [InlineData("--open-settings", 1)]
    [InlineData("--OPEN-SETTINGS", 1)]
    [InlineData("--open-settings=history", 0)]
    [InlineData("--open-settings=HISTORY", 0)]
    [InlineData("--open-settings=agents", 1)]
    [InlineData("--open-settings=templates", 2)]
    [InlineData("--open-settings=activation", 3)]
    [InlineData("--open-settings=launcher", 3)]
    [InlineData("--open-settings=folders", 4)]
    [InlineData("--open-settings=directories", 4)]
    [InlineData("--open-settings=input", 5)]
    [InlineData("--open-settings=prompt", 5)]
    [InlineData("--open-settings=attachments", 5)]
    [InlineData("--open-settings=terminal", 6)]
    [InlineData("--open-settings=appearance", 7)]
    [InlineData("--open-settings=general", 8)]
    [InlineData("--open-settings=about", 9)]
    [InlineData("--open-settings=data", 9)]
    [InlineData("--open-settings=explorer", 8)]
    [InlineData("--OPEN-SETTINGS=  Activation  ", 3)]
    [InlineData("--OPEN-SETTINGS=  Input  ", 5)]
    [InlineData("--open-settings=EXPLORER", 8)]
    [InlineData("--open-settings=unknown-section", 1)]
    [InlineData("--open-settings=", 1)]
    public void Parse_OpenSettingsFlag_MapsAllSupportedSectionsAndFallback(string arg, int expectedTab)
    {
        var parsed = LaunchArguments.Parse([arg]);

        Assert.Equal(expectedTab, parsed.OpenSettingsTabIndex);
        Assert.Null(parsed.DirectDirectory);
    }

    [Fact]
    public void Parse_MultipleOpenSettingsFlags_FirstMatchWins()
    {
        var parsed = LaunchArguments.Parse(["--open-settings=terminal", "--open-settings=general"]);

        Assert.Equal(SettingsSections.Terminal, parsed.OpenSettingsTabIndex);
    }

    [Theory]
    [InlineData("--explorer-repair-result=C:\\temp\\repair.json", "C:\\temp\\repair.json")]
    [InlineData("--explorer-repair-result=\"C:\\temp\\my repair.json\"", "C:\\temp\\my repair.json")]
    [InlineData("--EXPLORER-REPAIR-RESULT=  \"C:\\temp\\repair.json\"  ", "C:\\temp\\repair.json")]
    [InlineData("--explorer-repair-result=", null)]
    [InlineData("--explorer-repair-result=   ", null)]
    [InlineData("--explorer-repair-result=\"\"", null)]
    public void Parse_ExplorerRepairResultFlag_TrimsWhitespaceAndQuotes(string arg, string? expected)
    {
        var parsed = LaunchArguments.Parse([arg]);

        Assert.Equal(expected, parsed.ExplorerRepairResultPath);
    }

    [Fact]
    public void TryParseFlagValue_EmptyFirstMatchReturnsNullWithoutContinuing()
    {
        var value = LaunchArguments.TryParseFlagValue(
            ["--explorer-repair-result=", "--explorer-repair-result=C:\\temp\\later.json"],
            "--explorer-repair-result=");

        Assert.Null(value);
    }

    [Theory]
    [InlineData(new[] { @"D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "  \"D:\\My Projects\\repo\"  " }, @"D:\My Projects\repo")]
    [InlineData(new[] { "--dir", @"D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--DIR", "\"D:\\My Projects\\repo\"" }, @"D:\My Projects\repo")]
    [InlineData(new[] { "--cwd", @"D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--CWD", "  \"D:\\Projects\\repo\" " }, @"D:\Projects\repo")]
    [InlineData(new[] { @"--dir=D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--dir=\"D:\\My Projects\\repo\"" }, @"D:\My Projects\repo")]
    [InlineData(new[] { @"--cwd=D:\Projects\repo" }, @"D:\Projects\repo")]
    [InlineData(new[] { "--CWD= \"D:\\My Projects\\repo\" " }, @"D:\My Projects\repo")]
    public void TryParseDirectDirectoryArgument_AcceptsPositionalAndFlagForms(string[] args, string expected)
    {
        var actual = LaunchArguments.TryParseDirectDirectoryArgument(args);

        Assert.Equal(expected, actual);
    }

    public static TheoryData<string[]> EmptyExplicitDirectoryCases =>
    [
        ["--dir"],
        ["--cwd"],
        ["--dir", "   ", @"D:\fallback"],
        ["--cwd", "", @"D:\fallback"],
        ["--dir=", @"D:\fallback"],
        ["--dir=\"\"", @"D:\fallback"],
        ["--cwd=   ", @"D:\fallback"],
    ];

    [Theory]
    [MemberData(nameof(EmptyExplicitDirectoryCases))]
    public void TryParseDirectDirectoryArgument_EmptyExplicitDirStopsScanningAndReturnsNull(string[] args)
    {
        var actual = LaunchArguments.TryParseDirectDirectoryArgument(args);

        Assert.Null(actual);
    }

    [Fact]
    public void TryParseDirectDirectoryArgument_SkipsActivationFileAndItsValue()
    {
        var activationOnly = LaunchArguments.TryParseDirectDirectoryArgument(
            ["--activation-file", @"C:\Users\demo\AppData\Local\AgentHere\activations\00000000-0000-0000-0000-000000000000.json"]);
        var activationTrailing = LaunchArguments.TryParseDirectDirectoryArgument(["--activation-file"]);
        var activationThenPositional = LaunchArguments.TryParseDirectDirectoryArgument(
            ["--activation-file", @"C:\temp\payload.json", @"D:\Projects\app"]);

        Assert.Null(activationOnly);
        Assert.Null(activationTrailing);
        Assert.Equal(@"D:\Projects\app", activationThenPositional);
    }

    [Fact]
    public void TryParseDirectDirectoryArgument_IgnoresUnknownFlagsAndBlankOrQuoteOnlyTokens()
    {
        var actual = LaunchArguments.TryParseDirectDirectoryArgument(
            ["", "   ", "\"\"", "--unknown-flag", "-v", "--background", @"D:\Projects\app"]);

        Assert.Equal(@"D:\Projects\app", actual);
    }

    [Fact]
    public void TryParseDirectDirectoryArgument_FirstMatchingDirectoryWins()
    {
        var positionalFirst = LaunchArguments.TryParseDirectDirectoryArgument(
            [@"D:\first", "--dir", @"D:\second"]);
        var flagFirst = LaunchArguments.TryParseDirectDirectoryArgument(
            [@"--dir=D:\first", @"D:\second"]);

        Assert.Equal(@"D:\first", positionalFirst);
        Assert.Equal(@"D:\first", flagFirst);
    }

    [Fact]
    public void Parse_InstallerFlags_AreParsedCaseInsensitively()
    {
        var register = LaunchArguments.Parse(["--REGISTER-EXPLORER", "--Enable-AutoStart"]);
        var unregister = LaunchArguments.Parse(["--Unregister-Explorer"]);

        Assert.True(register.RegisterExplorer);
        Assert.True(register.EnableAutoStart);
        Assert.False(register.UnregisterExplorer);

        Assert.False(unregister.RegisterExplorer);
        Assert.False(unregister.EnableAutoStart);
        Assert.True(unregister.UnregisterExplorer);
        Assert.False(unregister.RefreshExplorer);
        Assert.False(unregister.SyncCliAlias);
    }

    [Fact]
    public void Parse_RefreshAndSyncCliAliasFlags_AreParsedCaseInsensitivelyAndNotTreatedAsDirectory()
    {
        var refresh = LaunchArguments.Parse(["--REFRESH-EXPLORER"]);
        var syncAlias = LaunchArguments.Parse(["--Sync-Cli-Alias", "--enable-autostart"]);

        Assert.True(refresh.RefreshExplorer);
        Assert.False(refresh.RegisterExplorer);
        Assert.False(refresh.SyncCliAlias);
        Assert.Null(refresh.DirectDirectory);

        Assert.True(syncAlias.SyncCliAlias);
        Assert.True(syncAlias.EnableAutoStart);
        Assert.False(syncAlias.RegisterExplorer);
        Assert.False(syncAlias.RefreshExplorer);
        Assert.Null(syncAlias.DirectDirectory);
    }

    [Fact]
    public void Parse_DetachedRepairRelaunchCommandLine_ParsesAllFlagsTogether()
    {
        var parsed = LaunchArguments.Parse(
        [
            "--background",
            "--open-settings=general",
            "--explorer-repair-result=\"C:\\Users\\demo\\AppData\\Local\\Temp\\repair.json\"",
        ]);

        Assert.True(parsed.StartInBackground);
        Assert.Equal(SettingsSections.General, parsed.OpenSettingsTabIndex);
        Assert.Equal(@"C:\Users\demo\AppData\Local\Temp\repair.json", parsed.ExplorerRepairResultPath);
        Assert.Null(parsed.DirectDirectory);
    }

    [Theory]
    [InlineData("--explorer-mode=classic", "classic")]
    [InlineData("--EXPLORER-MODE=modern", "modern")]
    [InlineData("--explorer-mode=auto", "auto")]
    [InlineData("--explorer-mode=", null)]
    public void Parse_ExplorerModeFlag_ExtractsModeWithoutTreatingAsDirectory(string arg, string? expected)
    {
        var parsed = LaunchArguments.Parse(["--register-explorer", arg]);

        Assert.True(parsed.RegisterExplorer);
        Assert.Equal(expected, parsed.ExplorerMode);
        Assert.Null(parsed.DirectDirectory);
    }
}
