using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.Localization;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class TemplateSharingTests
{
    private const string Single = """{"trigger":" review ","template":"Review {{files}}\n{{style:brief|full}}"}""";
    private static PromptTemplate Template(string trigger, string body = "original") =>
        new() { Trigger = trigger, Title = "Review", Template = body, SuggestWhen = null };

    [Fact]
    public void ExportIsLimitedToTemplateDefinitionsAndRoundTrips()
    {
        var templates = DefaultConfigFactory.CreateDefaultTemplates("zh-CN");
        var json = new ConfigShareBundle(templates, " Code ", "Some tools").ToJson();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(["schemaVersion", "kind", "name", "description", "templates"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("bundle", root.GetProperty("kind").GetString());
        Assert.Equal(["trigger", "title", "description", "template", "suggestWhen"],
            root.GetProperty("templates")[0].EnumerateObject().Select(p => p.Name));
        var parsed = ConfigShareBundle.Parse(json);
        Assert.Equal("Code", parsed.Name);
        Assert.Equal("Some tools", parsed.Description);
        Assert.Equal(templates.Count, parsed.Templates.Count);
        var plan = new TemplateImportPlan(templates, parsed);
        Assert.All(plan.Items, item => Assert.True(item.IsIdentical));
        Assert.All(parsed.Templates, t => Assert.False(TemplateParameterParser.Parse(t.Template).HasErrors));
        Assert.Equal(json, parsed.ToJson());
    }

    [Theory]
    [InlineData(Single)]
    [InlineData("Intro\n```json\n" + Single + "\n```\nClosing notes")]
    public void RecognizesClipboardVariants(string input)
    {
        var template = Assert.Single(ConfigShareBundle.Parse(input).Templates);
        Assert.Equal("/review", template.Trigger);
        Assert.Equal("review", template.Title);
        Assert.Equal("", template.Description);
        Assert.Equal("Review {{files}}\n{{style:brief|full}}", template.Template);
    }

    [Fact]
    public void UnknownFieldsAndKindsAreIgnoredWithoutEnablingAnyAttachment()
    {
        var bundle = ConfigShareBundle.Parse("""
        {
          "schemaVersion":1, "kind":"bundle", "customTargets":[{"executable":"test"}],
          "templates":[
            {"trigger":"//one","template":"OK","other":1,
             "suggestWhen":{"kinds":["future","VIDEO","video"],"extensions":[".PSD","psd","Ai"],"minFiles":-2}},
            {"trigger":"two","template":"OK","suggestWhen":{"kinds":["future"]}}
          ]
        }
        """);
        var rule = Assert.IsType<TemplateSuggestRule>(bundle.Templates[0].SuggestWhen);
        Assert.Equal("/one", bundle.Templates[0].Trigger);
        Assert.Equal(["video"], rule.Kinds);
        Assert.Equal([".ai", ".psd"], rule.Extensions);
        Assert.Equal(1, rule.MinFiles);
        Assert.Null(bundle.Templates[1].SuggestWhen);
        Assert.DoesNotContain("future", bundle.ToJson());
        Assert.DoesNotContain("executable", bundle.ToJson());
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"template":"missing trigger"}""")]
    [InlineData("""{"trigger":"x","template":"{{bad name}}"}""")]
    [InlineData("""{"trigger":"x","template":"a","suggestWhen":{"extensions":["*.jpg"]}}""")]
    [InlineData("""[{"trigger":"x","template":"hi"},{"trigger":"/X","template":"another"}]""")]
    [InlineData("""[{"trigger":"x","template":"valid"},{"trigger":"y"}]""")]
    public void RejectsInvalidImportsAsAWhole(string json) =>
        Assert.Throws<FormatException>(() => ConfigShareBundle.Parse(json));

    [Fact]
    public void FutureVersionDoesNotFallBackToPlainTemplate()
    {
        var ex = Assert.Throws<FormatException>(() => ConfigShareBundle.Parse(
            """{"schemaVersion":2,"kind":"bundle","trigger":"/x","template":"ok"}"""));
        Assert.Equal(CoreStrings.NewerTemplateBundle, ex.Message);
    }

    [Fact]
    public void StrategiesPreserveOrderAndReserveLaterTriggers()
    {
        PromptTemplate[] local = [Template("/review"), Template("/Review-2"), Template("/test"), Template("/docs")];
        var bundle = new ConfigShareBundle([
            Template("/REVIEW", "new"), Template("/TEST", "changed"), Template("/docs", "skip"),
            Template("/review-3"), Template("/extra"), Template("/excluded"),
        ]);
        var plan = new TemplateImportPlan(local, bundle);
        var result = plan.Resolve([
            new(true, TemplateConflictAction.KeepBoth), new(true, TemplateConflictAction.Overwrite),
            new(true, TemplateConflictAction.Skip), new(true, TemplateConflictAction.Skip),
            new(true, TemplateConflictAction.Skip), new(false, TemplateConflictAction.Overwrite),
        ]);

        Assert.Equal(4, result.Imported);
        Assert.Equal(["/review", "/Review-2", "/TEST", "/docs", "/REVIEW-4", "/review-3", "/extra"],
            result.Templates.Select(t => t.Trigger));
        Assert.Same(result.Templates[4], result.Applied[0]);
        Assert.Same(local[0], result.Templates[0]);
        Assert.Same(local[3], result.Templates[3]);
        Assert.Equal("changed", result.Templates[2].Template);
        Assert.Equal("original", local[2].Template);
    }

    [Fact]
    public void IdenticalTemplatesAreSkippedEvenForKeepBothAndDirtyRowsCannotBeOverwritten()
    {
        var local = Template("/review", "one\r\ntwo") with
        {
            SuggestWhen = new() { Kinds = ["audio", "image"], Extensions = ["txt", "psd"] },
        };
        var remote = local with
        {
            Trigger = "/Review", Template = "one\ntwo",
            SuggestWhen = new() { Kinds = ["IMAGE", "audio"], Extensions = [".psd", ".txt"] },
        };
        var plan = new TemplateImportPlan([local], new([remote]));
        Assert.True(plan.Items[0].IsIdentical);
        Assert.Empty(plan.Resolve([new(true, TemplateConflictAction.KeepBoth)]).Applied);

        foreach (var different in new[] { remote with { Title = "Changed" }, remote with { Description = "Different" },
                     remote with { SuggestWhen = null }, remote with { Template = "changed" } })
        {
            var dirty = new TemplateImportPlan([local], new([different]), ["/REVIEW"]);
            Assert.True(dirty.Items[0].IsConflict);
            Assert.Empty(dirty.Resolve([new(true, TemplateConflictAction.Overwrite)]).Applied);
            Assert.Equal("/Review-2", dirty.Resolve([new(true, TemplateConflictAction.KeepBoth)]).Templates[1].Trigger);
        }
    }

    [Fact]
    public void RawTemplatesFileAndSavedPackageSurviveStoreRoundTrip()
    {
        var folder = Directory.CreateTempSubdirectory("AgentHere.Tests.");
        try
        {
            var store = new LauncherConfigStore(folder.FullName);
            var custom = Template("/custom", "Make {{language:en|zh}} {{input}}") with
            {
                SuggestWhen = new() { Kinds = ["image", "folder"], Extensions = ["psd"], MinFiles = 3 },
            };
            store.SaveTemplates([custom]);
            var raw = File.ReadAllText(store.TemplatesPath);
            var loaded = ConfigShareBundle.Parse(raw);
            Assert.Equal(custom, Assert.Single(loaded.Templates));
            var path = Path.Combine(folder.FullName, "shared.json");
            loaded.Save(path);
            var restored = ConfigShareBundle.Parse(File.ReadAllText(path));
            store.SaveTemplates(restored.Templates);
            Assert.Equal(raw, File.ReadAllText(store.TemplatesPath));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
