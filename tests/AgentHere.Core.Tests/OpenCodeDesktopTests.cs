using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class OpenCodeDesktopTests : IDisposable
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

    private sealed class FakeProtocolLocator : IProtocolCommandLocator
    {
        private readonly Dictionary<string, string> _commands = new(StringComparer.OrdinalIgnoreCase);

        public void Register(string scheme, string command) => _commands[scheme] = command;

        public string? GetProtocolCommand(string scheme) =>
            _commands.TryGetValue(scheme, out var command) ? command : null;
    }

    private static TargetProfile CreateOpenCodeDesktopTarget() =>
        DefaultConfigFactory.CreateBuiltInPresets().Single(p => p.Id == "opencode-desktop");

    private static TargetProfile CreateOpenChamberTarget() =>
        DefaultConfigFactory.CreateBuiltInPresets().Single(p => p.Id == "openchamber");

    [Fact]
    public void DeepLinkBuilder_EmptyPromptAndNoFiles_UsesOpenProjectRoute()
    {
        var target = CreateOpenCodeDesktopTarget();
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\my app\",
            SelectedPaths: [],
            Prompt: "   ",
            TargetId: target.Id);

        var plan = OpenCodeDesktopDeepLinkBuilder.Build(target, payload);

        Assert.False(plan.UsesNewSessionRoute);
        Assert.Equal(@"D:\Projects\my app", plan.NormalizedDirectory);
        Assert.Equal(string.Empty, plan.ComposedPrompt);
        Assert.StartsWith("opencode://open-project?directory=", plan.DeepLinkUri);

        var uri = new Uri(plan.DeepLinkUri);
        Assert.Equal("open-project", uri.Host);
        Assert.Equal(@"D:\Projects\my app", ExtractQueryParam(uri, "directory"));
        Assert.Null(ExtractQueryParam(uri, "prompt"));
    }

    [Fact]
    public void DeepLinkBuilder_WithPromptAndSpecialChars_UsesNewSessionRouteAndRoundTrips()
    {
        var target = CreateOpenCodeDesktopTarget();
        var rawPrompt = "排查 a&b=1 #tag ?\n第二行指令";
        var payload = new InvocationPayload(
            Cwd: @"D:\Projects\demo",
            SelectedPaths: [@"D:\Projects\demo\src\App.cs"],
            Prompt: rawPrompt,
            TargetId: target.Id);

        var plan = OpenCodeDesktopDeepLinkBuilder.Build(target, payload);

        Assert.True(plan.UsesNewSessionRoute);
        Assert.StartsWith("opencode://new-session?directory=", plan.DeepLinkUri);

        var uri = new Uri(plan.DeepLinkUri);
        Assert.Equal("new-session", uri.Host);
        Assert.Equal(@"D:\Projects\demo", ExtractQueryParam(uri, "directory"));
        Assert.Equal(
            "Selected paths (relative to current directory):\n- src\\App.cs\n\n" + rawPrompt,
            ExtractQueryParam(uri, "prompt"));
    }

    [Fact]
    public void DeepLinkBuilder_DriveRootPreservesTrailingBackslash()
    {
        var target = CreateOpenCodeDesktopTarget();
        var payload = new InvocationPayload(@"D:\", [], string.Empty, target.Id);

        var plan = OpenCodeDesktopDeepLinkBuilder.Build(target, payload);

        Assert.Equal(@"D:\", plan.NormalizedDirectory);
    }

    [Fact]
    public void DeepLinkBuilder_RejectsUncSharePath()
    {
        var target = CreateOpenCodeDesktopTarget();
        var payload = new InvocationPayload(@"\\fileserver\share\repo", [], "hello", target.Id);

        Assert.Throws<InvalidOperationException>(() => OpenCodeDesktopDeepLinkBuilder.Build(target, payload));
    }

    [Theory]
    [InlineData(@"""C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe"" ""%1""", @"C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe")]
    [InlineData(@"C:\Program Files\OpenCode\OpenCode.exe %1", @"C:\Program Files\OpenCode\OpenCode.exe")]
    [InlineData("", null)]
    public void TargetProber_ExtractsExecutableFromShellCommand(string commandLine, string? expected)
    {
        var actual = TargetProber.TryExtractExecutableFromShellCommand(commandLine);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void TargetProber_DetectsOpenCodeDesktopFromProtocolRegistry()
    {
        var exePath = @"C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe";
        var env = new FakeEnv();
        env.AddFile(exePath);

        var locator = new FakeProtocolLocator();
        locator.Register("opencode", $"\"{exePath}\" \"%1\"");

        var prober = new TargetProber(new WindowsCommandShimResolver(env), env, locator);
        var target = CreateOpenCodeDesktopTarget();

        var result = prober.Probe(target);

        Assert.True(result.Found);
        Assert.Equal(Path.GetFullPath(exePath), result.LocatedPath);
        Assert.True(prober.HasRegisteredProtocol(target));
    }

    [Theory]
    [InlineData(@"ai.opencode.desktop\opencode-desktop.exe")]
    [InlineData(@"ai.opencode.desktop\OpenCode.exe")]
    [InlineData(@"@opencode-aidesktop\OpenCode.exe")]
    [InlineData(@"OpenCode\OpenCode.exe")]
    public void TargetProber_DetectsOpenCodeDesktopFromLocalAppDataFallback(string relativePath)
    {
        const string localAppData = @"C:\Users\demo\AppData\Local";
        var exePath = Path.Combine(localAppData, "Programs", relativePath);
        var env = new FakeEnv();
        env.SetEnv("LOCALAPPDATA", localAppData);
        env.AddFile(exePath);

        var prober = new TargetProber(new WindowsCommandShimResolver(env), env, NullProtocolCommandLocator.Instance);
        var target = CreateOpenCodeDesktopTarget();

        var result = prober.Probe(target);

        Assert.True(result.Found);
        Assert.Equal(Path.GetFullPath(exePath), result.LocatedPath);
        Assert.False(prober.HasRegisteredProtocol(target));
    }

    [Fact]
    public void ConfigStore_AutoDetectsOpenCodeDesktopViaProtocolLocator()
    {
        var exePath = @"C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe";
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\opencode.exe");
        env.AddFile(exePath);

        var locator = new FakeProtocolLocator();
        locator.Register("opencode", $"\"{exePath}\" \"%1\"");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env), locator);
        var snapshot = store.Load();

        Assert.Equal(["opencode", "opencode-desktop"], snapshot.Targets.Select(t => t.Id).ToArray());
        var desktopTarget = snapshot.Targets.Single(t => t.Id == "opencode-desktop");
        Assert.True(desktopTarget.IsDesktopApp);
        Assert.False(desktopTarget.HasExecutableOverride);
    }

    [Fact]
    public void OpenCodeServiceJson_ParsesUrlPasswordAndNormalizesWildcardHost()
    {
        var json = """
        {
          "id": "ce26411f-d8ce-439a-b9cb-3599d51961a5",
          "version": "2.4.3",
          "url": "http://0.0.0.0:28894/",
          "pid": 18404,
          "password": "secret-password"
        }
        """;

        var endpoint = OpenCodeDesktopDeepLinkBuilder.TryParseServiceJson(json);

        Assert.NotNull(endpoint);
        Assert.Equal("http://127.0.0.1:28894", endpoint.BaseUrl);
        Assert.Equal("secret-password", endpoint.Password);
        Assert.Equal(18404, endpoint.Pid);
        Assert.Equal("2.4.3", endpoint.Version);
    }

    [Fact]
    public void OpenCodeSessionResponseAndDeepLink_ParseAndFormatCorrectly()
    {
        var json = """{"data":{"id":"ses_01ABCDEF"}}""";
        var sessionId = OpenCodeDesktopDeepLinkBuilder.TryParseResponseId(json);
        Assert.Equal("ses_01ABCDEF", sessionId);

        var uri = OpenCodeDesktopDeepLinkBuilder.BuildSessionDeepLink(CreateOpenCodeDesktopTarget(), sessionId!);
        Assert.Equal("opencode://session/ses_01ABCDEF", uri);
    }

    [Fact]
    public void OpenChamberHelper_ParsesSettingsAndCreateSessionResponse()
    {
        var settingsJson = """
        {
          "desktopLocalPort": 57123,
          "desktopLocalClientToken": "oc_client_desktop_abc",
          "desktopUiPassword": ""
        }
        """;
        var config = OpenChamberLaunchHelper.TryParseSettingsJson(settingsJson);
        Assert.NotNull(config);
        Assert.Equal(57123, config.Port);
        Assert.Equal("http://127.0.0.1:57123", config.BaseUrl);
        Assert.Equal("oc_client_desktop_abc", config.ClientToken);
        Assert.False(config.HasUiPassword);

        var createJson = """
        {
          "sessionId": "ses_99XYZ",
          "directory": "D:\\Projects\\demo",
          "promptDispatched": true
        }
        """;
        var created = OpenChamberLaunchHelper.TryParseCreateSessionResponse(createJson);
        Assert.NotNull(created);
        Assert.Equal("ses_99XYZ", created.SessionId);
        Assert.True(created.PromptDispatched);
        Assert.Null(created.PromptError);

        var uri = OpenChamberLaunchHelper.BuildSessionDeepLink(CreateOpenChamberTarget(), created.SessionId);
        Assert.Equal("openchamber://session/ses_99XYZ", uri);
    }

    [Fact]
    public void OpenChamberHealth_DistinguishesWebServerUpFromOpenCodeReady()
    {
        var warmingJson = """
        {
          "status": "ok",
          "openCodePort": null,
          "isOpenCodeReady": false,
          "lastOpenCodeError": null
        }
        """;
        var warming = OpenChamberLaunchHelper.TryParseHealthResponse(warmingJson);
        Assert.NotNull(warming);
        Assert.True(warming.IsServerOk);
        Assert.False(warming.IsReadyForSessions);

        var readyJson = """
        {
          "status": "ok",
          "openCodePort": 28894,
          "isOpenCodeReady": true,
          "lastOpenCodeError": null
        }
        """;
        var ready = OpenChamberLaunchHelper.TryParseHealthResponse(readyJson);
        Assert.NotNull(ready);
        Assert.True(ready.IsReadyForSessions);
        Assert.Equal(28894, ready.OpenCodePort);
    }

    [Fact]
    public void ConfigStore_AutoDetectsBothOpenCodeDesktopAndOpenChamber()
    {
        var openCodeExe = @"C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe";
        var openChamberExe = @"C:\Users\demo\AppData\Local\Programs\@openchamberelectron\OpenChamber.exe";

        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(openCodeExe);
        env.AddFile(openChamberExe);

        var locator = new FakeProtocolLocator();
        locator.Register("opencode", $"\"{openCodeExe}\" \"%1\"");
        locator.Register("openchamber", $"\"{openChamberExe}\" \"%1\"");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env), locator);
        var snapshot = store.Load();

        Assert.Equal(["opencode-desktop", "openchamber"], snapshot.Targets.Select(t => t.Id).ToArray());
        Assert.All(snapshot.Targets, target => Assert.True(target.IsDesktopApp));
        Assert.All(snapshot.Targets, target => Assert.True(target.LaunchCapabilities.SupportsModelSelection));
    }

    [Theory]
    [InlineData("deepseek/deepseek-flash", true, "deepseek", "deepseek-flash")]
    [InlineData("magpie/google/models/gemini-4-neon", true, "magpie", "google/models/gemini-4-neon")]
    [InlineData("  neuralwatt/kimi-k3.1-pro  ", true, "neuralwatt", "kimi-k3.1-pro")]
    [InlineData("", false, "", "")]
    [InlineData("no-slash-model", false, "", "")]
    [InlineData("/leading-slash", false, "", "")]
    [InlineData("trailing-slash/", false, "", "")]
    [InlineData("provider//double", false, "", "")]
    [InlineData("-flag/model", false, "", "")]
    [InlineData("provider/model with space", false, "", "")]
    public void ModelSelectionHelper_SplitsAndValidatesProviderModel(
        string input,
        bool expectedValid,
        string expectedProvider,
        string expectedModel)
    {
        var ok = ModelSelectionHelper.TrySplitProviderModel(input, out var providerId, out var modelId);

        Assert.Equal(expectedValid, ok);
        Assert.Equal(expectedProvider, providerId);
        Assert.Equal(expectedModel, modelId);
    }

    [Fact]
    public void ModelSelectionHelper_ParsesOpenCodeApiAndCliModels()
    {
        var apiJson = """
        {
          "data": [
            { "providerID": "neuralwatt", "id": "kimi-k3.1-pro", "name": "Kimi K3.1 Pro", "type": "chat", "enabled": true },
            { "providerID": "magpie", "id": "google/models/gemini-4-neon", "name": "Gemini 4 Neon", "type": "chat", "enabled": true },
            { "providerID": "deepseek", "id": "disabled-model", "name": "Disabled", "type": "chat", "enabled": false },
            { "providerID": "openai", "id": "text-embedding-3", "name": "Embed", "type": "embedding", "enabled": true }
          ]
        }
        """;

        var apiModels = ModelSelectionHelper.ParseOpenCodeApiModelsJson(apiJson);
        Assert.Equal(2, apiModels.Count);
        Assert.Equal("neuralwatt/kimi-k3.1-pro", apiModels[0].Id);
        Assert.Equal("Kimi K3.1 Pro", apiModels[0].Label);
        Assert.Equal("magpie/google/models/gemini-4-neon", apiModels[1].Id);
        Assert.Equal("Gemini 4 Neon", apiModels[1].Label);

        var cliOutput = """
            deepseek/deepseek-flash
            magpie/google/models/gemini-4-neon
            not-a-model
            deepseek/deepseek-flash
            """;

        var cliModels = ModelSelectionHelper.ParseOpenCodeModelsCliOutput(cliOutput);
        Assert.Equal(["deepseek/deepseek-flash", "magpie/google/models/gemini-4-neon"], cliModels.Select(m => m.Id).ToArray());
        Assert.Equal("gemini-4-neon", ModelSelectionHelper.FormatShortDisplayName(cliModels[1]));
    }

    [Theory]
    [InlineData(1, "", true)]
    [InlineData(0, "", false)]
    [InlineData(0, "deepseek/deepseek-flash", false)]
    [InlineData(1, "deepseek/deepseek-flash", false)]
    public void OpenCodeModelsRun_IsFailedOnlyWhenExitCodeIsNonZeroAndNoModelsWereListed(int exitCode, string stdout, bool expected)
    {
        var models = ModelSelectionHelper.ParseOpenCodeModelsCliOutput(stdout);
        Assert.Equal(expected, ModelSelectionHelper.IsFailedOpenCodeModelsRun(exitCode, models));
    }

    [Fact]
    public void OpenCodeDesktop_BuildCreateSessionRequestBody_EmitsModelRefOnlyWhenValid()
    {
        var withModelJson = OpenCodeDesktopDeepLinkBuilder.BuildCreateSessionRequestBody(
            @"D:\Projects\demo",
            "magpie/google/models/gemini-4-neon");
        using (var doc = JsonDocument.Parse(withModelJson))
        {
            var root = doc.RootElement;
            Assert.Equal(@"D:\Projects\demo", root.GetProperty("location").GetProperty("directory").GetString());
            var model = root.GetProperty("model");
            Assert.Equal("magpie", model.GetProperty("providerID").GetString());
            Assert.Equal("google/models/gemini-4-neon", model.GetProperty("id").GetString());
        }

        var withoutModelJson = OpenCodeDesktopDeepLinkBuilder.BuildCreateSessionRequestBody(@"D:\Projects\demo", null);
        using (var doc = JsonDocument.Parse(withoutModelJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("model", out _));
        }
    }

    [Fact]
    public void OpenChamber_BuildCreateSessionRequestBody_HandlesAllPromptAndModelCombinations()
    {
        var withBoth = OpenChamberLaunchHelper.BuildCreateSessionRequestBody(
            new OpenChamberSessionRequest(@"D:\Projects\demo", "hello", "deepseek/deepseek-flash"));
        using (var doc = JsonDocument.Parse(withBoth))
        {
            Assert.Equal(@"D:\Projects\demo", doc.RootElement.GetProperty("directory").GetString());
            Assert.Equal("hello", doc.RootElement.GetProperty("prompt").GetString());
            Assert.Equal("deepseek/deepseek-flash", doc.RootElement.GetProperty("model").GetString());
        }

        var emptyWithModel = OpenChamberLaunchHelper.BuildCreateSessionRequestBody(
            new OpenChamberSessionRequest(@"D:\Projects\demo", string.Empty, "deepseek/deepseek-flash"));
        using (var doc = JsonDocument.Parse(emptyWithModel))
        {
            Assert.False(doc.RootElement.TryGetProperty("prompt", out _));
            Assert.Equal("deepseek/deepseek-flash", doc.RootElement.GetProperty("model").GetString());
        }

        var emptyDefault = OpenChamberLaunchHelper.BuildCreateSessionRequestBody(
            new OpenChamberSessionRequest(@"D:\Projects\demo", string.Empty, null));
        using (var doc = JsonDocument.Parse(emptyDefault))
        {
            Assert.False(doc.RootElement.TryGetProperty("prompt", out _));
            Assert.False(doc.RootElement.TryGetProperty("model", out _));
        }
    }

    [Fact]
    public void ConfigStore_RoundTripsDesktopModelsAndSanitizesLastModel()
    {
        var openCodeExe = @"C:\Users\demo\AppData\Local\Programs\@opencode-aidesktop\OpenCode.exe";
        var env = new FakeEnv();
        env.AddFile(openCodeExe);
        var locator = new FakeProtocolLocator();
        locator.Register("opencode", $"\"{openCodeExe}\" \"%1\"");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env), locator);
        var settings = DefaultConfigFactory.CreateDefaultSettings();
        settings.Presets["opencode-desktop"] = new PresetTargetConfig
        {
            Enabled = true,
            Order = 0,
            Models =
            [
                new ModelOption { Id = "deepseek/deepseek-flash", Label = "DeepSeek Flash" },
                new ModelOption { Id = "invalid-model-without-provider" },
            ],
            LastModelId = "deepseek/deepseek-flash",
        };
        store.SaveSettings(settings);

        var loaded = store.Load();
        var target = loaded.Targets.Single(t => t.Id == "opencode-desktop");
        Assert.Single(target.Models);
        Assert.Equal("deepseek/deepseek-flash", target.Models[0].Id);
        Assert.Equal("DeepSeek Flash", target.Models[0].Label);
        Assert.Equal("deepseek/deepseek-flash", target.LastModelId);

        // Removing the remembered model clears LastModelId cleanly
        settings.Presets["opencode-desktop"] = settings.Presets["opencode-desktop"] with { Models = [] };
        store.SaveSettings(settings);
        var reloaded = store.Load();
        var updatedTarget = reloaded.Targets.Single(t => t.Id == "opencode-desktop");
        Assert.Empty(updatedTarget.Models);
        Assert.Null(updatedTarget.LastModelId);
    }

    [Fact]
    public void TargetLaunchCapabilities_ReflectsModelSelectionAcrossBuiltInPresets()
    {
        var presets = DefaultConfigFactory.CreateBuiltInPresets();
        Assert.True(presets.Single(p => p.Id == "opencode-desktop").LaunchCapabilities.SupportsModelSelection);
        Assert.True(presets.Single(p => p.Id == "openchamber").LaunchCapabilities.SupportsModelSelection);
        Assert.False(presets.Single(p => p.Id == "opencode").LaunchCapabilities.SupportsModelSelection);
        Assert.True(presets.Single(p => p.Id == "opencode").SupportsAnyModelSelection);
        Assert.False(presets.Single(p => p.Id == "opencode").SupportsModelSelectionInAllModes);

        foreach (var id in new[] { "pi", "omp", "antigravity", "codex", "claude", "grok" })
        {
            var target = presets.Single(p => p.Id == id);
            Assert.True(target.LaunchCapabilities.SupportsModelSelection);
            Assert.True(target.SupportsAnyModelSelection);
            Assert.True(target.SupportsModelSelectionInAllModes);
            Assert.False(target.RequiresProviderModelPrefix);
        }

        Assert.True(presets.Single(p => p.Id == "devin").SupportsModelSelectionInAllModes);
        Assert.True(presets.Single(p => p.Id == "droid").SupportsAnyModelSelection);
        Assert.False(presets.Single(p => p.Id == "droid").SupportsModelSelectionInAllModes);

        Assert.DoesNotContain(presets, p => p.Id is "copilot" or "gemini");
        Assert.False(presets.Single(p => p.Id == "claude-desktop").SupportsAnyModelSelection);
        Assert.False(presets.Single(p => p.Id == "chatgpt-desktop").SupportsAnyModelSelection);
    }

    [Fact]
    public void ModelSelectionHelper_ParsesDroidExecHelpModels()
    {
        var help = """
        Usage: droid exec [options] [prompt]

        Options:
          -m, --model <id>            Model ID to use (default: claude-opus-5-5)

        Available Models:
          auto                         Auto Model
          claude-opus-5-5              Opus 5.5 (default)
          claude-opus-4-8-fast         Opus 4.8 Fast Mode [Deprecated]
          gpt-5.3-codex                GPT-5.3-Codex

        Custom Models:
          custom:deepseek-v3           DeepSeek V3 (BYOK)

        Model details:
          - Auto Model: supports reasoning: No; supported: [none]; default: none
          - Opus 5.5: supports reasoning: Yes; supported: [low, medium, high, xhigh, max]; default: medium

        Examples:
          droid exec --model custom:deepseek-v3 "analyze this code"
        """;

        var models = ModelSelectionHelper.ParseDroidExecHelpModels(help);

        Assert.Equal(["auto", "claude-opus-5-5", "gpt-5.3-codex", "custom:deepseek-v3"], models.Select(m => m.Id));
        Assert.Equal("Opus 5.5", models.Single(m => m.Id == "claude-opus-5-5").Label);
        Assert.Equal("DeepSeek V3 (BYOK)", models.Single(m => m.Id == "custom:deepseek-v3").Label);
        Assert.Empty(ModelSelectionHelper.ParseDroidExecHelpModels("Usage: droid exec [options] [prompt]"));
        Assert.Empty(ModelSelectionHelper.ParseDroidExecHelpModels(null));
    }

    [Fact]
    public void ModelSelectionHelper_ParsesGrokModelsOutput()
    {
        var output = """
        You are logged in with cursor.com.

        Default model: grok-4.7

        Available models:
          * grok-4.7 (default)
            claude-opus-5-5 (Claude Opus 5.5)
            gemini-4-pro
        """;

        var models = ModelSelectionHelper.ParseGrokModelsOutput(output);

        Assert.Equal(["grok-4.7", "claude-opus-5-5", "gemini-4-pro"], models.Select(m => m.Id));
        Assert.Null(models.Single(m => m.Id == "grok-4.7").Label);
        Assert.Equal("Claude Opus 5.5", models.Single(m => m.Id == "claude-opus-5-5").Label);

        var signedOut = """
        You are not authenticated.

        Default model: default

        Available models:
          * default (default)
        """;
        Assert.Empty(ModelSelectionHelper.ParseGrokModelsOutput(signedOut));
        Assert.Empty(ModelSelectionHelper.ParseGrokModelsOutput("Default model: grok-4.7"));
        Assert.Empty(ModelSelectionHelper.ParseGrokModelsOutput(null));
    }
    [Fact]
    public void ModelSelectionHelper_ParsesDevinModelFamilies()
    {
        var output = """
         ✓ Logged in as someone@example.com.
        {
          "families": [
            {
              "family_label": "Adaptive",
              "family_uid": "Adaptive",
              "slug": "adaptive",
              "aliases": [],
              "variants": [ { "model_uid": "adaptive", "label": "Adaptive" } ]
            },
            {
              "family_label": "SWE-2.1",
              "family_uid": "swe-2-1",
              "slug": "swe-2.1",
              "aliases": [],
              "variants": [
                { "model_uid": "swe-2-1-medium", "label": "SWE-2.1 Medium" },
                { "model_uid": "swe-2-1-high", "label": "SWE-2.1 High" }
              ]
            },
            {
              "family_label": "Claude Opus 5",
              "family_uid": "claude-opus-5",
              "slug": "claude-opus-5",
              "aliases": ["opus"],
              "variants": [ { "model_uid": "claude-opus-5-high", "label": "Claude Opus 5 High" } ]
            },
            {
              "family_label": "Fusion",
              "family_uid": "fusion",
              "slug": "fusion",
              "aliases": [],
              "variants": [
                { "model_uid": "fusion-claude-opus-5-5-medium-sidekick-swe-2-medium", "label": "Fusion (Lead + Sidekick)" }
              ]
            },
            {
              "family_label": "Legacy",
              "family_uid": "MODEL_PRIVATE_11",
              "slug": "MODEL_PRIVATE_11",
              "variants": [ { "model_uid": "MODEL_PRIVATE_11", "label": "Legacy" } ]
            },
            {
              "family_label": "Kimi K2.6",
              "variants": [ { "model_uid": "kimi-k2.6", "label": "Kimi K2.6" } ]
            }
          ]
        }
        """;

        var models = ModelSelectionHelper.ParseDevinModelsListJson(output);

        Assert.Equal(["adaptive", "swe-2.1", "claude-opus-5", "kimi-k2.6"], models.Select(m => m.Id));
        Assert.Equal("Claude Opus 5", models.Single(m => m.Id == "claude-opus-5").Label);
        Assert.Empty(ModelSelectionHelper.ParseDevinModelsListJson("Error: Not logged in. Run `devin.exe auth login` to authenticate."));
        Assert.Empty(ModelSelectionHelper.ParseDevinModelsListJson("{ not json"));
        Assert.Empty(ModelSelectionHelper.ParseDevinModelsListJson(null));
    }

    [Fact]
    public void ModelSelectionHelper_ParsesCodexAppServerAndClaudePresets()
    {
        var codexRpcLine = """
        {
          "jsonrpc": "2.0",
          "id": 2,
          "result": {
            "data": [
              { "id": "gpt-6.1-sol", "displayName": "GPT-6.1-Sol", "isDefault": true, "hidden": false },
              { "id": "gpt-6.1-terra", "displayName": "GPT-6.1 Terra", "isDefault": false, "hidden": false },
              { "id": "internal-hidden", "displayName": "Hidden", "isDefault": false, "hidden": true }
            ]
          }
        }
        """;

        var codexModels = ModelSelectionHelper.ParseCodexAppServerModelListJson(codexRpcLine);
        Assert.Equal(2, codexModels.Count);
        Assert.Equal("gpt-6.1-sol", codexModels[0].Id);
        Assert.Equal("GPT-6.1-Sol", codexModels[0].Label);
        Assert.Equal("gpt-6.1-terra", codexModels[1].Id);
        Assert.Equal("GPT-6.1 Terra", codexModels[1].Label);

        var codexGroups = ModelSelectionHelper.GroupByProvider(
            codexModels,
            sortProvidersAlphabetically: true,
            inferFamilyWhenUnprefixed: true);
        Assert.Single(codexGroups);
        Assert.Equal("GPT", codexGroups[0].Provider);

        var localClaudeModel = ModelSelectionHelper.TryParseClaudeSettingsModel("""{"model":"claude-sonnet-5-5"}""");
        Assert.Equal("claude-sonnet-5-5", localClaudeModel);

        var claudePresets = ModelSelectionHelper.CreateClaudeCodePresetModels(localClaudeModel);
        Assert.Contains(claudePresets, m => m.Id == "sonnet");
        Assert.Contains(claudePresets, m => m.Id == "opus");
        Assert.Contains(claudePresets, m => m.Id == "haiku");
        Assert.Contains(claudePresets, m => m.Id == "opusplan");
        Assert.Contains(claudePresets, m => m.Id == "claude-sonnet-5-5");

        // Duplicate local alias is deduplicated cleanly
        var claudePresetsDedup = ModelSelectionHelper.CreateClaudeCodePresetModels("sonnet");
        Assert.Equal(1, claudePresetsDedup.Count(m => m.Id == "sonnet"));
    }

    [Fact]
    public void ModelSelectionHelper_ParsesOmpPiAndAntigravityOutputs()
    {
        var ompJson = """
        {
          "models": [
            {
              "provider": "ollama",
              "kind": "chat",
              "id": "maternion/mimo-v2.6-heretic:9b-instruct",
              "selector": "ollama/maternion/mimo-v2.6-heretic:9b-instruct",
              "name": "maternion/mimo-v2.6-heretic:9b-instruct"
            },
            {
              "provider": "anthropic",
              "kind": "chat",
              "id": "claude-sonnet-5-5",
              "selector": "anthropic/claude-sonnet-5-5",
              "name": "Claude Sonnet 5.5"
            },
            {
              "provider": "openai",
              "kind": "embedding",
              "id": "text-embedding-3-large",
              "selector": "openai/text-embedding-3-large",
              "name": "Embedding"
            }
          ]
        }
        """;

        var ompModels = ModelSelectionHelper.ParseOmpModelsJson(ompJson);
        Assert.Equal(2, ompModels.Count);
        Assert.Equal("ollama/maternion/mimo-v2.6-heretic:9b-instruct", ompModels[0].Id);
        Assert.Equal("anthropic/claude-sonnet-5-5", ompModels[1].Id);
        Assert.Equal("Claude Sonnet 5.5", ompModels[1].Label);

        var piOutput = """
            Warning: No models match pattern "openai-codex/gpt-5.4"
            provider  model            context  max-out  thinking  images
            deepseek  deepseek-flash   1M       384K     yes       yes
            deepseek  deepseek-v4-pro  1M       384K     yes       no
            openai    gpt-5.4          200K     64K      yes       yes
            """;

        var piModels = ModelSelectionHelper.ParsePiListModelsOutput(piOutput);
        Assert.Equal(
            ["deepseek/deepseek-flash", "deepseek/deepseek-v4-pro", "openai/gpt-5.4"],
            piModels.Select(m => m.Id).ToArray());

        var agyOutput = """
            Fetching available models...
            gemini-4-neon-high	Gemini 4 Neon (High)
            gemini-pro-orchestrator-neon	Orchestrator (Neon)
            claude-opus-5-5-high	Claude Opus 5.5 (High)
            """;

        var agyModels = ModelSelectionHelper.ParseAntigravityModelsOutput(agyOutput);
        Assert.Equal(3, agyModels.Count);
        Assert.Equal("gemini-4-neon-high", agyModels[0].Id);
        Assert.Equal("Gemini 4 Neon (High)", agyModels[0].Label);
        Assert.Equal("claude-opus-5-5-high", agyModels[2].Id);
        Assert.Equal("Claude Opus 5.5 (High)", agyModels[2].Label);

        var agyGroups = ModelSelectionHelper.GroupByProvider(
            agyModels,
            sortProvidersAlphabetically: true,
            inferFamilyWhenUnprefixed: true);
        Assert.Equal(["Claude", "Gemini", "Orchestrator"], agyGroups.Select(g => g.Provider).ToArray());
    }

    [Theory]
    [InlineData("gemini-4-neon-high", false, "gemini-4-neon-high")]
    [InlineData("sonnet:high", false, "sonnet:high")]
    [InlineData("sonnet[1m]", false, "sonnet[1m]")]
    [InlineData("ollama/maternion/mimo:9b", false, "ollama/maternion/mimo:9b")]
    [InlineData("-flag", false, null)]
    [InlineData("has space", false, null)]
    [InlineData("no-slash", true, null)]
    [InlineData("openai/gpt-5.4", true, "openai/gpt-5.4")]
    public void ModelSelectionHelper_NormalizeModelId_RespectsPrefixRequirement(
        string input,
        bool requirePrefix,
        string? expected)
    {
        Assert.Equal(expected, ModelSelectionHelper.NormalizeModelId(input, requirePrefix));
    }

    [Fact]
    public void ConfigStore_RoundTripsFlatModelsForAntigravityAndPi()
    {
        var env = new FakeEnv();
        env.SetEnv("PATH", @"C:\Tools");
        env.AddFile(@"C:\Tools\agy.exe");
        env.AddFile(@"C:\Tools\pi.exe");

        var store = new LauncherConfigStore(_tempDir, new WindowsCommandShimResolver(env), NullProtocolCommandLocator.Instance);
        var settings = DefaultConfigFactory.CreateDefaultSettings();
        settings.Presets["antigravity"] = new PresetTargetConfig
        {
            Enabled = true,
            Order = 0,
            Models =
            [
                new ModelOption { Id = "gemini-4-neon-high", Label = "Gemini 4 Neon (High)" },
                new ModelOption { Id = "-invalid-leading-dash" },
            ],
            LastModelId = "gemini-4-neon-high",
        };
        settings.Presets["pi"] = new PresetTargetConfig
        {
            Enabled = true,
            Order = 1,
            Models =
            [
                new ModelOption { Id = "deepseek/deepseek-flash" },
                new ModelOption { Id = "sonnet:high" },
            ],
            LastModelId = "sonnet:high",
        };
        store.SaveSettings(settings);

        var loaded = store.Load();
        var agy = loaded.Targets.Single(t => t.Id == "antigravity");
        Assert.Single(agy.Models);
        Assert.Equal("gemini-4-neon-high", agy.Models[0].Id);
        Assert.Equal("Gemini 4 Neon (High)", agy.Models[0].Label);
        Assert.Equal("gemini-4-neon-high", agy.LastModelId);

        var pi = loaded.Targets.Single(t => t.Id == "pi");
        Assert.Equal(["deepseek/deepseek-flash", "sonnet:high"], pi.Models.Select(m => m.Id).ToArray());
        Assert.Equal("sonnet:high", pi.LastModelId);
    }

    [Fact]
    public void ModelSelectionHelper_GroupByProvider_GroupsAndSortsCleanly()
    {
        var models = new[]
        {
            new ModelOption { Id = "neuralwatt/kimi-k3.1-pro", Label = "Kimi K3.1 Pro" },
            new ModelOption { Id = "deepseek/deepseek-flash" },
            new ModelOption { Id = "magpie/google/models/gemini-4-neon", Label = "Gemini 4 Neon" },
            new ModelOption { Id = "neuralwatt/glm-5.3" },
        };

        var alphabetical = ModelSelectionHelper.GroupByProvider(models, sortProvidersAlphabetically: true);
        Assert.Equal(["deepseek", "magpie", "neuralwatt"], alphabetical.Select(g => g.Provider).ToArray());
        Assert.Equal(["neuralwatt/kimi-k3.1-pro", "neuralwatt/glm-5.3"], alphabetical[2].Models.Select(m => m.Id).ToArray());
        Assert.Equal("google/models/gemini-4-neon", ModelSelectionHelper.FormatModelIdWithoutProvider(models[2].Id));
    }

    private static string? ExtractQueryParam(Uri uri, string key)
    {
        var query = uri.Query.TrimStart('?');
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        foreach (var segment in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = segment.IndexOf('=');
            var name = idx < 0 ? segment : segment[..idx];
            if (string.Equals(Uri.UnescapeDataString(name), key, StringComparison.Ordinal))
            {
                return idx < 0 ? string.Empty : Uri.UnescapeDataString(segment[(idx + 1)..]);
            }
        }

        return null;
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
