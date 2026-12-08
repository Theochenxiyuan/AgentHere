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
    public void ResolvesNpmNodeShim_ExtensionlessBinScript()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Users\dev\AppData\Roaming\npm;D:\nodejs");
        env.SetEnv("PATHEXT", ".COM;.EXE;.BAT;.CMD");

        const string droidCmd = """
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

            endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\node_modules\droid\bin\droid" %*
            """;

        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\droid.cmd", droidCmd);
        env.AddFile(@"C:\Users\dev\AppData\Roaming\npm\node_modules\droid\bin\droid");
        env.AddFile(@"D:\nodejs\node.exe");

        var resolved = new WindowsCommandShimResolver(env).Resolve("droid");

        Assert.False(resolved.IsCmdFallback);
        Assert.Equal(@"D:\nodejs\node.exe", resolved.FileName);
        Assert.Equal([@"C:\Users\dev\AppData\Roaming\npm\node_modules\droid\bin\droid"], resolved.PrefixArguments);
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
    public void TerminalLaunchPlanBuilder_AppliesTerminalWindowBehaviorStrategies()
    {
        var newTabPlan = TerminalLaunchPlanBuilder.Build(
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\repo",
            "Codex",
            @"C:\WindowsApps\wt.exe",
            TerminalWindowBehaviors.NewTab);
        Assert.Equal(["-w", "0", "new-tab"], newTabPlan.Arguments.Take(3).ToArray());

        var newWindowPlan = TerminalLaunchPlanBuilder.Build(
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\repo",
            "Codex",
            @"C:\WindowsApps\wt.exe",
            TerminalWindowBehaviors.NewWindow);
        Assert.Equal(["-w", "new", "new-tab"], newWindowPlan.Arguments.Take(3).ToArray());

        var splitPanePlan = TerminalLaunchPlanBuilder.Build(
            @"C:\App\AgentHere.Shim.exe",
            @"C:\Temp\payload.json",
            @"D:\Work\repo",
            "Codex",
            @"C:\WindowsApps\wt.exe",
            TerminalWindowBehaviors.SplitPane);
        Assert.Equal(["-w", "0", "split-pane"], splitPanePlan.Arguments.Take(3).ToArray());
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

    [Fact]
    public void TargetCommandBuilder_OpenCode_MiniMode_PassesSubcommandModelAndPromptFlag()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var openCodeTarget = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode") with
        {
            ExtraArgs = ["--auto"],
        };

        var sendPayload = builder.Build(
            openCodeTarget,
            new InvocationPayload(
                @"D:\Work\demo",
                [],
                "总结变更",
                "opencode",
                LaunchMode.SendTask,
                ModelId: "deepseek/deepseek-chat",
                CliLaunchModeId: "mini"));

        Assert.Equal(@"C:\Tools\opencode.exe", sendPayload.FileName);
        Assert.Equal(["mini", "--model", "deepseek/deepseek-chat", "--auto", "--prompt", "总结变更"], sendPayload.Arguments);
        Assert.Equal("OpenCode CLI (Mini)", sendPayload.TargetDisplayName);
        Assert.False(sendPayload.HoldOnExit);

        var openPayload = builder.Build(
            openCodeTarget,
            new InvocationPayload(
                @"D:\Work\demo",
                [],
                "不应自动发送",
                "opencode",
                LaunchMode.OpenAgent,
                ModelId: "deepseek/deepseek-chat",
                CliLaunchModeId: "mini"));

        Assert.Equal(["mini", "--model", "deepseek/deepseek-chat", "--auto"], openPayload.Arguments);
        Assert.False(openPayload.HoldOnExit);
    }

    [Fact]
    public void TargetCommandBuilder_OpenCode_RunMode_UsesPositionalPromptModelAndHoldOnExit()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var openCodeTarget = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode");

        var payload = builder.Build(
            openCodeTarget,
            new InvocationPayload(
                @"D:\Work\demo",
                [],
                "-check status",
                "opencode",
                LaunchMode.SendTask,
                ModelId: "openai/gpt-5",
                CliLaunchModeId: "run"));

        Assert.Equal(["run", "--model", "openai/gpt-5", "--", "-check status"], payload.Arguments);
        Assert.Equal("OpenCode CLI (Run)", payload.TargetDisplayName);
        Assert.True(payload.HoldOnExit);

        // Default TUI mode ignores ModelId (top-level opencode has no --model flag)
        var tuiPayload = builder.Build(
            openCodeTarget,
            new InvocationPayload(
                @"D:\Work\demo",
                [],
                "hello",
                "opencode",
                LaunchMode.SendTask,
                ModelId: "openai/gpt-5",
                CliLaunchModeId: "tui"));

        Assert.Equal(["--prompt", "hello"], tuiPayload.Arguments);
        Assert.Equal("OpenCode CLI", tuiPayload.TargetDisplayName);
        Assert.False(tuiPayload.HoldOnExit);
    }

    [Fact]
    public void TargetCommandBuilder_BuiltInNonInteractiveModes_BuildExpectedArgsAndHoldOnExit()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");
        env.AddFile(@"C:\Tools\codex.exe");
        env.AddFile(@"C:\Tools\claude.exe");
        env.AddFile(@"C:\Tools\agy.exe");
        env.AddFile(@"C:\Tools\omp.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var presets = DefaultConfigFactory.CreateBuiltInPresets();

        var piPrint = builder.Build(
            presets.Single(t => t.Id == "pi"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "pi", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "--", "explain"], piPrint.Arguments);
        Assert.True(piPrint.HoldOnExit);

        var codexExec = builder.Build(
            presets.Single(t => t.Id == "codex"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "codex", CliLaunchModeId: "exec"));
        Assert.Equal(["exec", "--skip-git-repo-check", "--", "explain"], codexExec.Arguments);
        Assert.True(codexExec.HoldOnExit);

        var claudePrint = builder.Build(
            presets.Single(t => t.Id == "claude"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "claude", CliLaunchModeId: "print"));
        Assert.Equal(["-p", "--", "explain"], claudePrint.Arguments);
        Assert.True(claudePrint.HoldOnExit);

        var agyPrint = builder.Build(
            presets.Single(t => t.Id == "antigravity"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "antigravity", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "explain"], agyPrint.Arguments);
        Assert.True(agyPrint.HoldOnExit);

        var ompInteractive = builder.Build(
            presets.Single(t => t.Id == "omp"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "omp", CliLaunchModeId: "interactive"));
        Assert.Equal(["--", "explain"], ompInteractive.Arguments);
        Assert.Equal("OMP", ompInteractive.TargetDisplayName);
        Assert.False(ompInteractive.HoldOnExit);

        var ompOpenOnly = builder.Build(
            presets.Single(t => t.Id == "omp"),
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "omp", LaunchMode.OpenAgent, CliLaunchModeId: "interactive"));
        Assert.Empty(ompOpenOnly.Arguments);

        var ompPrint = builder.Build(
            presets.Single(t => t.Id == "omp"),
            new InvocationPayload(@"D:\Work\demo", [], "explain", "omp", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "--", "explain"], ompPrint.Arguments);
        Assert.Equal("OMP (Print)", ompPrint.TargetDisplayName);
        Assert.True(ompPrint.HoldOnExit);
    }

    [Fact]
    public void TargetLaunchCapabilities_ReflectsSelectedCliLaunchMode()
    {
        var openCode = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode");

        var tuiCaps = openCode.GetLaunchCapabilities("tui");
        Assert.True(tuiCaps.SupportsAutoSend);
        Assert.True(tuiCaps.SupportsOpenAgent);
        Assert.False(tuiCaps.SupportsModelSelection);

        var miniCaps = openCode.GetLaunchCapabilities("mini");
        Assert.True(miniCaps.SupportsAutoSend);
        Assert.True(miniCaps.SupportsOpenAgent);
        Assert.True(miniCaps.SupportsModelSelection);

        var runCaps = openCode.GetLaunchCapabilities("run");
        Assert.True(runCaps.SupportsAutoSend);
        Assert.False(runCaps.SupportsOpenAgent);
        Assert.True(runCaps.SupportsModelSelection);
    }

    [Fact]
    public void TargetCommandBuilder_DevinAndDroid_BuildInteractiveAndOneShotCommands()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\devin.exe");
        env.AddFile(@"C:\Tools\droid.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var presets = DefaultConfigFactory.CreateBuiltInPresets("en-US");
        var devin = presets.Single(t => t.Id == "devin");
        var droid = presets.Single(t => t.Id == "droid");

        var devinInteractive = builder.Build(
            devin,
            new InvocationPayload(@"D:\Work\demo", [], "-fix bug", "devin", LaunchMode.SendTask, ModelId: "opus", CliLaunchModeId: "interactive"));
        Assert.Equal(@"C:\Tools\devin.exe", devinInteractive.FileName);
        Assert.Equal(["--model", "opus", "--", "-fix bug"], devinInteractive.Arguments);
        Assert.Equal("Devin CLI", devinInteractive.TargetDisplayName);
        Assert.False(devinInteractive.HoldOnExit);

        var devinOpenOnly = builder.Build(
            devin,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "devin", LaunchMode.OpenAgent, CliLaunchModeId: "interactive"));
        Assert.Empty(devinOpenOnly.Arguments);

        var devinPrint = builder.Build(
            devin,
            new InvocationPayload(@"D:\Work\demo", [], "explain", "devin", LaunchMode.SendTask, ModelId: "swe-2.1", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "--respect-workspace-trust", "false", "--model", "swe-2.1", "--", "explain"], devinPrint.Arguments);
        Assert.Equal("Devin CLI (Print)", devinPrint.TargetDisplayName);
        Assert.True(devinPrint.HoldOnExit);

        // Droid's interactive mode has no --model flag, so a saved model only applies to Exec.
        var droidInteractive = builder.Build(
            droid,
            new InvocationPayload(@"D:\Work\demo", [], "review app.tsx", "droid", LaunchMode.SendTask, ModelId: "claude-opus-5-5", CliLaunchModeId: "interactive"));
        Assert.Equal(@"C:\Tools\droid.exe", droidInteractive.FileName);
        Assert.Equal(["--", "review app.tsx"], droidInteractive.Arguments);
        Assert.False(droidInteractive.HoldOnExit);

        var droidOpenOnly = builder.Build(
            droid,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "droid", LaunchMode.OpenAgent, CliLaunchModeId: "interactive"));
        Assert.Empty(droidOpenOnly.Arguments);

        var droidExec = builder.Build(
            droid,
            new InvocationPayload(@"D:\Work\demo", [], "analyze", "droid", LaunchMode.SendTask, ModelId: "claude-opus-5-5", CliLaunchModeId: "exec"));
        Assert.Equal(["exec", "--model", "claude-opus-5-5", "--", "analyze"], droidExec.Arguments);
        Assert.Equal("Factory Droid (Exec)", droidExec.TargetDisplayName);
        Assert.True(droidExec.HoldOnExit);

        Assert.True(devin.SupportsModelSelectionInAllModes);
        Assert.False(droid.GetLaunchCapabilities("interactive").SupportsModelSelection);
        Assert.True(droid.GetLaunchCapabilities("exec").SupportsModelSelection);
        Assert.True(droid.SupportsAnyModelSelection);
        Assert.False(droid.SupportsModelSelectionInAllModes);
        Assert.False(devin.RequiresProviderModelPrefix);
        Assert.False(droid.RequiresProviderModelPrefix);
    }

    [Fact]
    public void TargetCommandBuilder_Grok_BuildsInteractiveAndPrintCommands()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Users\me\.grok\bin");
        env.AddFile(@"C:\Users\me\.grok\bin\grok.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var grok = DefaultConfigFactory.CreateBuiltInPresets("en-US").Single(t => t.Id == "grok");

        var interactive = builder.Build(
            grok,
            new InvocationPayload(@"D:\Work\demo", [], "-fix bug", "grok", LaunchMode.SendTask, ModelId: "grok-4.7", CliLaunchModeId: "interactive"));
        Assert.Equal(@"C:\Users\me\.grok\bin\grok.exe", interactive.FileName);
        Assert.Equal(["--model", "grok-4.7", "--", "-fix bug"], interactive.Arguments);
        Assert.Equal("Grok Build", interactive.TargetDisplayName);
        Assert.False(interactive.HoldOnExit);

        var openOnly = builder.Build(
            grok,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "grok", LaunchMode.OpenAgent, CliLaunchModeId: "interactive"));
        Assert.Empty(openOnly.Arguments);

        var print = builder.Build(
            grok,
            new InvocationPayload(@"D:\Work\demo", [], "-x explain", "grok", LaunchMode.SendTask, ModelId: "grok-4.7", CliLaunchModeId: "print"));
        Assert.Equal(["-p", "--no-auto-update", "--always-approve", "--model", "grok-4.7", "--", "-x explain"], print.Arguments);
        Assert.Equal("Grok Build (Print)", print.TargetDisplayName);
        Assert.True(print.HoldOnExit);

        Assert.True(grok.SupportsModelSelectionInAllModes);
        Assert.False(grok.RequiresProviderModelPrefix);
    }
    [Fact]
    public void TargetCommandBuilder_AppliesNonInteractiveExitBehaviorSetting()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var openCode = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode");
        var runInvocation = new InvocationPayload(@"D:\Work\demo", [], "check", "opencode", CliLaunchModeId: "run");

        var alwaysHold = builder.Build(openCode, runInvocation, nonInteractiveExitBehavior: NonInteractiveExitBehaviors.AlwaysHold);
        Assert.True(alwaysHold.HoldOnExit);
        Assert.False(alwaysHold.HoldOnlyOnError);

        var holdOnError = builder.Build(openCode, runInvocation, nonInteractiveExitBehavior: NonInteractiveExitBehaviors.HoldOnError);
        Assert.True(holdOnError.HoldOnExit);
        Assert.True(holdOnError.HoldOnlyOnError);

        var autoClose = builder.Build(openCode, runInvocation, nonInteractiveExitBehavior: NonInteractiveExitBehaviors.AutoClose);
        Assert.False(autoClose.HoldOnExit);
        Assert.False(autoClose.HoldOnlyOnError);

        // Interactive modes never pause on exit regardless of setting
        var miniInvocation = new InvocationPayload(@"D:\Work\demo", [], "check", "opencode", CliLaunchModeId: "mini");
        var miniPayload = builder.Build(openCode, miniInvocation, nonInteractiveExitBehavior: NonInteractiveExitBehaviors.AlwaysHold);
        Assert.False(miniPayload.HoldOnExit);
        Assert.False(miniPayload.HoldOnlyOnError);
    }

    [Fact]
    public void TargetCommandBuilder_Tier1Targets_PassModelFlagInInteractivePrintAndOpenAgentModes()
    {
        var env = new FakeCommandEnvironment();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");
        env.AddFile(@"C:\Tools\omp.exe");
        env.AddFile(@"C:\Tools\agy.exe");

        var builder = new TargetCommandBuilder(new WindowsCommandShimResolver(env));
        var presets = DefaultConfigFactory.CreateBuiltInPresets();

        var pi = presets.Single(t => t.Id == "pi");
        var piInteractive = builder.Build(
            pi,
            new InvocationPayload(@"D:\Work\demo", [], "hello", "pi", LaunchMode.SendTask, ModelId: "deepseek/deepseek-flash", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "deepseek/deepseek-flash", "--", "hello"], piInteractive.Arguments);

        var piPrint = builder.Build(
            pi,
            new InvocationPayload(@"D:\Work\demo", [], "hello", "pi", LaunchMode.SendTask, ModelId: "deepseek/deepseek-flash", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "--model", "deepseek/deepseek-flash", "--", "hello"], piPrint.Arguments);

        var piOpenOnly = builder.Build(
            pi,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "pi", LaunchMode.OpenAgent, ModelId: "sonnet:high", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "sonnet:high"], piOpenOnly.Arguments);

        var omp = presets.Single(t => t.Id == "omp");
        var ompInteractive = builder.Build(
            omp,
            new InvocationPayload(@"D:\Work\demo", [], "refactor", "omp", LaunchMode.SendTask, ModelId: "ollama/maternion/mimo:9b", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "ollama/maternion/mimo:9b", "--", "refactor"], ompInteractive.Arguments);

        var ompPrint = builder.Build(
            omp,
            new InvocationPayload(@"D:\Work\demo", [], "refactor", "omp", LaunchMode.SendTask, ModelId: "opus", CliLaunchModeId: "print"));
        Assert.Equal(["--print", "--model", "opus", "--", "refactor"], ompPrint.Arguments);

        var agy = presets.Single(t => t.Id == "antigravity");
        var agyInteractive = builder.Build(
            agy,
            new InvocationPayload(@"D:\Work\demo", [], "fix bug", "antigravity", LaunchMode.SendTask, ModelId: "gemini-4-neon-high", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "gemini-4-neon-high", "--prompt-interactive", "fix bug"], agyInteractive.Arguments);

        var agyPrint = builder.Build(
            agy,
            new InvocationPayload(@"D:\Work\demo", [], "fix bug", "antigravity", LaunchMode.SendTask, ModelId: "claude-opus-5-5-high", CliLaunchModeId: "print"));
        Assert.Equal(["--model", "claude-opus-5-5-high", "--print", "fix bug"], agyPrint.Arguments);

        var agyOpenOnly = builder.Build(
            agy,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "antigravity", LaunchMode.OpenAgent, ModelId: "gemini-4-neon-high", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "gemini-4-neon-high"], agyOpenOnly.Arguments);

        env.AddFile(@"C:\Tools\codex.exe");
        env.AddFile(@"C:\Tools\claude.exe");

        var codex = presets.Single(t => t.Id == "codex");
        var codexInteractive = builder.Build(
            codex,
            new InvocationPayload(@"D:\Work\demo", [], "review diff", "codex", LaunchMode.SendTask, ModelId: "gpt-6.1-sol", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "gpt-6.1-sol", "--", "review diff"], codexInteractive.Arguments);

        var codexExec = builder.Build(
            codex,
            new InvocationPayload(@"D:\Work\demo", [], "review diff", "codex", LaunchMode.SendTask, ModelId: "gpt-6.1-sol", CliLaunchModeId: "exec"));
        Assert.Equal(["exec", "--skip-git-repo-check", "--model", "gpt-6.1-sol", "--", "review diff"], codexExec.Arguments);

        var codexOpenOnly = builder.Build(
            codex,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "codex", LaunchMode.OpenAgent, ModelId: "gpt-6.1-sol", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "gpt-6.1-sol"], codexOpenOnly.Arguments);

        var claude = presets.Single(t => t.Id == "claude");
        var claudeInteractive = builder.Build(
            claude,
            new InvocationPayload(@"D:\Work\demo", [], "refactor", "claude", LaunchMode.SendTask, ModelId: "opus", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "opus", "--", "refactor"], claudeInteractive.Arguments);

        var claudePrint = builder.Build(
            claude,
            new InvocationPayload(@"D:\Work\demo", [], "refactor", "claude", LaunchMode.SendTask, ModelId: "sonnet[1m]", CliLaunchModeId: "print"));
        Assert.Equal(["-p", "--model", "sonnet[1m]", "--", "refactor"], claudePrint.Arguments);

        var claudeOpenOnly = builder.Build(
            claude,
            new InvocationPayload(@"D:\Work\demo", [], "ignored", "claude", LaunchMode.OpenAgent, ModelId: "haiku", CliLaunchModeId: "interactive"));
        Assert.Equal(["--model", "haiku"], claudeOpenOnly.Arguments);
    }

    [Fact]
    public void EnvironmentPathMerger_MergesAndDeduplicatesCaseInsensitively()
    {
        var merged = EnvironmentPathMerger.Merge(
            @"C:\Windows\System32; C:\Tools\ ;""D:\Apps\Bin""",
            @"c:\tools;C:\Users\demo\.local\bin;;",
            @"D:\Apps\Bin\;C:\Custom\Extra");

        Assert.Equal(
            @"C:\Windows\System32;C:\Tools\;D:\Apps\Bin;C:\Users\demo\.local\bin;C:\Custom\Extra",
            merged);
    }
}
