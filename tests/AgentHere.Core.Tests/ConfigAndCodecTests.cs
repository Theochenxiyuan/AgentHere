using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ConfigAndCodecTests : IDisposable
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

    [Fact]
    public void ConfigStore_AutoDetectsInstalledPresetsOnFirstRun()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");
        env.AddFile(@"C:\Tools\codex.exe");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var snapshot = store.Load();

        Assert.Empty(snapshot.Warnings);
        Assert.Equal(["pi", "codex"], snapshot.Targets.Select(t => t.Id).ToArray());
        Assert.Contains(snapshot.BuiltInPresets, p => p.Preset.Id == "pi" && p.IsDetected && p.Enabled);
        Assert.Contains(snapshot.BuiltInPresets, p => p.Preset.Id == "codex" && p.IsDetected && p.Enabled);
        Assert.Contains(snapshot.BuiltInPresets, p => p.Preset.Id == "claude" && !p.IsDetected && !p.Enabled);
    }

    [Fact]
    public void ConfigStore_FallsBackToPiAndOpenCodeWhenNoCliInstalled()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\EmptyTools");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var snapshot = store.Load();

        Assert.Empty(snapshot.Warnings);
        Assert.Equal(["pi", "opencode"], snapshot.Targets.Select(t => t.Id).ToArray());
    }

    [Fact]
    public void ConfigStore_SaveAll_PersistsPresetEnableOrderOverrideExtraArgsAndTemplates()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode2.exe");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var settings = new AppSettings
        {
            LastTargetId = "opencode",
            ShowTrayIcon = false,
            AutoStart = true,
            HideOnDeactivate = false,
            ThemeMode = AppThemeModes.Light,
            Presets = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["opencode"] = new()
                {
                    Enabled = true,
                    Order = 0,
                    ExecutableOverride = "opencode2",
                    ExtraArgs = ["--auto"],
                },
                ["pi"] = new()
                {
                    Enabled = false,
                    Order = 1,
                },
                ["codex"] = new()
                {
                    Enabled = true,
                    Order = 2,
                },
                ["claude"] = new() { Enabled = false, Order = 3 },
                ["antigravity"] = new() { Enabled = false, Order = 4 },
            },
        };
        var templates = new[]
        {
            new PromptTemplate
            {
                Trigger = "/review",
                Title = "Code Review",
                Description = "Review changed files",
                Template = "Review:\n{{files}}\n{{input}}",
            },
        };

        var loaded = store.SaveAll(templates, settings);

        Assert.Empty(loaded.Warnings);
        Assert.Equal(["opencode", "codex"], loaded.Targets.Select(t => t.Id).ToArray());
        Assert.Equal("opencode2", loaded.Targets[0].Executable);
        Assert.Equal(["--auto"], loaded.Targets[0].ExtraArgs);
        Assert.Single(loaded.Templates);
        Assert.Equal("/review", loaded.Templates[0].Trigger);
        Assert.True(loaded.Settings.AutoStart);
        Assert.False(loaded.Settings.ShowTrayIcon);
        Assert.False(loaded.Settings.HideOnDeactivate);
        Assert.Equal(AppThemeModes.Light, loaded.Settings.ThemeMode);
    }

    [Fact]
    public void ConfigStore_PersistsAndValidatesLastLaunchModeId()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");
        env.AddFile(@"C:\Tools\pi.exe");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var settings = new AppSettings
        {
            LastTargetId = "opencode",
            Presets = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["opencode"] = new()
                {
                    Enabled = true,
                    Order = 0,
                    LastLaunchModeId = "mini",
                    Models = [new ModelOption { Id = "deepseek/deepseek-chat" }],
                    LastModelId = "deepseek/deepseek-chat",
                },
                ["pi"] = new()
                {
                    Enabled = true,
                    Order = 1,
                    LastLaunchModeId = "non-existent-mode",
                },
            },
        };

        var loaded = store.SaveAll(DefaultConfigFactory.CreateDefaultTemplates(), settings);

        var openCode = loaded.Targets.Single(t => t.Id == "opencode");
        Assert.Equal("mini", openCode.LastLaunchModeId);
        Assert.Equal("mini", openCode.ResolveLaunchMode()?.Id);
        Assert.Single(openCode.Models);
        Assert.Equal("deepseek/deepseek-chat", openCode.LastModelId);

        var pi = loaded.Targets.Single(t => t.Id == "pi");
        Assert.Null(pi.LastLaunchModeId);
        Assert.Equal("interactive", pi.ResolveLaunchMode()?.Id);
    }

    [Fact]
    public void ConfigStore_NormalizesUnknownOrMissingThemeModeToSystem()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """
            {
              "showTrayIcon": true,
              "themeMode": "neon-rainbow"
            }
            """);

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));
        var loaded = store.Load();

        Assert.Equal(AppThemeModes.System, loaded.Settings.ThemeMode);
        Assert.Equal(NonInteractiveExitBehaviors.AlwaysHold, loaded.Settings.NonInteractiveExitBehavior);
    }

    [Fact]
    public void ConfigStore_PersistsAndNormalizesNonInteractiveExitBehavior()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));

        var savedHoldOnError = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                NonInteractiveExitBehavior = NonInteractiveExitBehaviors.HoldOnError,
            });
        Assert.Equal(NonInteractiveExitBehaviors.HoldOnError, savedHoldOnError.Settings.NonInteractiveExitBehavior);

        var savedAutoClose = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                NonInteractiveExitBehavior = NonInteractiveExitBehaviors.AutoClose,
            });
        Assert.Equal(NonInteractiveExitBehaviors.AutoClose, savedAutoClose.Settings.NonInteractiveExitBehavior);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """
            {
              "nonInteractiveExitBehavior": "invalid-value"
            }
            """);
        var normalized = store.Load();
        Assert.Equal(NonInteractiveExitBehaviors.AlwaysHold, normalized.Settings.NonInteractiveExitBehavior);
    }

    [Fact]
    public void ConfigStore_CustomTargetsEscapeHatch_AppendsAndHandlesCorruptJson()
    {
        Directory.CreateDirectory(_tempDir);
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.CustomTargetsFileName),
            """
            [
              {
                "id": "my-agent",
                "displayName": "My Agent",
                "executable": "my-agent",
                "promptMode": "positional"
              }
            ]
            """);

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var snapshot = store.Load();

        Assert.Empty(snapshot.Warnings);
        Assert.Equal(["pi", "my-agent"], snapshot.Targets.Select(t => t.Id).ToArray());
        Assert.True(snapshot.Targets[1].IsCustom);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.CustomTargetsFileName),
            "{ broken json");
        var degraded = store.Load();
        Assert.NotEmpty(degraded.Warnings);
        Assert.Equal(["pi"], degraded.Targets.Select(t => t.Id).ToArray());
    }

    [Fact]
    public void ActivationCodec_RoundTripsAndDeduplicates()
    {
        var request = new ExplorerActivationRequest(
            ProtocolVersion: 1,
            RequestId: Guid.NewGuid(),
            WorkingDirectory: @"D:\Projects\demo\",
            SelectedPaths:
            [
                @"D:\Projects\demo\a.txt",
                @"D:\Projects\demo\A.TXT",
                @"D:\Projects\demo",
            ],
            CursorPosition: new ScreenPoint(640, 480),
            ExplorerWindowHandle: 12345,
            InvocationKind: "Selection",
            Timestamp: DateTimeOffset.UtcNow);

        var bytes = ExplorerActivationCodec.Serialize(request);
        var decoded = ExplorerActivationCodec.Deserialize(bytes);

        Assert.Equal(@"D:\Projects\demo", decoded.WorkingDirectory);
        Assert.Equal([@"D:\Projects\demo\a.txt"], decoded.SelectedPaths);
        Assert.Equal(640, decoded.CursorPosition?.X);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }
}
