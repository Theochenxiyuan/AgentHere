using System.Text;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public sealed record TemplateParameterDefinition(
    string Name,
    string DefaultValue,
    IReadOnlyList<string> Options,
    bool IsRequired = false)
{
    public bool IsChoice => Options.Count > 0;
    public bool HasDefault => !string.IsNullOrEmpty(DefaultValue);
}

public enum TemplateParameterErrorKind
{
    ReservedName,
    InvalidName,
    EmptyOption,
    DuplicateOption,
    ConflictingDefinition,
}

public sealed record TemplateParameterValidationError(
    TemplateParameterErrorKind Kind,
    string Token,
    string? Name = null);

public sealed record TemplateParameterParseResult(
    IReadOnlyList<TemplateParameterDefinition> Parameters,
    IReadOnlyList<TemplateParameterValidationError> Errors)
{
    public bool HasErrors => Errors.Count > 0;
    public bool HasParameters => Parameters.Count > 0;
}

public enum TemplateBodySpanKind
{
    Cwd,
    Files,
    Input,
    Parameter,
    Error,
}

public sealed record TemplateBodySpan(
    int StartIndex,
    int Length,
    TemplateBodySpanKind Kind,
    TemplateParameterDefinition? Parameter = null,
    TemplateParameterValidationError? Error = null);

public sealed record TemplateBodyAnalysis(
    TemplateParameterParseResult ParseResult,
    IReadOnlyList<TemplateBodySpan> Spans);

public sealed record TemplateInvocationMatch(
    PromptTemplate Template,
    IReadOnlyList<TemplateParameterDefinition> Parameters,
    IReadOnlyDictionary<string, string> Values,
    string Remainder);

internal enum TemplatePlaceholderKind
{
    Cwd,
    Files,
    Input,
    Parameter,
}

internal sealed record TemplatePlaceholderToken(
    int StartIndex,
    int Length,
    TemplatePlaceholderKind Kind,
    string? ParameterName);

