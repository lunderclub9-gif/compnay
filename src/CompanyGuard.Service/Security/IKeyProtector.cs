namespace CompanyGuard.Service.Security;

/// <summary>
/// Protects a small secret at rest. Production uses DPAPI machine scope (V1.2 §5.3).
/// </summary>
public interface IKeyProtector
{
    /// <summary>Short scheme name, stored with the protected value so a wrong scheme fails loudly.</summary>
    string Scheme { get; }

    byte[] Protect(ReadOnlySpan<byte> plaintext);

    /// <summary>Throws <see cref="KeyUnprotectException"/> when the payload cannot be opened.</summary>
    byte[] Unprotect(ReadOnlySpan<byte> payload);
}

/// <summary>A protected value cannot be opened on this machine or by this account.</summary>
public sealed class KeyUnprotectException(string message, Exception? innerException = null)
    : Exception(message, innerException);
