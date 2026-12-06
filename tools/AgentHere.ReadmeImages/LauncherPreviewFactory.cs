using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI;

namespace AgentHere.ReadmeImages;

internal sealed record LauncherPreviewState(
    string WorkingDirectory,
    IReadOnlyList<string> SelectedPaths,
    string Prompt,
    string TargetId,
    string? LaunchModeId,
    string? ModelId,
    IReadOnlyList<PromptTemplate> Templates);

internal sealed record LauncherPreviewHandle(FrameworkElement Root, PromptLauncherWindow Window);

internal sealed record InlineOutputPreviewState(
    string WorkingDirectory,
    IReadOnlyList<string> SelectedPaths,
    string Prompt,
    string TargetId,
    string? LaunchModeId,
    string? ModelId,
    string MarkdownOutput,
    TimeSpan Elapsed,
    IReadOnlyList<PromptTemplate> Templates);

/// <summary>Builds real launcher cards filled with sample data, using the current UI language.</summary>
internal sealed class LauncherPreviewFactory(ThemeManager theme, LanguageManager languages, PromptHistoryStore history)
{
    public const string HeroModelId = "deepseek-flash";

    private readonly List<PromptLauncherWindow> _windows = [];

    public FrameworkElement Create(LauncherPreviewState state) => CreateHandle(state).Root;

    public FrameworkElement CreateInlineOutput(InlineOutputPreviewState state)
    {
        var window = CreateConfiguredWindow(state.Templates);
        window.PrepareInlineOutputPreview(
            state.WorkingDirectory,
            state.SelectedPaths,
            state.Prompt,
            state.TargetId,
            state.LaunchModeId,
            state.ModelId,
            state.MarkdownOutput,
            state.Elapsed);
        return window.DetachPreviewContent();
    }

    public LauncherPreviewHandle CreateHandle(LauncherPreviewState state)
    {
        var window = CreateConfiguredWindow(state.Templates);
        window.PrepareStaticPreview(
            state.WorkingDirectory,
            state.SelectedPaths,
            state.Prompt,
            state.TargetId,
            state.LaunchModeId,
            state.ModelId);
        return new LauncherPreviewHandle(window.DetachPreviewContent(), window);
    }

    private PromptLauncherWindow CreateConfiguredWindow(IReadOnlyList<PromptTemplate> templates)
    {
        var language = languages.EffectiveLanguage;
        var window = new PromptLauncherWindow(
            themeManager: theme,
            languageManager: languages,
            history: history,
            onLaunch: (_, _, _) => Task.CompletedTask,
            onTargetChanged: (_, _) => { },
            onModelChanged: (_, _) => { },
            onLaunchModeChanged: (_, _) => { },
            onWorkingDirectoryChanged: null,
            onOpenSettings: () => { },
            onOpenHistory: () => { },
            onExitApp: () => { })
        {
            AllowClose = true,
        };
        _windows.Add(window);

        window.ApplyConfig(new LauncherConfigSnapshot(
            Targets: CreateTargets(language),
            BuiltInPresets: [],
            CustomTargets: [],
            Templates: templates,
            Settings: DefaultConfigFactory.CreateDefaultSettings(),
            Warnings: []));
        return window;
    }

    public void CloseAll()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
    }

    private static IReadOnlyList<TargetProfile> CreateTargets(string language) =>
        DefaultConfigFactory.CreateBuiltInPresets(language)
            .Select(target => target.Id == "pi"
                ? target with
                {
                    Models =
                    [
                        new ModelOption { Id = HeroModelId },
                        new ModelOption { Id = "deepseek-v4-pro" },
                    ],
                }
                : target)
            .ToArray();
}
