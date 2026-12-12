using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class LaunchArgumentsTests
{
    [Fact]
    public void ShortcutsSectionSurvivesForwardingToRunningInstance()
    {
        var args = LaunchArguments.Parse(["--open-settings=hotkeys"]);
        var request = ExplorerActivationRequest.ForSettings(args.OpenSettingsTabIndex!.Value);
        var received = ExplorerActivationCodec.Deserialize(ExplorerActivationCodec.Serialize(request));
        Assert.Equal("OpenSettings", received.InvocationKind);
        Assert.Equal(SettingsSections.Shortcuts, received.SettingsTabIndex);
        Assert.False(QuickLaunchInvocationKinds.IsQuickLaunch(received.InvocationKind));
        Assert.Empty(received.SelectedPaths);
        Assert.Null(received.Prefill);
    }

    [Fact]
    public void Parse_EmptyArgs_ReturnsAllDefaults()
    {
        var parsed = LaunchArguments.Parse([]);

        Assert.False(parsed.StartInBackground);
        Assert.Null(parsed.OpenSettingsTabIndex);
        Assert.Null(parsed.ExplorerRepairResultPath);
        AssertNoCommandLineLaunch(parsed);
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
        AssertNoCommandLineLaunch(parsed);
    }

    [Fact]
    public void Parse_AfterUpdateFlag_IsRecognizedAlongsideBackground()
    {
        var parsed = LaunchArguments.Parse(["--background", "--after-update"]);

        Assert.True(parsed.StartInBackground);
        Assert.True(parsed.AfterUpdate);
        AssertNoCommandLineLaunch(parsed);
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
        AssertNoCommandLineLaunch(parsed);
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
    [InlineData("--open-settings=shortcuts", 4)]
    [InlineData("--open-settings=HOTKEYS", 4)]
    [InlineData("--open-settings=folders", 5)]
    [InlineData("--open-settings=directories", 5)]
    [InlineData("--open-settings=input", 6)]
    [InlineData("--open-settings=prompt", 6)]
    [InlineData("--open-settings=attachments", 6)]
    [InlineData("--open-settings=terminal", 7)]
    [InlineData("--open-settings=appearance", 8)]
    [InlineData("--open-settings=general", 9)]
    [InlineData("--open-settings=about", 10)]
    [InlineData("--open-settings=data", 10)]
    [InlineData("--open-settings=explorer", 9)]
    [InlineData("--OPEN-SETTINGS=  Activation  ", 3)]
    [InlineData("--OPEN-SETTINGS=  Input  ", 6)]
    [InlineData("--open-settings=EXPLORER", 9)]
    [InlineData("--open-settings=unknown-section", 1)]
    [InlineData("--open-settings=", 1)]
    public void Parse_OpenSettingsFlag_MapsAllSupportedSectionsAndFallback(string arg, int expectedTab)
    {
        var parsed = LaunchArguments.Parse([arg]);

        Assert.Equal(expectedTab, parsed.OpenSettingsTabIndex);
        AssertNoCommandLineLaunch(parsed);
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
        Assert.False(unregister.EnableSendTo);
    }

    [Fact]
    public void Parse_EnableSendToFlag_IsParsedCaseInsensitivelyAndNotTreatedAsPath()
    {
        var parsed = LaunchArguments.Parse(["--Enable-Send-To"]);

        Assert.True(parsed.EnableSendTo);
        Assert.False(parsed.EnableAutoStart);
        AssertNoCommandLineLaunch(parsed);
    }

    [Fact]
    public void Parse_RefreshAndSyncCliAliasFlags_AreParsedCaseInsensitivelyAndNotTreatedAsDirectory()
    {
        var refresh = LaunchArguments.Parse(["--REFRESH-EXPLORER"]);
        var syncAlias = LaunchArguments.Parse(["--Sync-Cli-Alias", "--enable-autostart"]);

        Assert.True(refresh.RefreshExplorer);
        Assert.False(refresh.RegisterExplorer);
        Assert.False(refresh.SyncCliAlias);
        AssertNoCommandLineLaunch(refresh);

        Assert.True(syncAlias.SyncCliAlias);
        Assert.True(syncAlias.EnableAutoStart);
        Assert.False(syncAlias.RegisterExplorer);
        Assert.False(syncAlias.RefreshExplorer);
        AssertNoCommandLineLaunch(syncAlias);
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
        AssertNoCommandLineLaunch(parsed);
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
        AssertNoCommandLineLaunch(parsed);
    }

    private static void AssertNoCommandLineLaunch(LaunchArguments parsed)
    {
        Assert.Null(parsed.CommandLine.Directory);
        Assert.Empty(parsed.CommandLine.Paths);
        Assert.Null(parsed.CommandLine.Prompt);
        Assert.Null(parsed.CommandLine.Target);
        Assert.Null(parsed.CommandLine.Template);
    }
}