public static class TemplateParameterParser
{
    public const int MaxParameterNameLength = 24;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cwd",
        "files",
        "input",
    };

    public static TemplateParameterParseResult Parse(string? templateBody) =>
        AnalyzeInternal(templateBody).Analysis.ParseResult;

    public static TemplateBodyAnalysis Analyze(string? templateBody) =>
        AnalyzeInternal(templateBody).Analysis;

    internal static (TemplateParameterParseResult Result, IReadOnlyList<TemplatePlaceholderToken> Tokens) ParseInternal(
        string? templateBody)
    {
        var (analysis, tokens) = AnalyzeInternal(templateBody);
        return (analysis.ParseResult, tokens);
    }

    private static (TemplateBodyAnalysis Analysis, IReadOnlyList<TemplatePlaceholderToken> Tokens) AnalyzeInternal(
        string? templateBody)
    {
        if (string.IsNullOrEmpty(templateBody))
        {
            return (new TemplateBodyAnalysis(new TemplateParameterParseResult([], []), []), []);
        }

        var orderedKeys = new List<string>();
        var definitions = new Dictionary<string, MutableParameter>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<TemplateParameterValidationError>();
        var tokens = new List<TemplatePlaceholderToken>();
        var rawSpans = new List<RawSpan>();

        var index = 0;
        while (index < templateBody.Length)
        {
            var open = templateBody.IndexOf("{{", index, StringComparison.Ordinal);
            if (open < 0)
            {
                break;
            }

            var close = FindTokenClose(templateBody, open + 2, out var nextOpen);
            if (close < 0)
            {
                index = nextOpen >= 0 ? nextOpen : open + 2;
                continue;
            }

            var length = (close + 2) - open;
            var rawToken = templateBody.Substring(open, length);
            var inner = templateBody.Substring(open + 2, close - (open + 2));
            index = close + 2;

            var colonIndex = inner.IndexOf(':');
            if (colonIndex < 0)
            {
                if (TryMatchBuiltInPlaceholder(inner, out var builtInKind))
                {
                    tokens.Add(new TemplatePlaceholderToken(open, length, builtInKind, null));
                    rawSpans.Add(new RawSpan(open, length, MapBuiltInSpanKind(builtInKind), null, null));
                    continue;
                }

                var isOptionalShorthand = inner.EndsWith('?');
                var rawName = isOptionalShorthand ? inner[..^1] : inner;

                if (ReservedNames.Contains(rawName.Trim()))
                {
                    var error = new TemplateParameterValidationError(
                        TemplateParameterErrorKind.ReservedName,
                        rawToken,
                        rawName.Trim());
                    errors.Add(error);
                    rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                    continue;
                }

                if (!IsValidParameterName(rawName))
                {
                    var error = new TemplateParameterValidationError(
                        TemplateParameterErrorKind.InvalidName,
                        rawToken,
                        rawName);
                    errors.Add(error);
                    rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                    continue;
                }

                var canonicalName = MergeParameter(
                    orderedKeys,
                    definitions,
                    errors,
                    rawToken,
                    rawName,
                    hasSpec: isOptionalShorthand,
                    defaultValue: string.Empty,
                    options: [],
                    out var conflictError);
                tokens.Add(new TemplatePlaceholderToken(open, length, TemplatePlaceholderKind.Parameter, canonicalName));
                rawSpans.Add(conflictError is not null
                    ? new RawSpan(open, length, TemplateBodySpanKind.Error, canonicalName, conflictError)
                    : new RawSpan(open, length, TemplateBodySpanKind.Parameter, canonicalName, null));
                continue;
            }

            var name = inner[..colonIndex];
            var spec = inner[(colonIndex + 1)..];

            if (ReservedNames.Contains(name.Trim()))
            {
                var error = new TemplateParameterValidationError(
                    TemplateParameterErrorKind.ReservedName,
                    rawToken,
                    name.Trim());
                errors.Add(error);
                rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                continue;
            }

            if (!IsValidParameterName(name))
            {
                var error = new TemplateParameterValidationError(
                    TemplateParameterErrorKind.InvalidName,
                    rawToken,
                    name);
                errors.Add(error);
                rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                continue;
            }

            if (spec.Contains('|', StringComparison.Ordinal))
            {
                var segments = spec.Split('|');
                var parsedOptions = new List<string>(segments.Length);
                var seenOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var hasEmpty = false;
                var hasDuplicate = false;

                foreach (var segment in segments)
                {
                    var trimmed = segment.Trim();
                    if (trimmed.Length == 0)
                    {
                        hasEmpty = true;
                        break;
                    }

                    if (!seenOptions.Add(trimmed))
                    {
                        hasDuplicate = true;
                        break;
                    }

                    parsedOptions.Add(trimmed);
                }

                if (hasEmpty)
                {
                    var error = new TemplateParameterValidationError(
                        TemplateParameterErrorKind.EmptyOption,
                        rawToken,
                        name);
                    errors.Add(error);
                    rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                    continue;
                }

                if (hasDuplicate)
                {
                    var error = new TemplateParameterValidationError(
                        TemplateParameterErrorKind.DuplicateOption,
                        rawToken,
                        name);
                    errors.Add(error);
                    rawSpans.Add(new RawSpan(open, length, TemplateBodySpanKind.Error, null, error));
                    continue;
                }

                var canonicalName = MergeParameter(
                    orderedKeys,
                    definitions,
                    errors,
                    rawToken,
                    name,
                    hasSpec: true,
                    defaultValue: parsedOptions[0],
                    options: parsedOptions,
                    out var conflictError);
                tokens.Add(new TemplatePlaceholderToken(open, length, TemplatePlaceholderKind.Parameter, canonicalName));
                rawSpans.Add(conflictError is not null
                    ? new RawSpan(open, length, TemplateBodySpanKind.Error, canonicalName, conflictError)
                    : new RawSpan(open, length, TemplateBodySpanKind.Parameter, canonicalName, null));
            }
            else
            {
                var defaultValue = spec.Trim();
                var canonicalName = MergeParameter(
                    orderedKeys,
                    definitions,
                    errors,
                    rawToken,
                    name,
                    hasSpec: true,
                    defaultValue: defaultValue,
                    options: [],
                    out var conflictError);
                tokens.Add(new TemplatePlaceholderToken(open, length, TemplatePlaceholderKind.Parameter, canonicalName));
                rawSpans.Add(conflictError is not null
                    ? new RawSpan(open, length, TemplateBodySpanKind.Error, canonicalName, conflictError)
                    : new RawSpan(open, length, TemplateBodySpanKind.Parameter, canonicalName, null));
            }
        }

        var resolvedLookup = new Dictionary<string, TemplateParameterDefinition>(orderedKeys.Count, StringComparer.OrdinalIgnoreCase);
        var parameters = new TemplateParameterDefinition[orderedKeys.Count];
        for (var i = 0; i < orderedKeys.Count; i++)
        {
            var def = definitions[orderedKeys[i]].ToDefinition();
            parameters[i] = def;
            resolvedLookup[def.Name] = def;
        }

        var spans = new TemplateBodySpan[rawSpans.Count];
        for (var i = 0; i < rawSpans.Count; i++)
        {
            var raw = rawSpans[i];
            var def = raw.ParameterName is not null && resolvedLookup.TryGetValue(raw.ParameterName, out var found)
                ? found
                : null;
            spans[i] = new TemplateBodySpan(raw.StartIndex, raw.Length, raw.Kind, def, raw.Error);
        }

        return (new TemplateBodyAnalysis(new TemplateParameterParseResult(parameters, errors), spans), tokens);
    }

    public static IReadOnlyList<string> GetMissingRequiredParameters(
        IReadOnlyList<TemplateParameterDefinition> parameters,
        IReadOnlyDictionary<string, string>? values)
    {
        if (parameters.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, string>? lookup = null;
        if (values is { Count: > 0 })
        {
            lookup = values as Dictionary<string, string> is { Comparer: { } comparer } &&
                     ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase)
                ? values
                : BuildCaseInsensitiveLookup(values);
        }

        List<string>? missing = null;
        foreach (var parameter in parameters)
        {
            if (!parameter.IsRequired)
            {
                continue;
            }

            if (lookup is not null &&
                lookup.TryGetValue(parameter.Name, out var rawValue) &&
                !string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            missing ??= [];
            missing.Add(parameter.Name);
        }

        return missing is null ? [] : missing;
    }

    public static bool IsValidParameterName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxParameterNameLength)
        {
            return false;
        }

        foreach (var ch in name)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not ('_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    public static TemplateInvocationMatch? TryMatchPrompt(
        string? rawPrompt,
        IReadOnlyList<PromptTemplate> templates,
        bool requireTrailingWhitespace = false)
    {
        if (string.IsNullOrWhiteSpace(rawPrompt) || templates.Count == 0)
        {
            return null;
        }

        var trimmedStart = rawPrompt.TrimStart();
        if (!trimmedStart.StartsWith('/'))
        {
            return null;
        }

        var separatorIndex = -1;
        for (var i = 0; i < trimmedStart.Length; i++)
        {
            if (char.IsWhiteSpace(trimmedStart[i]))
            {
                separatorIndex = i;
                break;
            }
        }

        string token;
        string afterTrigger;
        if (separatorIndex < 0)
        {
            if (requireTrailingWhitespace)
            {
                return null;
            }

            token = trimmedStart;
            afterTrigger = string.Empty;
        }
        else
        {
            token = trimmedStart[..separatorIndex];
            afterTrigger = trimmedStart[separatorIndex..];
        }

        var template = templates.FirstOrDefault(t =>
            string.Equals(t.Trigger, token, StringComparison.OrdinalIgnoreCase));
        if (template is null)
        {
            return null;
        }

        var parseResult = Parse(template.Template);
        var (values, remainder) = ParseAssignments(afterTrigger, parseResult.Parameters);
        return new TemplateInvocationMatch(template, parseResult.Parameters, values, remainder);
    }

    public static string FormatInvocation(
        PromptTemplate template,
        IReadOnlyDictionary<string, string>? parameterValues,
        string? remainder)
    {
        ArgumentNullException.ThrowIfNull(template);

        var parameters = Parse(template.Template).Parameters;
        var builder = new StringBuilder(template.Trigger);

        if (parameters.Count > 0 && parameterValues is { Count: > 0 })
        {
            var lookup = parameterValues as Dictionary<string, string> is { Comparer: { } comparer } &&
                         ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase)
                ? parameterValues
                : BuildCaseInsensitiveLookup(parameterValues);

            foreach (var parameter in parameters)
            {
                if (!lookup.TryGetValue(parameter.Name, out var rawValue))
                {
                    continue;
                }

                var trimmed = rawValue?.Trim() ?? string.Empty;
                if (trimmed.Length == 0 || string.Equals(trimmed, parameter.DefaultValue, StringComparison.Ordinal))
                {
                    continue;
                }

                builder.Append(' ');
                builder.Append(parameter.Name);
                builder.Append('=');
                builder.Append(FormatAssignmentValue(trimmed));
            }
        }

        var trimmedRemainder = remainder?.Trim() ?? string.Empty;
        if (trimmedRemainder.Length > 0)
        {
            builder.Append(' ');
            builder.Append(trimmedRemainder);
        }

        return builder.ToString();
    }

    public static string FormatAssignmentValue(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        var needsQuotes = false;
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch is '"' or '\\')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 4);
        builder.Append('"');
        foreach (var ch in value)
        {
            if (ch is '\\' or '"')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        builder.Append('"');
        return builder.ToString();
    }

    private static (IReadOnlyDictionary<string, string> Values, string Remainder) ParseAssignments(
        string afterTrigger,
        IReadOnlyList<TemplateParameterDefinition> parameters)
    {
        if (string.IsNullOrWhiteSpace(afterTrigger))
        {
            return (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), string.Empty);
        }

        if (parameters.Count == 0)
        {
            return (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), afterTrigger.Trim());
        }

        var paramLookup = new Dictionary<string, TemplateParameterDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in parameters)
        {
            paramLookup[parameter.Name] = parameter;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pos = 0;

        while (pos < afterTrigger.Length)
        {
            while (pos < afterTrigger.Length && afterTrigger[pos] is ' ' or '\t')
            {
                pos++;
            }

            if (pos >= afterTrigger.Length || afterTrigger[pos] is '\r' or '\n')
            {
                break;
            }

            if (!TryReadAssignment(afterTrigger, pos, paramLookup, out var canonicalName, out var parsedValue, out var nextPos))
            {
                break;
            }

            values[canonicalName] = parsedValue;
            pos = nextPos;
        }

        var remainder = pos < afterTrigger.Length ? afterTrigger[pos..].Trim() : string.Empty;
        return (values, remainder);
    }

    private static bool TryReadAssignment(
        string text,
        int start,
        Dictionary<string, TemplateParameterDefinition> paramLookup,
        out string canonicalName,
        out string value,
        out int nextPos)
    {
        canonicalName = string.Empty;
        value = string.Empty;
        nextPos = start;

        var eqIndex = -1;
        for (var i = start; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '=')
            {
                eqIndex = i;
                break;
            }

            if (char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        if (eqIndex <= start)
        {
            return false;
        }

        var key = text[start..eqIndex];
        if (!paramLookup.TryGetValue(key, out var definition))
        {
            return false;
        }

        var valStart = eqIndex + 1;
        if (valStart < text.Length && text[valStart] == '"')
        {
            var builder = new StringBuilder();
            var i = valStart + 1;
            var closed = false;
            while (i < text.Length)
            {
                var ch = text[i];
                if (ch == '\\' && i + 1 < text.Length && text[i + 1] is '"' or '\\')
                {
                    builder.Append(text[i + 1]);
                    i += 2;
                    continue;
                }

                if (ch == '"')
                {
                    closed = true;
                    i++;
                    break;
                }

                if (ch is '\r' or '\n')
                {
                    break;
                }

                builder.Append(ch);
                i++;
            }

            if (closed && i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                return false;
            }

            canonicalName = definition.Name;
            value = builder.ToString();
            nextPos = i;
            return true;
        }

        var end = valStart;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        canonicalName = definition.Name;
        value = text[valStart..end];
        nextPos = end;
        return true;
    }

    private static int FindTokenClose(string text, int start, out int nextOpen)
    {
        nextOpen = -1;
        for (var i = start; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is '\r' or '\n')
            {
                return -1;
            }

            if (ch == '{' && i + 1 < text.Length && text[i + 1] == '{')
            {
                nextOpen = i;
                return -1;
            }

            if (ch == '}' && i + 1 < text.Length && text[i + 1] == '}')
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryMatchBuiltInPlaceholder(string inner, out TemplatePlaceholderKind kind)
    {
        if (string.Equals(inner, "cwd", StringComparison.Ordinal))
        {
            kind = TemplatePlaceholderKind.Cwd;
            return true;
        }

        if (string.Equals(inner, "files", StringComparison.Ordinal))
        {
            kind = TemplatePlaceholderKind.Files;
            return true;
        }

        if (string.Equals(inner, "input", StringComparison.Ordinal))
        {
            kind = TemplatePlaceholderKind.Input;
            return true;
        }

        kind = default;
        return false;
    }

    private static TemplateBodySpanKind MapBuiltInSpanKind(TemplatePlaceholderKind kind) =>
        kind switch
        {
            TemplatePlaceholderKind.Cwd => TemplateBodySpanKind.Cwd,
            TemplatePlaceholderKind.Files => TemplateBodySpanKind.Files,
            _ => TemplateBodySpanKind.Input,
        };

    private static string MergeParameter(
        List<string> orderedKeys,
        Dictionary<string, MutableParameter> definitions,
        List<TemplateParameterValidationError> errors,
        string rawToken,
        string name,
        bool hasSpec,
        string defaultValue,
        IReadOnlyList<string> options,
        out TemplateParameterValidationError? conflictError)
    {
        conflictError = null;
        if (!definitions.TryGetValue(name, out var existing))
        {
            orderedKeys.Add(name);
            definitions[name] = new MutableParameter(name, hasSpec, defaultValue, options);
            return name;
        }

        if (!existing.HasSpec && hasSpec)
        {
            existing.HasSpec = true;
            existing.DefaultValue = defaultValue;
            existing.Options = options;
        }
        else if (existing.HasSpec && hasSpec && !SpecsEqual(existing.DefaultValue, existing.Options, defaultValue, options))
        {
            conflictError = new TemplateParameterValidationError(
                TemplateParameterErrorKind.ConflictingDefinition,
                rawToken,
                existing.Name);
            errors.Add(conflictError);
        }

        return existing.Name;
    }

    private static bool SpecsEqual(
        string leftDefault,
        IReadOnlyList<string> leftOptions,
        string rightDefault,
        IReadOnlyList<string> rightOptions)
    {
        if (!string.Equals(leftDefault, rightDefault, StringComparison.Ordinal) ||
            leftOptions.Count != rightOptions.Count)
        {
            return false;
        }

        for (var i = 0; i < leftOptions.Count; i++)
        {
            if (!string.Equals(leftOptions[i], rightOptions[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static Dictionary<string, string> BuildCaseInsensitiveLookup(IReadOnlyDictionary<string, string> source)
    {
        var copy = new Dictionary<string, string>(source.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in source)
        {
            copy[key] = value;
        }

        return copy;
    }

    private readonly record struct RawSpan(
        int StartIndex,
        int Length,
        TemplateBodySpanKind Kind,
        string? ParameterName,
        TemplateParameterValidationError? Error);

    private sealed class MutableParameter(
        string name,
        bool hasSpec,
        string defaultValue,
        IReadOnlyList<string> options)
    {
        public string Name { get; } = name;
        public bool HasSpec { get; set; } = hasSpec;
        public string DefaultValue { get; set; } = defaultValue;
        public IReadOnlyList<string> Options { get; set; } = options;

        public TemplateParameterDefinition ToDefinition() => new(Name, DefaultValue, Options, IsRequired: !HasSpec);
    }
}
