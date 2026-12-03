using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class DesktopDeepLinkTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        "AgentHere.Tests",
        Guid.NewGuid().ToString("N"));

    private sealed class FakeEnv : ICommandEnvironment
    {
        private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _env = new(StringComparer.OrdinalIgnoreCase);

        public void AddFile(string path) => _files.Add(Path.GetFullPath(path));
        public void SetEnv(string key, string value) => _env[key] = value;
        public bool FileExists(string path) => _files.Contains(Path.GetFullPath(path));
        public string ReadAllText(string path) => string.Empty;
        public string? GetEnvironmentVariable(string name) => _env.TryGetValue(name, out var v) ? v : null;
    }

    private sealed class FakeMsixProtocolLocator : IProtocolCommandLocator
    {
        private readonly Dictionary<string, string?> _commands = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _msixSchemes = new(StringComparer.OrdinalIgnoreCase);

        public void RegisterWin32(string scheme, string command) => _commands[scheme] = command;
        public void RegisterMsix(string scheme) => _msixSchemes.Add(scheme);

        public string? GetProtocolCommand(string scheme) =>
            _commands.TryGetValue(scheme, out var cmd) ? cmd : null;

        public bool IsProtocolRegistered(string scheme) =>
            !string.IsNullOrWhiteSpace(GetProtocolCommand(scheme)) || _msixSchemes.Contains(scheme);
    }

    [Fact]
    public void DesktopDeepLinkBuilder_BuildsClaudeDesktopUriWithAndWithoutPrompt()
    {
        var claude = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "claude-desktop");

        Assert.True(claude.IsDesktopApp);
        Assert.False(claude.LaunchCapabilities.SupportsAutoSend);
        Assert.True(claude.LaunchCapabilities.SupportsPrefillOnOpen);
        Assert.False(claude.LaunchCapabilities.SupportsModelSelection);
        Assert.True(claude.LaunchCapabilities.SupportsOpenAgent);

        var withPrompt = DesktopDeepLinkBuilder.Build(
            claude,
            new InvocationPayload(
                Cwd: @"D:\Work\my repo\",
                SelectedPaths: [@"D:\Work\my repo\src\App.cs"],
                Prompt: "解释这个文件",
                TargetId: "claude-desktop",
                Mode: LaunchMode.OpenAgent));

        Assert.Equal(@"D:\Work\my repo", withPrompt.NormalizedDirectory);
        Assert.True(withPrompt.HasPrefillPrompt);
        Assert.StartsWith("claude://code/new?q=", withPrompt.DeepLinkUri, StringComparison.Ordinal);
        Assert.Contains($"&folder={Uri.EscapeDataString(@"D:\Work\my repo")}", withPrompt.DeepLinkUri, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString(@"src\App.cs"), withPrompt.DeepLinkUri, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("解释这个文件"), withPrompt.DeepLinkUri, StringComparison.Ordinal);

        var emptyPrompt = DesktopDeepLinkBuilder.Build(
            claude,
            new InvocationPayload(
                Cwd: @"D:\Work\my repo",
                SelectedPaths: [],
                Prompt: "   ",
                TargetId: "claude-desktop",
                Mode: LaunchMode.OpenAgent));

        Assert.False(emptyPrompt.HasPrefillPrompt);
        Assert.Equal($"claude://code/new?folder={Uri.EscapeDataString(@"D:\Work\my repo")}", emptyPrompt.DeepLinkUri);
    }

    [Fact]
    public void DesktopDeepLinkBuilder_BuildsChatGptCodexUriWithAndWithoutPrompt()
    {
        var chatGpt = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "chatgpt-desktop");

        Assert.True(chatGpt.IsDesktopApp);
        Assert.Equal("ChatGPT (Codex)", chatGpt.DisplayName);
        Assert.Equal("codex", chatGpt.ProtocolScheme);
        Assert.False(chatGpt.LaunchCapabilities.SupportsAutoSend);
        Assert.True(chatGpt.LaunchCapabilities.SupportsPrefillOnOpen);
        Assert.False(chatGpt.LaunchCapabilities.SupportsModelSelection);
        Assert.True(chatGpt.LaunchCapabilities.SupportsOpenAgent);

        var withPrompt = DesktopDeepLinkBuilder.Build(
            chatGpt,
            new InvocationPayload(
                Cwd: @"C:\Projects\demo",
                SelectedPaths: [],
                Prompt: "Fix failing tests",
                TargetId: "chatgpt-desktop",
                Mode: LaunchMode.OpenAgent));

        Assert.True(withPrompt.HasPrefillPrompt);
        Assert.Equal(
            $"codex://new?prompt={Uri.EscapeDataString("Fix failing tests")}&path={Uri.EscapeDataString(@"C:\Projects\demo")}",
            withPrompt.DeepLinkUri);

        var emptyPrompt = DesktopDeepLinkBuilder.Build(
            chatGpt,
            new InvocationPayload(
                Cwd: @"C:\Projects\demo",
                SelectedPaths: [],
                Prompt: string.Empty,
                TargetId: "chatgpt-desktop",
                Mode: LaunchMode.OpenAgent));

        Assert.False(emptyPrompt.HasPrefillPrompt);
        Assert.Equal($"codex://new?path={Uri.EscapeDataString(@"C:\Projects\demo")}", emptyPrompt.DeepLinkUri);
    }

    [Fact]
    public void DesktopDeepLinkBuilder_RejectsUncAndRelativePaths()
    {
        var claude = DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "claude-desktop");

        var uncEx = Assert.Throws<InvalidOperationException>(() =>
            DesktopDeepLinkBuilder.Build(claude, new InvocationPayload(@"\\server\share\repo", [], "hi", "claude-desktop")));
        Assert.Contains("Claude Desktop", uncEx.Message, StringComparison.Ordinal);

        var relEx = Assert.Throws<InvalidOperationException>(() =>
            DesktopDeepLinkBuilder.Build(claude, new InvocationPayload(@"relative\repo", [], "hi", "claude-desktop")));
        Assert.Contains("Claude Desktop", relEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TargetProber_DetectsMsixProtocolWithoutWin32ShellCommandAndWindowsAppsAlias()
    {
        var presets = DefaultConfigFactory.CreateBuiltInPresets();
        var claude = presets.Single(t => t.Id == "claude-desktop");
        var chatGpt = presets.Single(t => t.Id == "chatgpt-desktop");

        var env = new FakeEnv();
        env.SetEnv("LOCALAPPDATA", @"C:\Users\demo\AppData\Local");
        var claudeAlias = @"C:\Users\demo\AppData\Local\Microsoft\WindowsApps\claude-desktop.exe";
        env.AddFile(claudeAlias);

        var locator = new FakeMsixProtocolLocator();
        locator.RegisterMsix("claude");
        locator.RegisterMsix("codex");

        var prober = new TargetProber(new WindowsCommandShimResolver(env), env, locator);

        var claudeProbe = prober.Probe(claude);
        Assert.True(claudeProbe.Found);
        Assert.Equal(claudeAlias, claudeProbe.LocatedPath);
        Assert.True(prober.HasRegisteredProtocol(claude));

        // ChatGPT (Codex) registered via MSIX URL Protocol without a known exe path
        var chatGptProbe = prober.Probe(chatGpt);
        Assert.True(chatGptProbe.Found);
        Assert.Null(chatGptProbe.LocatedPath);
        Assert.True(prober.HasRegisteredProtocol(chatGpt));

        // ConfigStore auto-enables both on first run
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env), locator);
        var snapshot = store.Load();
        Assert.Equal(["chatgpt-desktop", "claude-desktop"], snapshot.Targets.Select(t => t.Id).ToArray());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
