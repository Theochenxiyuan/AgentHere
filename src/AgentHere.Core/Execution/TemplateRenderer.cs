using System.Text;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public sealed record TemplateRenderResult(
    bool Matched,
    string RenderedText,
    bool IncludedFilesPlaceholder,
    IReadOnlyList<string>? MissingRequiredParameters = null)
{
    public IReadOnlyList<string> MissingParameters => MissingRequiredParameters ?? [];
}

public static class TemplateRenderer
{
    public static TemplateRenderResult TryRender(
        string rawPrompt,
        string cwd,
        IReadOnlyList<string> selectedPaths,
        IReadOnlyList<PromptTemplate> templates)
    {
        var match = TemplateParameterParser.TryMatchPrompt(rawPrompt, templates);
        if (match is null)
        {
            return new TemplateRenderResult(false, rawPrompt, false);
        }

        var body = match.Template.Template;
        var (parseResult, tokens) = TemplateParameterParser.ParseInternal(body);
        var filesText = FormatFilesBlock(cwd, selectedPaths);
        var includedFiles = tokens.Any(t => t.Kind == TemplatePlaceholderKind.Files);

        var parameterDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in parseResult.Parameters)
        {
            parameterDefaults[parameter.Name] = parameter.DefaultValue;
        }

        var missingRequired = TemplateParameterParser.GetMissingRequiredParameters(parseResult.Parameters, match.Values);
        var rendered = RenderTokens(body, tokens, cwd, filesText, match.Remainder, parameterDefaults, match.Values);
        rendered = NormalizeBlankLines(rendered);
        return new TemplateRenderResult(true, rendered, includedFiles, missingRequired);
    }

    public static string FormatFilesBlock(string cwd, IReadOnlyList<string> selectedPaths)
    {
        if (selectedPaths.Count == 0)
        {
            return string.Empty;
        }

        var lines = selectedPaths
            .Select(path => ImageFileTypes.IsImagePath(path)
                ? $"- {ImageFileTypes.ToAbsolutePath(cwd, path)}"
                : $"- {ContextSelectionNormalizer.ToContextDisplayPath(cwd, path)}");
        return string.Join("\n", lines);
    }

    private static string RenderTokens(
        string body,
        IReadOnlyList<TemplatePlaceholderToken> tokens,
        string cwd,
        string filesText,
        string remainder,
        Dictionary<string, string> parameterDefaults,
        IReadOnlyDictionary<string, string> providedValues)
    {
        if (tokens.Count == 0)
        {
            return body;
        }

        var builder = new StringBuilder(body.Length + 64);
        var cursor = 0;

        foreach (var token in tokens)
        {
            if (token.StartIndex > cursor)
            {
                builder.Append(body, cursor, token.StartIndex - cursor);
            }

            switch (token.Kind)
            {
                case TemplatePlaceholderKind.Cwd:
                    builder.Append(cwd);
                    break;
                case TemplatePlaceholderKind.Files:
                    builder.Append(filesText);
                    break;
                case TemplatePlaceholderKind.Input:
                    builder.Append(remainder);
                    break;
                case TemplatePlaceholderKind.Parameter:
                    builder.Append(ResolveParameterValue(token.ParameterName!, parameterDefaults, providedValues));
                    break;
            }

            cursor = token.StartIndex + token.Length;
        }

        if (cursor < body.Length)
        {
            builder.Append(body, cursor, body.Length - cursor);
        }

        return builder.ToString();
    }

    private static string ResolveParameterValue(
        string parameterName,
        Dictionary<string, string> parameterDefaults,
        IReadOnlyDictionary<string, string> providedValues)
    {
        if (providedValues.TryGetValue(parameterName, out var provided) && !string.IsNullOrWhiteSpace(provided))
        {
            return provided.Trim();
        }

        return parameterDefaults.TryGetValue(parameterName, out var fallback)
            ? fallback
            : string.Empty;
    }

    private static string NormalizeBlankLines(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        while (normalized.Contains("\n\n\n", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        }

        return normalized.Trim();
    }
}
