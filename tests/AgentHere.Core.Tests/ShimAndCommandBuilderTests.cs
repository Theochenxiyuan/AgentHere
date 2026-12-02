using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ShimAndCommandBuilderTests
{
    private sealed class FakeCommandEnvironment : ICommandEnvironment
    {
        private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _env = new(StringComparer.OrdinalIgnoreCase);

        public void AddFile(string path, string content = "") =>
            _files[Path.GetFullPath(path)] = content;

        public void SetEnv(string key, string value) => _env[key] = value;

        public bool FileExists(string path)
        {
            try
            {
                return _files.ContainsKey(Path.GetFullPath(path));
            }
            catch
            {
                return false;
            }
        }

        public string ReadAllText(string path) => _files[Path.GetFullPath(path)];

        public string? GetEnvironmentVariable(string name) =>
            _env.TryGetValue(name, out var value) ? value : null;
    }

    [Fact]
    public void ResolvesNpmNodeShim_RealPiCmdFormat()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Users\dev\AppData\Roaming\npm;D:\Program Files (x86)\nodejs");
        env.SetEnv("PATHEXT", ".COM;.EXE;.BAT;.CMD");

        const string piCmd = """
            @ECHO off
            GOTO start
            :find_dp0
            SET dp0=%~dp0
            EXIT /b
            :start
            SETLOCAL
            CALL :find_dp0

            IF EXIST "%dp0%\node.exe" (
              SET "_prog=%dp0%\node.exe"
            ) ELSE (
              SET "_prog=node"
              SET PATHEXT=%PATHEXT:;.JS;=;%
            )

            endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\node_modules\@earendil-works\pi-coding-agent\dist\bundle\cli.js" %*
            """;

        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\pi.cmd", piCmd);
        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\node_modules\@earendil-works\pi-coding-agent\dist\bundle\cli.js");
        env.AddFile(@"D:\Program Files (x86)\nodejs\node.exe");

        var resolver = new WindowsCommandShimResolver(env);
        var resolved = resolver.Resolve("pi");

        Assert.False(resolved.IsCmdFallback);
        Assert.Equal(@"D:\Program Files (x86)\nodejs\node.exe", resolved.FileName);
        Assert.Equal(
            [@"C:\Users\dev\AppData\Roaming\npm\node_modules\@earendil-works\pi-coding-agent\dist\bundle\cli.js"],
            resolved.PrefixArguments);
    }

    [Fact]
    public void ResolvesDirectExeShim_RealOpenCodeCmdFormat()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Users\dev\AppData\Roaming\npm");
        env.SetEnv("PATHEXT", ".COM;.EXE;.BAT;.CMD");

        const string openCodeCmd = """
            @ECHO off
            GOTO start
            :find_dp0
            SET dp0=%~dp0
            EXIT /b
            :start
            SETLOCAL
            CALL :find_dp0
            "%dp0%\node_modules\@opencode\cli\bin\opencode.exe"   %*
            """;

        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\opencode.cmd", openCodeCmd);
        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\node_modules\@opencode\cli\bin\opencode.exe");

        var resolver = new WindowsCommandShimResolver(env);
        var resolved = resolver.Resolve("opencode");

        Assert.False(resolved.IsCmdFallback);
        Assert.Equal(@"C:\Users\dev\AppData\Roaming\npm\node_modules\@opencode\cli\bin\opencode.exe", resolved.FileName);
        Assert.Empty(resolved.PrefixArguments);
    }

    [Fact]
    public void UnknownCmdShim_FallsBackToCmdExe()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.SetEnv("ComSpec", @"C:\Windows\System32\cmd.exe");
        env.AddFile(@"C:\Windows\System32\cmd.exe");
        env.AddFile(@"C:\Tools\custom.cmd", "@echo custom script");

        var resolver = new WindowsCommandShimResolver(env);
        var resolved = resolver.Resolve("custom");

        Assert.True(resolved.IsCmdFallback);
        Assert.Equal(@"C:\Windows\System32\cmd.exe", resolved.FileName);
        Assert.Equal(["/d", "/s", "/c", @"C:\Tools\custom.cmd"], resolved.PrefixArguments);
    }

    [Fact]
    public void TargetCommandBuilder_Pi_PreservesMultilineSemicolonsQuotesAndLeadingDash()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var piTarget = DefaultConfigFactory.CreateDefaultTargets().Single(t => t.Id == "pi");
        var trickyPrompt = "-check \"quoted;value\" & echo %PATH%\n第二行 | ^ 特殊符号";

        var payload = builder.Build(
            piTarget,
            new InvocationPayload(@"D:\Work\demo", [], trickyPrompt, "pi"));

        Assert.Equal(@"C:\Tools\pi.exe", payload.FileName);
        Assert.Equal(["--", trickyPrompt], payload.Arguments);
    }

    [Fact]
    public void TargetCommandBuilder_OpenCode_UsesPromptFlagAndHandlesEmptyPrompt()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var openCodeTarget = DefaultConfigFactory.CreateDefaultTargets().Single(t => t.Id == "opencode");

        var withPrompt = builder.Build(
            openCodeTarget,
            new InvocationPayload(@"D:\Work\demo", [@"D:\Work\demo\app.ts"], "解释 app.ts", "opencode"));

        Assert.Equal(@"C:\Tools\opencode.exe", withPrompt.FileName);
        Assert.Equal(2, withPrompt.Arguments.Count);
        Assert.Equal("--prompt", withPrompt.Arguments[0]);
        Assert.Contains("- app.ts", withPrompt.Arguments[1]);
        Assert.Contains("解释 app.ts", withPrompt.Arguments[1]);

        var emptyPrompt = builder.Build(
            openCodeTarget,
            new InvocationPayload(@"D:\Work\demo", [], "", "opencode"));

        Assert.Empty(emptyPrompt.Arguments);
    }

    [Fact]
    public void TerminalLaunchPlanBuilder_EscapesSemicolonsForWtAndFallsBackWhenMissing()
    {
        var wtPlan = TerminalLaunchPlanBuilder.Build(
            @"C:\App\AgentHere.Desktop.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\a;b",
            "Pi",
            @"C:\WindowsApps\wt.exe");

        Assert.True(wtPlan.UsesWindowsTerminal);
        Assert.Equal(@"C:\WindowsApps\wt.exe", wtPlan.FileName);
        Assert.Contains(@"D:\Work\a\;b", wtPlan.Arguments);
        Assert.Equal("--exec-payload", wtPlan.Arguments[^2]);
        Assert.Equal(@"C:\Temp\payload.json", wtPlan.Arguments[^1]);

        var fallbackPlan = TerminalLaunchPlanBuilder.Build(
            @"C:\App\AgentHere.Desktop.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\a;b",
            "Pi",
            windowsTerminalPath: null);

        Assert.False(fallbackPlan.UsesWindowsTerminal);
        Assert.Equal(@"C:\App\AgentHere.Desktop.exe", fallbackPlan.FileName);
        Assert.Equal(["--exec-payload", @"C:\Temp\payload.json"], fallbackPlan.Arguments);
    }

    [Fact]
    public void TargetCommandBuilder_OpenAgentMode_OmitsPromptArgumentsButKeepsExtraArgs()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var target = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode") with
        {
            ExtraArgs = ["--model", "gpt-5"],
        };

        var payload = builder.Build(
            target,
            new InvocationPayload(
                @"D:\Work\demo",
                [@"D:\Work\demo\app.ts"],
                "解释 app.ts",
                "opencode",
                LaunchMode.OpenAgent));

        Assert.Equal(@"C:\Tools\opencode.exe", payload.FileName);
        Assert.Equal(["--model", "gpt-5"], payload.Arguments);
    }

    [Fact]
    public void TargetLaunchCapabilities_ReflectsTransportAndPromptMode()
    {
        var presets = DefaultConfigFactory.CreateBuiltInPresets();
        var pi = presets.Single(t => t.Id == "pi");
        var openCodeDesktop = presets.Single(t => t.Id == "opencode-desktop");
        var openChamber = presets.Single(t => t.Id == "openchamber");

        Assert.True(pi.LaunchCapabilities.SupportsAutoSend);
        Assert.False(pi.LaunchCapabilities.SupportsPrefillOnOpen);

        Assert.True(openCodeDesktop.LaunchCapabilities.SupportsAutoSend);
        Assert.False(openCodeDesktop.LaunchCapabilities.SupportsPrefillOnOpen);
        Assert.True(openCodeDesktop.LaunchCapabilities.SupportsModelSelection);

        Assert.True(openChamber.LaunchCapabilities.SupportsAutoSend);
        Assert.False(openChamber.LaunchCapabilities.SupportsPrefillOnOpen);
        Assert.True(openChamber.LaunchCapabilities.SupportsModelSelection);

        var clipboardOnly = pi with { PromptMode = "clipboard" };
        Assert.False(clipboardOnly.LaunchCapabilities.SupportsAutoSend);
        Assert.False(clipboardOnly.LaunchCapabilities.SupportsPrefillOnOpen);

        var prefillOnly = openCodeDesktop with { Transport = "desktop-deeplink", PromptMode = "deeplink-prefill" };
        Assert.False(prefillOnly.LaunchCapabilities.SupportsAutoSend);
        Assert.True(prefillOnly.LaunchCapabilities.SupportsPrefillOnOpen);
    }
}
