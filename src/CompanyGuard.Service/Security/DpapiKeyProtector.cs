using System.Security.Cryptography;

namespace CompanyGuard.Service.Security;

/// <summary>
/// DPAPI machine-scope protector. Every service machine can read the value; a copy of the file
/// on another machine cannot be opened. This is the production scheme.
/// </summary>
public sealed class DpapiKeyProtector : IKeyProtector
{
    /// <summary>Extra entropy, so another DPAPI user cannot unprotect the same blob by accident.</summary>
    private static readonly byte[] Entropy = "COMPANYGUARD|DEK|v1"u8.ToArray();

    public string Scheme => "dpapi-machine";

    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI is available on Windows only.");
        }

        return ProtectedData.Protect(plaintext.ToArray(), Entropy, DataProtectionScope.LocalMachine);
    }

    public byte[] Unprotect(ReadOnlySpan<byte> payload)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI is available on Windows only.");
        }

        try
        {
            return ProtectedData.Unprotect(payload.ToArray(), Entropy, DataProtectionScope.LocalMachine);
        }
        catch (CryptographicException exception)
        {
            throw new KeyUnprotectException("The value is not protected for this machine.", exception);
        }
    }
}
