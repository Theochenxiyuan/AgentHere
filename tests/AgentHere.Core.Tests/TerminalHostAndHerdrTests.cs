using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class TerminalHostAndHerdrTests
{
    [Fact]
    public void BuildForStandardTerminal_SupportsWt_WezTerm_Alacritty_Tabby_AndConhost()
    {
        var wt = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
            ClassicTerminalTypes.WindowsTerminal,
            @"D:\Preview\wt.exe",
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\a;b",
            "Pi",
            TerminalWindowBehaviors.SplitPane);

        Assert.True(wt.UsesWindowsTerminal);
        Assert.Equal(@"D:\Preview\wt.exe", wt.FileName);
        Assert.Equal("-w", wt.Arguments[0]);
        Assert.Equal("0", wt.Arguments[1]);
        Assert.Equal("split-pane", wt.Arguments[2]);
        Assert.Equal(@"D:\Work\a\;b", wt.Arguments[4]);

        var wezterm = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
            ClassicTerminalTypes.WezTerm,
            @"C:\Program Files\WezTerm\wezterm-gui.exe",
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\demo",
            "Claude Code");

        Assert.False(wezterm.UsesWindowsTerminal);
        Assert.Equal(@"C:\Program Files\WezTerm\wezterm-gui.exe", wezterm.FileName);
        Assert.Equal(
            [
                "start",
                "--cwd", @"D:\Work\demo",
                "--",
                @"C:\App\AgentHere.Shim.exe",
                "--exec-payload",
                @"C:\Temp\payload.json",
            ],
            wezterm.Arguments);

        var alacritty = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
            ClassicTerminalTypes.Alacritty,
            @"C:\Tools\alacritty.exe",
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\demo",
            "OpenCode CLI");

        Assert.Equal(
            [
                "--working-directory", @"D:\Work\demo",
                "--title", "OpenCode CLI — demo",
                "-e",
                @"C:\App\AgentHere.Shim.exe",
                "--exec-payload",
                @"C:\Temp\payload.json",
            ],
            alacritty.Arguments);

        var tabby = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
            ClassicTerminalTypes.Tabby,
            @"C:\Program Files\Tabby\Tabby.exe",
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\demo",
            "Pi");

        Assert.Equal(
            ["run", @"C:\App\AgentHere.Shim.exe", @"C:\Temp\payload.json"],
            tabby.Arguments);

        var conhost = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
            ClassicTerminalTypes.Conhost,
            @"C:\Windows\System32\conhost.exe",
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\demo",
            "Pi");

        Assert.Equal(
            [@"C:\App\AgentHere.Shim.exe", "--exec-payload", @"C:\Temp\payload.json"],
            conhost.Arguments);
    }

    [Fact]
    public void HerdrCommandBuilder_FindsLocalMatchingSpaceAndPrefersActive()
    {
        const string lsJson = """
            {
              "spaces": [
                { "id": "sp_remote", "folder": "D:\\Work\\demo", "machine": "vps", "active": true },
                { "id": "sp_inactive", "folder": "d:\\work\\demo\\", "machine": null, "active": false },
                { "id": "sp_active", "folder": "D:\\Work\\demo", "machine": null, "active": true }
              ]
            }
            """;

        var matched = HerdrCommandBuilder.FindMatchingSpaceId(lsJson, @"D:\Work\demo");
        Assert.Equal("sp_active", matched);

        var missing = HerdrCommandBuilder.FindMatchingSpaceId(lsJson, @"D:\Work\other");
        Assert.Null(missing);
    }

    [Fact]
    public void HerdrCommandBuilder_BuildsTabNewAndSpaceNewCommands()
    {
        var payload = new ExecutionPayload(
            Cwd: @"D:\Work\demo",
            FileName: @"C:\Tools\claude.exe",
            Arguments: ["--model", "sonnet", "--", "修复 \"bug\"\n第二行"],
            TargetDisplayName: "Claude Code");

        var reuseMatched = HerdrCommandBuilder.BuildLaunchCommand(
            payload,
            HerdrOpenBehaviors.ReuseSpaceTab,
            matchingSpaceId: "sp_123");

        Assert.Equal("tab.new", reuseMatched.CommandName);
        using (var doc = JsonDocument.Parse(reuseMatched.JsonArguments))
        {
            Assert.Equal("sp_123", doc.RootElement.GetProperty("space").GetString());
            Assert.Equal(@"D:\Work\demo", doc.RootElement.GetProperty("folder").GetString());
            Assert.Equal("Claude Code", doc.RootElement.GetProperty("name").GetString());
            Assert.True(doc.RootElement.GetProperty("focus").GetBoolean());
            var argv = doc.RootElement.GetProperty("argv").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal([@"C:\Tools\claude.exe", "--model", "sonnet", "--", "修复 \"bug\"\n第二行"], argv);
        }

        var reuseUnmatched = HerdrCommandBuilder.BuildLaunchCommand(
            payload,
            HerdrOpenBehaviors.ReuseSpaceTab,
            matchingSpaceId: null);

        Assert.Equal("space.new", reuseUnmatched.CommandName);
        using (var doc = JsonDocument.Parse(reuseUnmatched.JsonArguments))
        {
            Assert.Equal(@"D:\Work\demo", doc.RootElement.GetProperty("folder").GetString());
            Assert.Equal("Claude Code", doc.RootElement.GetProperty("tab").GetString());
            Assert.True(doc.RootElement.GetProperty("focus").GetBoolean());
        }

        var alwaysNewSpace = HerdrCommandBuilder.BuildLaunchCommand(
            payload,
            HerdrOpenBehaviors.NewSpace,
            matchingSpaceId: "sp_123");

        Assert.Equal("space.new", alwaysNewSpace.CommandName);
    }

    [Fact]
    public void HerdrCommandBuilder_ExtractsJsonErrorMessage()
    {
        Assert.Equal("space not found", HerdrCommandBuilder.TryExtractErrorMessage("""{"error":"space not found"}"""));
        Assert.Equal("connection refused", HerdrCommandBuilder.TryExtractErrorMessage("  connection refused  "));
        Assert.Null(HerdrCommandBuilder.TryExtractErrorMessage("   "));
    }

    [Fact]
    public void KeroCommandBuilder_BuildsNewSessionArgumentsWithoutExplicitName()
    {
        var payload = new ExecutionPayload(
            Cwd: @"D:\Work\demo",
            FileName: @"C:\Tools\claude.exe",
            Arguments: ["--model", "sonnet", "--", "修复 \"bug\"\n第二行"],
            TargetDisplayName: "Claude Code");

        var args = KeroCommandBuilder.BuildNewSessionArguments(payload);

        Assert.Equal(
            [
                "new",
                "--dir", @"D:\Work\demo",
                "--focus",
                "--",
                @"C:\Tools\claude.exe",
                "--model",
                "sonnet",
                "--",
                "修复 \"bug\"\n第二行",
            ],
            args);
        Assert.DoesNotContain("-n", args);
        Assert.DoesNotContain("--name", args);
    }

    [Fact]
    public void KeroCommandBuilder_ExtractsErrorMessageAndLinkTarget()
    {
        Assert.Equal("kerod is unreachable", KeroCommandBuilder.TryExtractErrorMessage("kero: kerod is unreachable\n"));
        Assert.Equal("failed to start", KeroCommandBuilder.TryExtractErrorMessage("  failed to start  "));
        Assert.Null(KeroCommandBuilder.TryExtractErrorMessage("   "));

        Assert.Equal(["focus", "s_abc123"], KeroCommandBuilder.BuildFocusSessionArguments("  s_abc123  "));
        Assert.Equal("s_abc123", KeroCommandBuilder.TryParseCreatedSessionId("  s_abc123\r\nextra  "));
        Assert.Null(KeroCommandBuilder.TryParseCreatedSessionId("  \r\n "));

        const string targetFile = "C:\\Users\\demo\\AppData\\Local\\Programs\\Kero\\Kero.exe\n102400\n1710000000\n";
        Assert.Equal(
            @"C:\Users\demo\AppData\Local\Programs\Kero\Kero.exe",
            KeroCommandBuilder.TryReadTargetExecutableFromLinkFile(targetFile));
        Assert.Null(KeroCommandBuilder.TryReadTargetExecutableFromLinkFile("  \r\n  "));
    }

    [Fact]
    public void AgentTerminalEnvironments_NormalizesHerdrAndKero()
    {
        Assert.Equal(AgentTerminalEnvironments.Herdr, AgentTerminalEnvironments.Normalize(null));
        Assert.Equal(AgentTerminalEnvironments.Herdr, AgentTerminalEnvironments.Normalize("herdr"));
        Assert.Equal(AgentTerminalEnvironments.Herdr, AgentTerminalEnvironments.Normalize("unknown"));
        Assert.Equal(AgentTerminalEnvironments.Kero, AgentTerminalEnvironments.Normalize("kero"));
        Assert.Equal(AgentTerminalEnvironments.Kero, AgentTerminalEnvironments.Normalize("KERO"));
    }

    [Fact]
    public void ConfigStore_RoundTripsTerminalHostSettingsAndPathOverrides()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"AgentHere_TerminalHostTests_{Guid.NewGuid():N}");
        try
        {
            var store = new LauncherConfigStore(tempDir);
            var settings = DefaultConfigFactory.CreateDefaultSettings() with
            {
                TerminalHostMode = TerminalHostModes.AgentEnvironment,
                ClassicTerminalType = ClassicTerminalTypes.Tabby,
                AgentTerminalEnvironment = AgentTerminalEnvironments.Kero,
                HerdrOpenBehavior = HerdrOpenBehaviors.NewSpace,
                TerminalPathOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [ClassicTerminalTypes.Tabby] = "  C:\\Tools\\Tabby.exe  ",
                    [AgentTerminalEnvironments.Herdr] = "  C:\\Apps\\herdr-app.exe  ",
                    [AgentTerminalEnvironments.Kero] = "  C:\\Apps\\Kero\\Kero.exe  ",
                    [ClassicTerminalTypes.WezTerm] = "   ",
                },
            };

            store.SaveSettings(settings);
            var loaded = store.Load().Settings;

            Assert.Equal(TerminalHostModes.AgentEnvironment, loaded.TerminalHostMode);
            Assert.Equal(ClassicTerminalTypes.Tabby, loaded.ClassicTerminalType);
            Assert.Equal(AgentTerminalEnvironments.Kero, loaded.AgentTerminalEnvironment);
            Assert.Equal(HerdrOpenBehaviors.NewSpace, loaded.HerdrOpenBehavior);
            Assert.Equal(@"C:\Tools\Tabby.exe", loaded.GetTerminalPathOverride(ClassicTerminalTypes.Tabby));
            Assert.Equal(@"C:\Apps\herdr-app.exe", loaded.GetTerminalPathOverride(AgentTerminalEnvironments.Herdr));
            Assert.Equal(@"C:\Apps\Kero\Kero.exe", loaded.GetTerminalPathOverride(AgentTerminalEnvironments.Kero));
            Assert.Null(loaded.GetTerminalPathOverride(ClassicTerminalTypes.WezTerm));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
