using System.Security.Principal;

namespace AgentHere.Desktop.Activation;

internal static class ActivationPipeName
{
    public static string ForCurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        var sid = identity.User?.Value
            ?? throw new InvalidOperationException("Unable to determine current Windows user SID.");
        return $"AgentHere.Activation.v1.{sid}";
    }
}
