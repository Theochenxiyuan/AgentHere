using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AgentHere.Desktop.Shell.Updates;

/// <param name="TrustResult">Raw <c>WinVerifyTrust</c> result.</param>
/// <param name="SignerThumbprint">SHA-1 thumbprint of the primary signer's certificate, when one was found.</param>
internal readonly record struct AuthenticodeResult(int TrustResult, string? SignerThumbprint);

internal static partial class AuthenticodeInspector
{
    private const uint UiNone = 2;
    private const uint RevokeNone = 0;
    private const uint ChoiceFile = 1;
    private const uint StateActionVerify = 1;
    private const uint StateActionClose = 2;
    private const uint RevocationCheckNone = 0x10;
    private const uint CacheOnlyUrlRetrieval = 0x1000;

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private static readonly IntPtr NoInteractiveUser = new(-1);

    public static AuthenticodeResult Inspect(string filePath)
    {
        var pathPtr = Marshal.StringToHGlobalUni(filePath);
        var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(
                new WinTrustFileInfo
                {
                    CbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                    FilePath = pathPtr,
                },
                fileInfoPtr,
                fDeleteOld: false);

            var data = new WinTrustData
            {
                CbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = UiNone,
                RevocationChecks = RevokeNone,
                UnionChoice = ChoiceFile,
                File = fileInfoPtr,
                StateAction = StateActionVerify,
                ProvFlags = RevocationCheckNone | CacheOnlyUrlRetrieval,
            };
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(NoInteractiveUser, ref action, ref data);
            try
            {
                return new AuthenticodeResult(result, ReadSignerThumbprint(data.StateData));
            }
            finally
            {
                data.StateAction = StateActionClose;
                _ = WinVerifyTrust(NoInteractiveUser, ref action, ref data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(fileInfoPtr);
            Marshal.FreeHGlobal(pathPtr);
        }
    }

    private static string? ReadSignerThumbprint(IntPtr stateData)
    {
        if (stateData == IntPtr.Zero)
        {
            return null;
        }

        var provData = WTHelperProvDataFromStateData(stateData);
        var signer = provData == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provData, 0, false, 0);
        var providerCert = signer == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signer, 0);
        if (providerCert == IntPtr.Zero)
        {
            return null;
        }

        // CRYPT_PROVIDER_CERT starts with a DWORD size followed by the pointer-aligned PCCERT_CONTEXT.
        var certContextPtr = Marshal.ReadIntPtr(providerCert, IntPtr.Size);
        if (certContextPtr == IntPtr.Zero)
        {
            return null;
        }

        var context = Marshal.PtrToStructure<CertContext>(certContextPtr);
        if (context.CertEncoded == IntPtr.Zero || context.CertEncodedLength == 0)
        {
            return null;
        }

        var encoded = new byte[context.CertEncodedLength];
        Marshal.Copy(context.CertEncoded, encoded, 0, encoded.Length);
        return Convert.ToHexString(SHA1.HashData(encoded));
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr hwnd, ref Guid actionId, ref WinTrustData data);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperProvDataFromStateData(IntPtr stateData);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvSignerFromChain(
        IntPtr provData,
        uint signerIndex,
        [MarshalAs(UnmanagedType.Bool)] bool counterSigner,
        uint counterSignerIndex);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint certIndex);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint CbStruct;
        public IntPtr FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint CbStruct;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CertContext
    {
        public uint CertEncodingType;
        public IntPtr CertEncoded;
        public uint CertEncodedLength;
        public IntPtr CertInfo;
        public IntPtr CertStore;
    }
}
