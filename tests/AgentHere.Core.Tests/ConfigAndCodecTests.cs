using System.Globalization;
using System.Xml.Linq;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Core.Execution;
using AgentHere.Core.Localization;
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
    public void ConfigStore_ShortcutsPersistOnlyCanonicalOverrides()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));
        store.SaveSettings(new AppSettings
        {
            LauncherShortcuts = new Dictionary<string, string>
            {
                ["cycleTarget"] = "Shift + control + oem3",
                ["cycleLaunchMode"] = "Alt+L",
                ["globalHotkey"] = "Alt+B",
            },
        });

        var settings = store.Load().Settings;
        Assert.Single(settings.LauncherShortcuts!);
        Assert.Equal("Ctrl+Shift+`", settings.LauncherShortcuts!["cycleTarget"]);
        var bindings = LauncherShortcutMap.Resolve(settings);
        Assert.Equal("Ctrl + Shift + `", bindings["cycleTarget"].DisplayString);
        Assert.Null(LauncherShortcutMap.Match(bindings, HotkeyModifiers.Alt, 'T'));
        store.SaveSettings(settings with { LauncherShortcuts = new Dictionary<string, string> { ["cycleTarget"] = "Alt+T" } });
        Assert.DoesNotContain("launcherShortcuts", File.ReadAllText(store.SettingsPath));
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
        Assert.Equal(AppLanguageModes.System, loaded.Settings.Language);
        Assert.Equal(NonInteractiveExitBehaviors.AlwaysHold, loaded.Settings.NonInteractiveExitBehavior);
    }

    [Fact]
    public void AppLanguageModes_NormalizesAndResolvesSystemCulture()
    {
        Assert.Equal(AppLanguageModes.System, AppLanguageModes.Normalize(null));
        Assert.Equal(AppLanguageModes.System, AppLanguageModes.Normalize("system"));
        Assert.Equal(AppLanguageModes.System, AppLanguageModes.Normalize("fr-FR"));
        Assert.Equal(AppLanguageModes.ZhCn, AppLanguageModes.Normalize("zh"));
        Assert.Equal(AppLanguageModes.ZhCn, AppLanguageModes.Normalize("zh-CN"));
        Assert.Equal(AppLanguageModes.ZhCn, AppLanguageModes.Normalize("zh-Hans"));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.Normalize("en"));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.Normalize("en-US"));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.Normalize("en-GB"));

        Assert.Equal(AppLanguageModes.ZhCn, AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.System, new CultureInfo("zh-CN")));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.System, new CultureInfo("en-US")));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.System, new CultureInfo("ja-JP")));
        Assert.Equal(AppLanguageModes.EnUs, AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.EnUs, new CultureInfo("zh-CN")));
        Assert.Equal(AppLanguageModes.ZhCn, AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.ZhCn, new CultureInfo("en-US")));
    }

    [Fact]
    public void ConfigStore_PersistsLanguageLocalizesBuiltInPresetsAndUsesEnglishDefaultTemplates()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\pi.exe");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env));
        var enSaved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                Language = AppLanguageModes.EnUs,
            });

        Assert.Equal(AppLanguageModes.EnUs, enSaved.Settings.Language);
        var enPi = enSaved.BuiltInPresets.Single(p => p.Preset.Id == "pi").Preset;
        Assert.Equal("Lightweight terminal coding agent", enPi.Description);
        Assert.Equal("Interactive", enPi.LaunchModes[0].Label);
        Assert.Equal(["/resize", "/convert", "/rename", "/compress", "/script", "/explain"], enSaved.Templates.Select(t => t.Trigger).ToArray());

        var zhSaved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            enSaved.Settings with { Language = AppLanguageModes.ZhCn });

        Assert.Equal(AppLanguageModes.ZhCn, zhSaved.Settings.Language);
        var zhPi = zhSaved.BuiltInPresets.Single(p => p.Preset.Id == "pi").Preset;
        Assert.Equal("轻量终端编程代理", zhPi.Description);
        Assert.Equal("交互", zhPi.LaunchModes[0].Label);
        Assert.Equal(["/resize", "/convert", "/rename", "/compress", "/script", "/explain"], zhSaved.Templates.Select(t => t.Trigger).ToArray());
    }

    [Fact]
    public void CoreStrings_SwitchesBetweenChineseAndEnglish()
    {
        var previous = CoreStrings.CurrentLanguage;
        try
        {
            CoreStrings.CurrentLanguage = AppLanguageModes.ZhCn;
            Assert.True(CoreStrings.IsChinese);
            Assert.Contains("工作目录", CoreStrings.WorkingDirectoryEmpty);

            CoreStrings.CurrentLanguage = AppLanguageModes.EnUs;
            Assert.False(CoreStrings.IsChinese);
            Assert.Contains("Working directory", CoreStrings.WorkingDirectoryEmpty);
        }
        finally
        {
            CoreStrings.CurrentLanguage = previous;
        }
    }

    [Fact]
    public void DefaultTemplates_LocalizeByLanguage()
    {
        var zhTemplates = DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.ZhCn);
        var enTemplates = DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.EnUs);

        Assert.Equal(["/resize", "/convert", "/rename", "/compress", "/script", "/explain"], zhTemplates.Select(t => t.Trigger).ToArray());
        Assert.Equal(["/resize", "/convert", "/rename", "/compress", "/script", "/explain"], enTemplates.Select(t => t.Trigger).ToArray());

        Assert.Equal("批量缩放", zhTemplates[0].Title);
        Assert.Contains("保留原图", zhTemplates[0].Template);
        Assert.Equal("Resize images", enTemplates[0].Title);
        Assert.Contains("Keep the originals", enTemplates[0].Template);

        Assert.All(zhTemplates.Concat(enTemplates), template =>
        {
            Assert.Contains("{{input}}", template.Template);
            Assert.Contains("{{files}}", template.Template);
        });
    }

    [Fact]
    public void LocalizationDictionaries_HaveExactKeyParity()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var zhPath = Path.Combine(repoRoot, "src", "AgentHere.Desktop", "Localization", "Strings.zh-CN.xaml");
        var enPath = Path.Combine(repoRoot, "src", "AgentHere.Desktop", "Localization", "Strings.en-US.xaml");

        Assert.True(File.Exists(zhPath), $"Missing {zhPath}");
        Assert.True(File.Exists(enPath), $"Missing {enPath}");

        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        var zhKeys = XDocument.Load(zhPath).Root!.Elements()
            .Select(e => e.Attribute(xNs + "Key")?.Value)
            .Where(k => !string.IsNullOrEmpty(k))
            .Cast<string>()
            .ToHashSet(StringComparer.Ordinal);
        var enKeys = XDocument.Load(enPath).Root!.Elements()
            .Select(e => e.Attribute(xNs + "Key")?.Value)
            .Where(k => !string.IsNullOrEmpty(k))
            .Cast<string>()
            .ToHashSet(StringComparer.Ordinal);

        Assert.Empty(zhKeys.Except(enKeys));
        Assert.Empty(enKeys.Except(zhKeys));
        Assert.NotEmpty(zhKeys);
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
    public void ConfigStore_PersistsAndNormalizesTerminalWindowBehaviorAndLauncherPlacement()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));

        var defaults = store.Load();
        Assert.Equal(LauncherPlacementModes.CursorAbove, defaults.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu));
        Assert.Equal(LauncherPlacementModes.AnchorCenter, defaults.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch));

        var saved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                TerminalWindowBehavior = TerminalWindowBehaviors.NewWindow,
                ContextMenuPlacementMode = LauncherPlacementModes.CursorBelow,
                QuickLaunchPlacementMode = LauncherPlacementModes.PrimaryCenter,
            });
        Assert.Equal(TerminalWindowBehaviors.NewWindow, saved.Settings.TerminalWindowBehavior);
        Assert.Equal(LauncherPlacementModes.CursorBelow, saved.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu));
        Assert.Equal(LauncherPlacementModes.PrimaryCenter, saved.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch));

        var savedSplit = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                TerminalWindowBehavior = TerminalWindowBehaviors.SplitPane,
                ContextMenuPlacementMode = LauncherPlacementModes.CursorAbove,
            });
        Assert.Equal(TerminalWindowBehaviors.SplitPane, savedSplit.Settings.TerminalWindowBehavior);
        Assert.Equal(LauncherPlacementModes.CursorAbove, savedSplit.Settings.ContextMenuPlacementMode);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """
            {
              "terminalWindowBehavior": "unknown-mode",
              "contextMenuPlacementMode": "near-cursor",
              "quickLaunchPlacementMode": "CURSOR-BELOW"
            }
            """);
        var normalized = store.Load();
        Assert.Equal(TerminalWindowBehaviors.NewTab, normalized.Settings.TerminalWindowBehavior);
        Assert.Equal(LauncherPlacementModes.CursorAbove, normalized.Settings.ContextMenuPlacementMode);
        Assert.Equal(LauncherPlacementModes.CursorBelow, normalized.Settings.QuickLaunchPlacementMode);
    }

    [Fact]
    public void ConfigStore_MigratesLegacyLauncherPlacementToBothEntries()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));
        var settingsPath = Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName);
        Directory.CreateDirectory(_tempDir);

        File.WriteAllText(settingsPath, """{ "launcherPlacementMode": "anchor-center" }""");
        var legacy = store.Load();
        Assert.Equal(LauncherPlacementModes.AnchorCenter, legacy.Settings.ContextMenuPlacementMode);
        Assert.Equal(LauncherPlacementModes.AnchorCenter, legacy.Settings.QuickLaunchPlacementMode);
        Assert.Null(legacy.Settings.LauncherPlacementMode);

        File.WriteAllText(
            settingsPath,
            """
            {
              "launcherPlacementMode": "cursor-above",
              "quickLaunchPlacementMode": "primary-center"
            }
            """);
        var mixed = store.Load();
        Assert.Equal(LauncherPlacementModes.CursorAbove, mixed.Settings.ContextMenuPlacementMode);
        Assert.Equal(LauncherPlacementModes.PrimaryCenter, mixed.Settings.QuickLaunchPlacementMode);

        store.SaveAll(DefaultConfigFactory.CreateDefaultTemplates(), mixed.Settings);
        var savedJson = File.ReadAllText(settingsPath);
        Assert.DoesNotContain("launcherPlacementMode", savedJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"contextMenuPlacementMode\": \"cursor-above\"", savedJson, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigStore_PersistsAndNormalizesLauncherAppearanceSettings()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));

        var defaults = store.Load();
        Assert.Equal(LauncherWidthModes.Standard, defaults.Settings.LauncherWidth);
        Assert.Equal(UiScaleLevels.Default, defaults.Settings.UiScale);
        Assert.Equal(100, defaults.Settings.LauncherBackgroundOpacity);

        var saved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                LauncherWidth = LauncherWidthModes.ExtraWide,
                UiScale = 125,
                LauncherBackgroundOpacity = 85,
            });
        Assert.Equal(LauncherWidthModes.ExtraWide, saved.Settings.LauncherWidth);
        Assert.Equal(125, saved.Settings.UiScale);
        Assert.Equal(85, saved.Settings.LauncherBackgroundOpacity);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """
            {
              "launcherWidth": "WIDE",
              "uiScale": 400,
              "launcherBackgroundOpacity": 12
            }
            """);
        var normalized = store.Load();
        Assert.Equal(LauncherWidthModes.Wide, normalized.Settings.LauncherWidth);
        Assert.Equal(UiScaleLevels.Maximum, normalized.Settings.UiScale);
        Assert.Equal(LauncherBackgroundOpacityLevels.Minimum, normalized.Settings.LauncherBackgroundOpacity);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """{ "launcherBackgroundOpacity": 250 }""");
        Assert.Equal(LauncherBackgroundOpacityLevels.Maximum, store.Load().Settings.LauncherBackgroundOpacity);
    }

    [Theory]
    [InlineData(LauncherWidthModes.Compact, 576)]
    [InlineData(LauncherWidthModes.Standard, 648)]
    [InlineData(LauncherWidthModes.Wide, 760)]
    [InlineData(LauncherWidthModes.ExtraWide, 880)]
    [InlineData("unknown", 648)]
    [InlineData(null, 648)]
    public void LauncherWidthModes_MapToWindowWidth(string? mode, double expected) =>
        Assert.Equal(expected, LauncherWidthModes.GetWindowWidth(mode));

    [Theory]
    [InlineData(90, 0.9)]
    [InlineData(100, 1.0)]
    [InlineData(110, 1.1)]
    [InlineData(125, 1.25)]
    [InlineData(150, 1.5)]
    [InlineData(115, 1.1)]
    [InlineData(120, 1.25)]
    [InlineData(0, 0.9)]
    [InlineData(400, 1.5)]
    public void UiScaleLevels_SnapToOptionAndMapToScale(int percent, double expected) =>
        Assert.Equal(expected, UiScaleLevels.GetScale(percent), precision: 6);

    [Theory]
    [InlineData(100, 100)]
    [InlineData(93, 95)]
    [InlineData(87, 85)]
    [InlineData(76, 80)]
    [InlineData(74, 70)]
    [InlineData(10, 70)]
    public void LauncherBackgroundOpacityLevels_SnapToNearestOption(int value, int expected) =>
        Assert.Equal(expected, LauncherBackgroundOpacityLevels.SnapToOption(value));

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
        Assert.Null(decoded.TotalSelectedCount);
    }

    [Fact]
    public void ActivationCodec_RoundTripsTotalSelectedCountAndRejectsNegative()
    {
        var request = new ExplorerActivationRequest(
            ProtocolVersion: 1,
            RequestId: Guid.NewGuid(),
            WorkingDirectory: @"D:\Projects\demo",
            SelectedPaths: [@"D:\Projects\demo\a.txt"],
            CursorPosition: null,
            ExplorerWindowHandle: 0,
            InvocationKind: "Selection",
            Timestamp: DateTimeOffset.UtcNow,
            TotalSelectedCount: 85);

        var bytes = ExplorerActivationCodec.Serialize(request);
        var decoded = ExplorerActivationCodec.Deserialize(bytes);

        Assert.Equal(85, decoded.TotalSelectedCount);

        var invalid = request with { TotalSelectedCount = -1 };
        Assert.Throws<InvalidDataException>(() => ExplorerActivationValidator.Normalize(invalid));
    }

    [Fact]
    public void ContextMenuTitle_NormalizesAndPersists()
    {
        Assert.Null(AppSettings.NormalizeContextMenuTitle(null));
        Assert.Null(AppSettings.NormalizeContextMenuTitle("   "));
        Assert.Equal("问问 AI", AppSettings.NormalizeContextMenuTitle("  问问 AI  "));
        Assert.Equal(64, AppSettings.NormalizeContextMenuTitle(new string('A', 80))!.Length);

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));
        var saved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                ContextMenuTitle = "问问 AI",
            });

        Assert.Equal("问问 AI", saved.Settings.ContextMenuTitle);
    }

    [Fact]
    public void ConfigStore_PersistsAndNormalizesQuickLaunchAndHotkeySettings()
    {
        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(new FakeEnv()));

        var saved = store.SaveAll(
            DefaultConfigFactory.CreateDefaultTemplates(),
            DefaultConfigFactory.CreateDefaultSettings() with
            {
                GlobalHotkeyEnabled = true,
                GlobalHotkeyGesture = "ctrl+alt+a",
                QuickLaunchDefaultDirectory = @"D:\Projects\demo\",
                LastQuickLaunchTargetId = "  codex  ",
                ExplorerDefaultTargetId = "pi",
                QuickLaunchDefaultTargetId = "claude",
                CaptureSelectionOnHotkey = false,
                AllowClipboardFallbackOnHotkey = true,
                CaptureFileSelectionOnHotkey = false,
            });

        Assert.True(saved.Settings.GlobalHotkeyEnabled);
        Assert.Equal("Ctrl+Alt+A", saved.Settings.GlobalHotkeyGesture);
        Assert.Equal(@"D:\Projects\demo", saved.Settings.QuickLaunchDefaultDirectory);
        Assert.Equal("codex", saved.Settings.LastQuickLaunchTargetId);
        Assert.Equal("pi", saved.Settings.ExplorerDefaultTargetId);
        Assert.Equal("claude", saved.Settings.QuickLaunchDefaultTargetId);
        Assert.False(saved.Settings.CaptureSelectionOnHotkey);
        Assert.True(saved.Settings.AllowClipboardFallbackOnHotkey);
        Assert.False(saved.Settings.CaptureFileSelectionOnHotkey);
        Assert.True(DefaultConfigFactory.CreateDefaultSettings().CaptureFileSelectionOnHotkey);

        File.WriteAllText(
            Path.Combine(_tempDir, LauncherConfigStore.SettingsFileName),
            """
            {
              "globalHotkeyEnabled": true,
              "globalHotkeyGesture": "Shift+A"
            }
            """);

        var normalized = store.Load();
        Assert.Equal(AppSettings.DefaultGlobalHotkeyGesture, normalized.Settings.GlobalHotkeyGesture);
        Assert.True(normalized.Settings.CaptureFileSelectionOnHotkey);
    }

    [Fact]
    public void DiagnosticsHelpers_NormalizeVersionAndSanitizeUserPaths()
    {
        Assert.Equal("1.2.3", AppVersionHelper.NormalizeInformationalVersion("v1.2.3+abcdef123"));
        Assert.Equal("0.1.0", AppVersionHelper.NormalizeInformationalVersion("0.1.0"));

        var sanitized = DiagnosticsSanitizer.SanitizePath(
            @"C:\Users\alice\AppData\Local\AgentHere\logs\launch-errors.log",
            userProfilePath: @"C:\Users\alice\",
            userName: "alice");
        Assert.Equal(@"%USERPROFILE%\AppData\Local\AgentHere\logs\launch-errors.log", sanitized);

        var fallbackUserSanitized = DiagnosticsSanitizer.SanitizePath(
            @"D:\Mirror\Users\alice\temp.txt",
            userProfilePath: @"C:\Users\alice",
            userName: "alice");
        Assert.Equal(@"D:\Mirror\Users\%USERNAME%\temp.txt", fallbackUserSanitized);
    }

    [Fact]
    public void ReleaseVersionComparer_ParsesAndComparesSemVer()
    {
        Assert.True(ReleaseVersionComparer.IsNewerVersion("1.0.0", "0.1.0"));
        Assert.True(ReleaseVersionComparer.IsNewerVersion("v1.0.1", "1.0.0"));
        Assert.True(ReleaseVersionComparer.IsNewerVersion("1.0.0", "1.0.0-beta.1"));
        Assert.False(ReleaseVersionComparer.IsNewerVersion("1.0.0-rc.1", "1.0.0"));
        Assert.False(ReleaseVersionComparer.IsNewerVersion("0.1.0", "0.1.0"));

        const string json = """
            {
              "tag_name": "v1.2.0",
              "html_url": "https://github.com/Theochenxiyuan/AgentHere/releases/tag/v1.2.0",
              "draft": false,
              "prerelease": false
            }
            """;
        var result = ReleaseVersionComparer.ParseLatestReleaseJson(json, "0.1.0");
        Assert.True(result.HasUpdate);
        Assert.Equal("0.1.0", result.CurrentVersion);
        Assert.Equal("1.2.0", result.LatestVersion);
        Assert.Equal("https://github.com/Theochenxiyuan/AgentHere/releases/tag/v1.2.0", result.ReleaseUrl);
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
