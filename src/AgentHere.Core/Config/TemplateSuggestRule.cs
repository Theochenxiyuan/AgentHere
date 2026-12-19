namespace AgentHere.Core.Config;

public sealed record TemplateSuggestRule
{
    public IReadOnlyList<string> Kinds { get; init; } = [];
    public IReadOnlyList<string> Extensions { get; init; } = [];
    public int MinFiles { get; init; } = 1;

    public static bool TryNormalizeExtension(string? input, out string extension)
    {
        var value = input?.Trim().TrimStart('.').ToLowerInvariant();
        extension = string.Empty;
        if (string.IsNullOrEmpty(value) || value.EndsWith('.') || value.Contains("..") ||
            value.Any(ch => !char.IsLetterOrDigit(ch) && ch is not ('-' or '_' or '+' or '.' or '#')))
        {
            return false;
        }

        extension = "." + value;
        return true;
    }

    public static TemplateSuggestRule? Normalize(TemplateSuggestRule? rule)
    {
        if (rule is null)
        {
            return null;
        }

        var kinds = (rule.Kinds ?? []).Select(k => k?.Trim().ToLowerInvariant())
            .OfType<string>().Where(FileKinds.All.Contains).Distinct().Order(StringComparer.Ordinal).ToArray();
        var extensions = (rule.Extensions ?? [])
            .Select(e => TryNormalizeExtension(e, out var normalized) ? normalized : null)
            .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();

        // A future kind the current app cannot match must never broaden the rule to "any".
        if (kinds.Length == 0 && extensions.Length == 0 &&
            (rule.Kinds is { Count: > 0 } || rule.Extensions is { Count: > 0 }))
        {
            return null;
        }

        return new TemplateSuggestRule { Kinds = kinds, Extensions = extensions, MinFiles = Math.Max(1, rule.MinFiles) };
    }

    public bool Equals(TemplateSuggestRule? other) => other is not null &&
        MinFiles == other.MinFiles && Kinds.SequenceEqual(other.Kinds) && Extensions.SequenceEqual(other.Extensions);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MinFiles);
        foreach (var item in Kinds.Concat(Extensions))
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}

public static class FileKinds
{
    private static readonly Dictionary<string, string[]> Groups = new()
    {
        ["image"] = ".jpg .jpeg .jfif .png .gif .bmp .webp .tif .tiff .avif .heic .heif .svg .ico .jxl .dng .raw".Split(' '),
        ["video"] = ".mp4 .m4v .mkv .mov .avi .webm .wmv .flv .mpeg .mpg .ogv .3gp .m2ts .mts".Split(' '),
        ["audio"] = ".mp3 .wav .flac .aac .ogg .oga .opus .m4a .wma .aif .aiff .alac .mid .midi".Split(' '),
        ["document"] = ".pdf .doc .docx .xls .xlsx .ppt .pptx .odt .ods .odp .rtf .txt .md .markdown .csv .tsv .epub .html .htm".Split(' '),
        ["code"] = (".cs .csx .fs .vb .py .pyw .js .jsx .mjs .cjs .ts .tsx .go .rs .java .kt .swift .c .cpp .cc .cxx .h .hpp " +
                    ".php .rb .lua .gd .sql .ps1 .psm1 .bat .cmd .sh .bash .zsh .vue .svelte .dart .css .scss .html .htm " +
                    ".json .jsonc .xml .yaml .yml .toml .ini .reg .config .csproj .xaml").Split(' '),
        ["folder"] = [],
    };

    public static IReadOnlyCollection<string> All => Groups.Keys;
    public static IReadOnlyList<string> ExtensionsFor(string kind) => Groups.GetValueOrDefault(kind) ?? [];
}
