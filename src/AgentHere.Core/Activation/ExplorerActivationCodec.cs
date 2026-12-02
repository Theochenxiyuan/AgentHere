using System.Text;
using System.Text.Json;

namespace AgentHere.Core.Activation;

public static class ExplorerActivationCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(ExplorerActivationRequest request)
    {
        var normalized = ExplorerActivationValidator.Normalize(request);
        var payload = JsonSerializer.SerializeToUtf8Bytes(normalized, JsonOptions);
        if (payload.Length > ExplorerActivationProtocol.MaximumPayloadBytes)
        {
            throw new InvalidDataException("Explorer activation request exceeds maximum payload size.");
        }

        return payload;
    }

    public static ExplorerActivationRequest Deserialize(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty || payload.Length > ExplorerActivationProtocol.MaximumPayloadBytes)
        {
            throw new InvalidDataException("Explorer activation payload size is invalid.");
        }

        try
        {
            var json = StrictUtf8.GetString(payload);
            var request = JsonSerializer.Deserialize<ExplorerActivationRequest>(json, JsonOptions)
                ?? throw new InvalidDataException("Explorer activation payload is empty.");
            return ExplorerActivationValidator.Normalize(request);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Explorer activation payload is not valid JSON.", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Explorer activation payload is not valid UTF-8.", exception);
        }
    }
}
