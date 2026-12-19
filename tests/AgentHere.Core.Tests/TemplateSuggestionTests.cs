using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class TemplateSuggestionTests
{
    private static PromptTemplate Item(string trigger, string title, string? kind = null) => new()
    {
        Trigger = trigger, Title = title, Template = "ok",
        SuggestWhen = kind is null ? null : new() { Kinds = [kind] },
    };

    [Fact]
    public void PresetsCanOverlapWithoutMatchingFolders()
    {
        TemplateAttachment[] files = [new("report.HTML")];
        Assert.True(TemplateSuggestionMatcher.Matches(new() { Kinds = ["document"] }, files));
        Assert.True(TemplateSuggestionMatcher.Matches(new() { Kinds = ["code"] }, files));
        Assert.False(TemplateSuggestionMatcher.Matches(new() { Kinds = ["code"] }, [new("report.HTML", true)]));
    }

    [Fact]
    public void MatchRequiresAllFilesAndMinimumButAllowsMixedKindsAndCustomExtensions()
    {
        var rule = TemplateSuggestRule.Normalize(new()
        {
            Kinds = ["folder", "image"], Extensions = ["PSD", "tar.gz"], MinFiles = 2,
        });
        Assert.True(TemplateSuggestionMatcher.Matches(rule, [new("photo.png"), new("a.psd"), new("b.tar.gz"), new("dir", true)]));
        Assert.False(TemplateSuggestionMatcher.Matches(rule, [new("a.psd")]));
        Assert.False(TemplateSuggestionMatcher.Matches(rule, [new("a.psd"), new("b.gz")]));
        Assert.False(TemplateSuggestionMatcher.Matches(rule, [new("a.psd"), new("b.mp3")]));
        Assert.False(TemplateSuggestionMatcher.Matches(null, [new("a.psd")]));
        Assert.False(TemplateSuggestionMatcher.Matches(new(), []));
        Assert.True(TemplateSuggestionMatcher.Matches(new(), [new("file"), new("folder", true)]));
    }

    [Fact]
    public void SuggestionsAreStableAndTextRelevanceAlwaysWins()
    {
        PromptTemplate[] templates =
        [
            Item("/other", "Review", "code"), Item("/resize", "Resize", "image"),
            Item("/pre", "Pre", "code"), Item("/review", "Check", "code"), Item("/re", "Exact"),
        ];
        TemplateAttachment[] files = [new("sample.cs")];
        Assert.Empty(TemplateSuggestionMatcher.Find("", templates, files));
        Assert.Empty(TemplateSuggestionMatcher.Find("abc", templates, files));
        Assert.Empty(TemplateSuggestionMatcher.Find("/re ", templates, files));
        Assert.Equal(templates, TemplateSuggestionMatcher.Find("/", templates, []));
        Assert.Equal(templates, TemplateSuggestionMatcher.Find("/", templates, [new("other.xyz")]));
        Assert.Equal(["/other", "/pre", "/review", "/resize", "/re"],
            TemplateSuggestionMatcher.Find("/", templates, files).Select(t => t.Trigger));
        Assert.Equal(["/re", "/review", "/resize", "/pre", "/other"],
            TemplateSuggestionMatcher.Find("/RE", templates, files).Select(t => t.Trigger));
        Assert.True(new AppSettings().PrioritizeMatchingTemplates);
    }

    [Theory]
    [InlineData("zh-CN")]
    [InlineData("en-US")]
    public void OldBuiltInsReceiveRulesOnceAndExplicitOptOutSurvivesReload(string lang)
    {
        var defaults = DefaultConfigFactory.CreateDefaultTemplates(lang);
        var plain = defaults.Select(t => new PromptTemplate
        {
            Trigger = t.Trigger, Title = t.Title, Description = t.Description, Template = t.Template,
        }).ToArray();
        var upgrade = DefaultTemplateUpgrade.Upgrade(plain);
        Assert.True(upgrade.Upgraded);
        Assert.Equal(defaults.Select(t => t.SuggestWhen), upgrade.Templates.Select(t => t.SuggestWhen));
        Assert.False(DefaultTemplateUpgrade.Upgrade(upgrade.Templates).Upgraded);
        Assert.False(DefaultTemplateUpgrade.Upgrade([plain[0] with { Title = "Mine" }]).Upgraded);

        var folder = Directory.CreateTempSubdirectory("AgentHere.Tests.");
        try
        {
            var store = new LauncherConfigStore(folder.FullName);
            store.SaveTemplates([defaults[0] with { SuggestWhen = null }]);
            var optedOut = JsonSerializer.Deserialize<PromptTemplate[]>(File.ReadAllText(store.TemplatesPath), JsonSerializerOptions.Web)!;
            Assert.False(DefaultTemplateUpgrade.Upgrade(optedOut).Upgraded);
            Assert.Null(Assert.Single(optedOut).SuggestWhen);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
