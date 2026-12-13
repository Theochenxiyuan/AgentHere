using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class TemplateParameterTests
{
    [Fact]
    public void Parse_SupportsRequiredOptionalDefaultsChoicesAndChineseNames()
    {
        const string body =
            "目录：{{cwd}}\n" +
            "尺寸：{{尺寸}}\n" +
            "宽度：{{max_width-1:1200}}\n" +
            "画质：{{画质:接近原图 | 均衡 | 最小体积}}\n" +
            "备注：{{备注?}}\n" +
            "后缀：{{后缀:}}\n" +
            "{{input}}\n{{files}}";

        var result = TemplateParameterParser.Parse(body);

        Assert.False(result.HasErrors);
        Assert.Equal(5, result.Parameters.Count);

        Assert.Equal("尺寸", result.Parameters[0].Name);
        Assert.Equal(string.Empty, result.Parameters[0].DefaultValue);
        Assert.True(result.Parameters[0].IsRequired);
        Assert.False(result.Parameters[0].IsChoice);

        Assert.Equal("max_width-1", result.Parameters[1].Name);
        Assert.Equal("1200", result.Parameters[1].DefaultValue);
        Assert.False(result.Parameters[1].IsRequired);
        Assert.False(result.Parameters[1].IsChoice);

        Assert.Equal("画质", result.Parameters[2].Name);
        Assert.Equal("接近原图", result.Parameters[2].DefaultValue);
        Assert.False(result.Parameters[2].IsRequired);
        Assert.True(result.Parameters[2].IsChoice);
        Assert.Equal(["接近原图", "均衡", "最小体积"], result.Parameters[2].Options);

        Assert.Equal("备注", result.Parameters[3].Name);
        Assert.Equal(string.Empty, result.Parameters[3].DefaultValue);
        Assert.False(result.Parameters[3].IsRequired);

        Assert.Equal("后缀", result.Parameters[4].Name);
        Assert.Equal(string.Empty, result.Parameters[4].DefaultValue);
        Assert.False(result.Parameters[4].IsRequired);
    }

    [Fact]
    public void Parse_DeduplicatesRepeatedParametersAndInheritsSpec()
    {
        const string specFirst = "按 {{尺寸:1200}} 导出，最终宽度不超过 {{尺寸}}，也可写成 {{尺寸:1200}}。";
        var firstResult = TemplateParameterParser.Parse(specFirst);
        Assert.False(firstResult.HasErrors);
        var single = Assert.Single(firstResult.Parameters);
        Assert.Equal("尺寸", single.Name);
        Assert.Equal("1200", single.DefaultValue);
        Assert.False(single.IsRequired);

        const string bareFirst = "先检查 {{quality}}，再按 {{quality:Near original|Balanced|Smallest}} 压缩。";
        var secondResult = TemplateParameterParser.Parse(bareFirst);
        Assert.False(secondResult.HasErrors);
        var choice = Assert.Single(secondResult.Parameters);
        Assert.Equal("quality", choice.Name);
        Assert.Equal("Near original", choice.DefaultValue);
        Assert.False(choice.IsRequired);
        Assert.Equal(["Near original", "Balanced", "Smallest"], choice.Options);

        const string optionalMerge = "备注：{{备注?}}（再次引用 {{备注}} 与 {{备注:}}）";
        var optionalResult = TemplateParameterParser.Parse(optionalMerge);
        Assert.False(optionalResult.HasErrors);
        var opt = Assert.Single(optionalResult.Parameters);
        Assert.Equal("备注", opt.Name);
        Assert.False(opt.IsRequired);

        const string repeatedRequired = "尺寸：{{尺寸}}，确认不超过 {{尺寸}}";
        var requiredResult = TemplateParameterParser.Parse(repeatedRequired);
        Assert.False(requiredResult.HasErrors);
        var req = Assert.Single(requiredResult.Parameters);
        Assert.True(req.IsRequired);
    }

    [Theory]
    [InlineData("{{cwd:foo}}", TemplateParameterErrorKind.ReservedName)]
    [InlineData("{{cwd?}}", TemplateParameterErrorKind.ReservedName)]
    [InlineData("{{files:a|b}}", TemplateParameterErrorKind.ReservedName)]
    [InlineData("{{INPUT}}", TemplateParameterErrorKind.ReservedName)]
    [InlineData("{{?}}", TemplateParameterErrorKind.InvalidName)]
    [InlineData("{{invalid name}}", TemplateParameterErrorKind.InvalidName)]
    [InlineData("{{:1200}}", TemplateParameterErrorKind.InvalidName)]
    [InlineData("{{1234567890123456789012345}}", TemplateParameterErrorKind.InvalidName)]
    [InlineData("{{画质:高||低}}", TemplateParameterErrorKind.EmptyOption)]
    [InlineData("{{画质:|高}}", TemplateParameterErrorKind.EmptyOption)]
    [InlineData("{{画质:高|}}", TemplateParameterErrorKind.EmptyOption)]
    [InlineData("{{quality:High|high}}", TemplateParameterErrorKind.DuplicateOption)]
    [InlineData("{{尺寸:1200}} {{尺寸:800}}", TemplateParameterErrorKind.ConflictingDefinition)]
    [InlineData("{{尺寸:1200}} {{尺寸?}}", TemplateParameterErrorKind.ConflictingDefinition)]
    [InlineData("{{画质:高|低}} {{画质:高|中|低}}", TemplateParameterErrorKind.ConflictingDefinition)]
    public void Parse_ReportsValidationErrors(string body, TemplateParameterErrorKind expectedKind)
    {
        var result = TemplateParameterParser.Parse(body);

        Assert.True(result.HasErrors);
        Assert.Contains(result.Errors, error => error.Kind == expectedKind);
    }

    [Fact]
    public void Parse_IgnoresUnclosedOrMultilineBracesAndStillParsesFollowingToken()
    {
        const string body = "示例：{{未闭合\n请按 {{尺寸:800}} 缩放。";
        var result = TemplateParameterParser.Parse(body);

        Assert.False(result.HasErrors);
        var param = Assert.Single(result.Parameters);
        Assert.Equal("尺寸", param.Name);
        Assert.Equal("800", param.DefaultValue);
    }

    [Fact]
    public void TryMatchPrompt_ParsesLeadingAssignmentsQuotedValuesAndKeepsUnknownAssignmentsInRemainder()
    {
        var template = new PromptTemplate
        {
            Trigger = "/resize",
            Title = "Resize",
            Template = "Size={{尺寸}} Quality={{画质:接近原图|均衡|最小体积}}\n{{input}}",
        };
        var templates = new[] { template };

        var quoted = TemplateParameterParser.TryMatchPrompt(
            "/resize 尺寸=\"800 x \\\"600\\\"\" 画质=最小体积 foo=bar 另外去掉白边",
            templates);
        Assert.NotNull(quoted);
        Assert.Equal("800 x \"600\"", quoted.Values["尺寸"]);
        Assert.Equal("最小体积", quoted.Values["画质"]);
        Assert.Equal("foo=bar 另外去掉白边", quoted.Remainder);

        var unknownFirst = TemplateParameterParser.TryMatchPrompt(
            "/resize foo=bar 尺寸=800",
            templates);
        Assert.NotNull(unknownFirst);
        Assert.Empty(unknownFirst.Values);
        Assert.Equal("foo=bar 尺寸=800", unknownFirst.Remainder);

        Assert.Null(TemplateParameterParser.TryMatchPrompt("/resize", templates, requireTrailingWhitespace: true));
        Assert.NotNull(TemplateParameterParser.TryMatchPrompt("/resize ", templates, requireTrailingWhitespace: true));
    }

    [Fact]
    public void FormatInvocation_OmitsDefaultsAndRoundTripsQuotedAndMultilinePrompts()
    {
        var template = new PromptTemplate
        {
            Trigger = "/resize",
            Title = "Resize",
            Template = "Size={{尺寸:1200}} Quality={{画质:接近原图|均衡|最小体积}}\n{{input}}",
        };

        var defaultOnly = TemplateParameterParser.FormatInvocation(
            template,
            new Dictionary<string, string>
            {
                ["尺寸"] = "1200",
                ["画质"] = "接近原图",
            },
            string.Empty);
        Assert.Equal("/resize", defaultOnly);

        var formatted = TemplateParameterParser.FormatInvocation(
            template,
            new Dictionary<string, string>
            {
                ["尺寸"] = "800 x 600",
                ["画质"] = "最小体积",
            },
            "第一行\n第二行");
        Assert.Equal("/resize 尺寸=\"800 x 600\" 画质=最小体积 第一行\n第二行", formatted);

        var reparsed = TemplateParameterParser.TryMatchPrompt(formatted, [template]);
        Assert.NotNull(reparsed);
        Assert.Equal("800 x 600", reparsed.Values["尺寸"]);
        Assert.Equal("最小体积", reparsed.Values["画质"]);
        Assert.Equal("第一行\n第二行", reparsed.Remainder);
    }

    [Fact]
    public void TemplateRenderer_SubstitutesParametersDefaultsCustomChoiceValuesAndAvoidsDoubleExpansion()
    {
        var templates = new[]
        {
            new PromptTemplate
            {
                Trigger = "/export",
                Title = "Export",
                Template = "Size={{尺寸:1200}} / Again={{尺寸}} / Quality={{画质:接近原图|均衡|最小体积}}\nNote={{input}}\n{{files}}",
            },
        };

        var withDefaults = TemplateRenderer.TryRender("/export", @"D:\Work", [@"D:\Work\a.png"], templates);
        Assert.True(withDefaults.Matched);
        Assert.Contains("Size=1200 / Again=1200 / Quality=接近原图", withDefaults.RenderedText);

        var withCustom = TemplateRenderer.TryRender(
            "/export 尺寸=\"{{files}}\" 画质=无损 保留透明通道",
            @"D:\Work",
            [@"D:\Work\a.png"],
            templates);
        Assert.True(withCustom.Matched);
        // Parameter value containing {{files}} must not be re-expanded into the file list.
        Assert.Contains("Size={{files}} / Again={{files}} / Quality=无损", withCustom.RenderedText);
        Assert.Contains("Note=保留透明通道", withCustom.RenderedText);
        Assert.Contains(@"- D:\Work\a.png", withCustom.RenderedText);
    }

    [Fact]
    public void TemplateRenderer_ReportsMissingRequiredParameters()
    {
        var templates = new[]
        {
            new PromptTemplate
            {
                Trigger = "/resize",
                Title = "Resize",
                Template = "Size={{尺寸}} Format={{格式}} Note={{备注?}} Quality={{画质:接近原图|均衡}}",
            },
        };

        var missingBoth = TemplateRenderer.TryRender("/resize", @"D:\Work", [], templates);
        Assert.True(missingBoth.Matched);
        Assert.Equal(["尺寸", "格式"], missingBoth.MissingParameters);

        var missingOne = TemplateRenderer.TryRender("/resize 尺寸=1200", @"D:\Work", [], templates);
        Assert.Equal(["格式"], missingOne.MissingParameters);

        var complete = TemplateRenderer.TryRender("/resize 尺寸=1200 格式=webp", @"D:\Work", [], templates);
        Assert.Empty(complete.MissingParameters);
    }

    [Fact]
    public void BuiltInTemplates_AllParseCleanlyAndComposeWithParametersAndFollowUp()
    {
        foreach (var language in new[] { AppLanguageModes.ZhCn, AppLanguageModes.EnUs })
        {
            var templates = DefaultConfigFactory.CreateDefaultTemplates(language);
            foreach (var template in templates)
            {
                var parsed = TemplateParameterParser.Parse(template.Template);
                Assert.False(parsed.HasErrors, $"Template {template.Trigger} ({language}) has parameter errors.");
            }
        }

        var zhTemplates = DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.ZhCn);
        var composed = PromptComposer.Compose(
            @"D:\Photos",
            [@"D:\Photos\cover.png"],
            "/compress 画质=最小体积 保持长宽比",
            zhTemplates);
        Assert.Contains("画质档位：最小体积", composed);
        Assert.Contains("保持长宽比", composed);
        Assert.Contains(@"- D:\Photos\cover.png", composed);

        var payload = new InvocationPayload(
            Cwd: @"D:\Photos",
            SelectedPaths: [@"D:\Photos\cover.png"],
            Prompt: "/compress 画质=均衡",
            TargetId: "pi",
            Mode: LaunchMode.SendTask);
        var followUp = InlineOutputPolicy.FormatFollowUpCapsuleText(
            "Pi · Print",
            null,
            payload,
            zhTemplates,
            "Compressed cover.png to 120 KB.",
            isPartial: false);
        Assert.Contains("画质档位：均衡", followUp);
        Assert.Contains("Compressed cover.png to 120 KB.", followUp);
    }

    [Fact]
    public void DefaultTemplateUpgrade_UpgradesUnmodifiedBuiltInsAndPreservesEditedOnes()
    {
        var legacyZh = new[]
        {
            new PromptTemplate
            {
                Trigger = "/resize",
                Title = "批量缩放",
                Description = "按需要的尺寸导出多个版本",
                Template = "把下面这些图片按我给的尺寸导出副本。保留原图，结果放到一个新文件夹。没给尺寸就先问我。\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/convert",
                Title = "我的自定义转换",
                Description = "自定义",
                Template = "我已经手动改过这个模板。\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/compress",
                Title = "Shrink files",
                Description = "English default",
                Template = "Make the files below smaller while keeping quality close to the original. Keep the originals and save the compressed copies separately.\n{{input}}\n{{files}}",
            },
        };

        var upgraded = DefaultTemplateUpgrade.Upgrade(legacyZh);
        Assert.True(upgraded.Upgraded);
        Assert.Contains("{{尺寸}}", upgraded.Templates[0].Template);
        Assert.Equal("我已经手动改过这个模板。\n{{input}}\n{{files}}", upgraded.Templates[1].Template);
        Assert.Contains("{{quality:Near original|Balanced|Smallest}}", upgraded.Templates[2].Template);

        // Idempotent when run again on already upgraded templates.
        var secondPass = DefaultTemplateUpgrade.Upgrade(upgraded.Templates);
        Assert.False(secondPass.Upgraded);
    }

    [Fact]
    public void LauncherConfigStore_UpgradesLegacyBuiltInTemplatesOnLoadAndWritesBack()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "AgentHere.Tests." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var store = new LauncherConfigStore(tempDir);
            store.EnsureInitialized();

            var legacyTemplates = new[]
            {
                new PromptTemplate
                {
                    Trigger = "/resize",
                    Title = "Resize images",
                    Description = "Export copies at the sizes you need",
                    Template = "Export resized copies of the images below at the sizes I give. Keep the originals and save the results in a new folder. If I didn't give a size, ask me first.\n{{input}}\n{{files}}",
                },
                new PromptTemplate
                {
                    Trigger = "/custom",
                    Title = "Custom",
                    Description = "User custom",
                    Template = "Custom body {{input}}",
                },
            };
            store.SaveTemplates(legacyTemplates);

            var snapshot = store.Load();
            Assert.Contains("{{size}}", snapshot.Templates[0].Template);
            Assert.Equal("Custom body {{input}}", snapshot.Templates[1].Template);

            var persistedJson = File.ReadAllText(store.TemplatesPath);
            var persisted = JsonSerializer.Deserialize<List<PromptTemplate>>(
                persistedJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.NotNull(persisted);
            Assert.Contains("{{size}}", persisted[0].Template);
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
            }
        }
    }

    [Fact]
    public void Analyze_ReturnsAccurateSpansForBuiltInsParametersAndErrors()
    {
        const string body =
            "在 {{cwd}} 处理 {{尺寸}}（{{备注?}}，{{画质:高|中|低}}），补充 {{input}}，错误 {{files:bad}} 与 {{bad name}}\n{{files}}";

        var analysis = TemplateParameterParser.Analyze(body);
        Assert.Equal(8, analysis.Spans.Count);

        string Slice(TemplateBodySpan span) => body.Substring(span.StartIndex, span.Length);

        Assert.Equal("{{cwd}}", Slice(analysis.Spans[0]));
        Assert.Equal(TemplateBodySpanKind.Cwd, analysis.Spans[0].Kind);

        Assert.Equal("{{尺寸}}", Slice(analysis.Spans[1]));
        Assert.Equal(TemplateBodySpanKind.Parameter, analysis.Spans[1].Kind);
        Assert.True(analysis.Spans[1].Parameter?.IsRequired);

        Assert.Equal("{{备注?}}", Slice(analysis.Spans[2]));
        Assert.Equal(TemplateBodySpanKind.Parameter, analysis.Spans[2].Kind);
        Assert.False(analysis.Spans[2].Parameter?.IsRequired);

        Assert.Equal("{{画质:高|中|低}}", Slice(analysis.Spans[3]));
        Assert.Equal(TemplateBodySpanKind.Parameter, analysis.Spans[3].Kind);
        Assert.True(analysis.Spans[3].Parameter?.IsChoice);
        Assert.Equal("高", analysis.Spans[3].Parameter?.DefaultValue);

        Assert.Equal("{{input}}", Slice(analysis.Spans[4]));
        Assert.Equal(TemplateBodySpanKind.Input, analysis.Spans[4].Kind);

        Assert.Equal("{{files:bad}}", Slice(analysis.Spans[5]));
        Assert.Equal(TemplateBodySpanKind.Error, analysis.Spans[5].Kind);
        Assert.Equal(TemplateParameterErrorKind.ReservedName, analysis.Spans[5].Error?.Kind);

        Assert.Equal("{{bad name}}", Slice(analysis.Spans[6]));
        Assert.Equal(TemplateBodySpanKind.Error, analysis.Spans[6].Kind);
        Assert.Equal(TemplateParameterErrorKind.InvalidName, analysis.Spans[6].Error?.Kind);

        Assert.Equal("{{files}}", Slice(analysis.Spans[7]));
        Assert.Equal(TemplateBodySpanKind.Files, analysis.Spans[7].Kind);
    }

    [Fact]
    public void Analyze_ResolvesMergedParameterAndMarksConflictingOccurrenceAsError()
    {
        const string mergedBody = "主尺寸 {{size}}，回退 {{size:1200}}";
        var merged = TemplateParameterParser.Analyze(mergedBody);
        Assert.False(merged.ParseResult.HasErrors);
        Assert.Equal(2, merged.Spans.Count);
        Assert.All(merged.Spans, span =>
        {
            Assert.Equal(TemplateBodySpanKind.Parameter, span.Kind);
            Assert.NotNull(span.Parameter);
            Assert.False(span.Parameter!.IsRequired);
            Assert.Equal("1200", span.Parameter.DefaultValue);
        });

        const string conflictBody = "第一 {{size:800}} 第二 {{size:1200}}";
        var conflict = TemplateParameterParser.Analyze(conflictBody);
        Assert.True(conflict.ParseResult.HasErrors);
        Assert.Equal(2, conflict.Spans.Count);
        Assert.Equal(TemplateBodySpanKind.Parameter, conflict.Spans[0].Kind);
        Assert.Equal(TemplateBodySpanKind.Error, conflict.Spans[1].Kind);
        Assert.Equal(TemplateParameterErrorKind.ConflictingDefinition, conflict.Spans[1].Error?.Kind);
    }
}
