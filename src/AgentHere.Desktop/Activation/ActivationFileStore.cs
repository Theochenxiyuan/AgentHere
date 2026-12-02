using System.IO;
using AgentHere.Core.Activation;

namespace AgentHere.Desktop.Activation;

internal static class ActivationFileStore
{
    private const string ActivationFileArgument = "--activation-file";

    public static ExplorerActivationRequest? ReadFromArguments(IReadOnlyList<string> arguments)
    {
        var argumentIndex = -1;
        for (var index = 0; index < arguments.Count; index++)
        {
            if (string.Equals(arguments[index], ActivationFileArgument, StringComparison.OrdinalIgnoreCase))
            {
                argumentIndex = index;
                break;
            }
        }

        if (argumentIndex < 0)
        {
            return null;
        }

        if (argumentIndex + 1 >= arguments.Count)
        {
            throw new InvalidDataException("--activation-file requires a file path.");
        }

        var path = ValidatePath(arguments[argumentIndex + 1]);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > ExplorerActivationProtocol.MaximumPayloadBytes)
            {
                throw new InvalidDataException("Explorer activation file does not exist or has an invalid size.");
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidDataException("Explorer activation file cannot be a reparse point.");
            }

            return ExplorerActivationCodec.Deserialize(File.ReadAllBytes(path));
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static string ValidatePath(string path)
    {
        var activationDirectory = Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AgentHere",
            "activations"));
        var candidate = Path.GetFullPath(path);
        if (!string.Equals(
                Path.GetDirectoryName(candidate),
                activationDirectory,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Explorer activation file is outside the trusted directory.");
        }

        if (!string.Equals(Path.GetExtension(candidate), ".json", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(Path.GetFileNameWithoutExtension(candidate), out _))
        {
            throw new InvalidDataException("Explorer activation file name is invalid.");
        }

        return candidate;
    }
}
