namespace AgentHere.Core.Activation;

public static class ExplorerActivationValidator
{
    private static readonly char[] InvalidPathCharacters = [.. Path.GetInvalidPathChars(), '\0'];

    public static ExplorerActivationRequest Normalize(ExplorerActivationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ProtocolVersion != ExplorerActivationProtocol.Version)
        {
            throw new InvalidDataException($"Unsupported Explorer activation protocol version {request.ProtocolVersion}.");
        }

        if (request.RequestId == Guid.Empty)
        {
            throw new InvalidDataException("Explorer activation request is missing requestId.");
        }

        if (request.SelectedPaths is null)
        {
            throw new InvalidDataException("Explorer activation request is missing selectedPaths.");
        }

        if (request.SelectedPaths.Count > ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            throw new InvalidDataException($"At most {ExplorerActivationProtocol.MaximumSelectedPathCount} selected paths are supported.");
        }

        var workingDirectory = NormalizeAbsolutePath(request.WorkingDirectory, "workingDirectory");
        var selectedPaths = request.SelectedPaths
            .Select((path, index) => NormalizeAbsolutePath(path, $"selectedPaths[{index}]"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => !string.Equals(path, workingDirectory, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (string.IsNullOrWhiteSpace(request.InvocationKind) || request.InvocationKind.Length > 64)
        {
            throw new InvalidDataException("Explorer activation request has an invalid invocationKind.");
        }

        if (request.Timestamp == default)
        {
            throw new InvalidDataException("Explorer activation request is missing timestamp.");
        }

        if (request.TotalSelectedCount is < 0)
        {
            throw new InvalidDataException("Explorer activation request has an invalid totalSelectedCount.");
        }

        int? normalizedTotalSelectedCount = request.TotalSelectedCount is > 0
            ? Math.Max(request.TotalSelectedCount.Value, selectedPaths.Length)
            : null;

        return request with
        {
            WorkingDirectory = workingDirectory,
            SelectedPaths = selectedPaths,
            InvocationKind = request.InvocationKind.Trim(),
            Timestamp = request.Timestamp.ToUniversalTime(),
            TotalSelectedCount = normalizedTotalSelectedCount,
            Prefill = NormalizePrefill(request.Prefill),
        };
    }

    public static LaunchPrefill? NormalizePrefill(LaunchPrefill? prefill)
    {
        if (prefill is null)
        {
            return null;
        }

        var prompt = string.IsNullOrWhiteSpace(prefill.Prompt) ? null : prefill.Prompt;
        if (prompt is not null && (prompt.Length > LaunchPrefill.MaxPromptLength || prompt.Contains('\0')))
        {
            throw new InvalidDataException("Explorer activation request has an invalid prefill prompt.");
        }

        if (prefill.MissingPathCount < 0)
        {
            throw new InvalidDataException("Explorer activation request has an invalid prefill missingPathCount.");
        }

        var firstMissingPath = prefill.MissingPathCount > 0
            ? NormalizePrefillText(prefill.FirstMissingPath, LaunchPrefill.MaxMissingPathLength, "firstMissingPath")
            : null;

        var normalized = new LaunchPrefill(
            Prompt: prompt,
            Target: NormalizePrefillText(prefill.Target, LaunchPrefill.MaxNameLength, "target"),
            Template: NormalizePrefillText(prefill.Template, LaunchPrefill.MaxNameLength, "template"),
            MissingPathCount: prefill.MissingPathCount,
            FirstMissingPath: firstMissingPath);
        return normalized.IsEmpty ? null : normalized;
    }

    private static string? NormalizePrefillText(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength || trimmed.Any(char.IsControl))
        {
            throw new InvalidDataException($"Explorer activation request has an invalid prefill {fieldName}.");
        }

        return trimmed;
    }

    public static string NormalizeAbsolutePath(string? path, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(InvalidPathCharacters) >= 0)
        {
            throw new InvalidDataException($"Explorer activation field '{fieldName}' is invalid.");
        }

        try
        {
            if (!Path.IsPathFullyQualified(path))
            {
                throw new InvalidDataException($"Explorer activation field '{fieldName}' must be an absolute path.");
            }

            var normalized = Path.GetFullPath(path);
            var root = Path.GetPathRoot(normalized);
            return string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase)
                ? normalized
                : Path.TrimEndingDirectorySeparator(normalized);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidDataException($"Explorer activation field '{fieldName}' is invalid.", exception);
        }
    }
}
