using System.Security.Cryptography;
using System.Text;

namespace CompanyGuard.Service.Security;

/// <summary>
/// One encryption key, valid for one blob generation only.
/// </summary>
public sealed class BlobKeyContext : IDisposable
{
    internal BlobKeyContext(byte[] key, byte[] salt, Guid blobId, int keyVersion)
    {
        Key = key;
        Salt = salt;
        BlobId = blobId;
        KeyVersion = keyVersion;
    }

    /// <summary>32-byte AES-256 key. Derived, never stored.</summary>
    public byte[] Key { get; }

    /// <summary>16-byte random salt stored in the blob header. It makes every generation unique.</summary>
    public byte[] Salt { get; }

    public Guid BlobId { get; }

    public int KeyVersion { get; }

    public void Dispose() => CryptographicOperations.ZeroMemory(Key);
}

/// <summary>
/// Corrected ADR-005 construction. The former design (32-bit random prefix plus a 64-bit chunk
/// counter under one long-lived key) does not guarantee nonce uniqueness across blobs. This
/// construction does:
///
/// 1. A fresh 32-byte key is derived for every blob generation with HKDF-SHA-256 from the DEK,
///    a random 16-byte salt, the blob id and the key version.
/// 2. The nonce is a 96-bit counter that starts at zero for each derived key.
///
/// Because a nonce is only ever used with exactly one derived key, the (key, nonce) pair cannot
/// repeat, whatever the blob count, file size or restore history. Reaching the counter limit
/// fails closed.
/// </summary>
public static class BlobKeyDerivation
{
    public const int SaltBytes = 16;
    public const int KeyBytes = 32;

    /// <summary>
    /// Authenticated metadata for one chunk: format, key version, blob generation, salt and chunk
    /// counter. A chunk moved to another blob, another key version or another counter position
    /// fails authentication instead of decrypting.
    /// </summary>
    public static byte[] BuildAssociatedData(Guid blobId, int keyVersion, ReadOnlySpan<byte> salt, ulong counter)
    {
        if (salt.Length != SaltBytes)
        {
            throw new ArgumentException($"The salt must be {SaltBytes} bytes.", nameof(salt));
        }

        return Encoding.UTF8.GetBytes(
            $"companyguard.blob.aad|v{keyVersion}|{blobId:D}|{Convert.ToHexStringLower(salt)}|{counter.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    public static BlobKeyContext Create(ReadOnlySpan<byte> dataEncryptionKey, Guid blobId, int keyVersion, ReadOnlySpan<byte> salt = default)
    {
        if (dataEncryptionKey.Length < 16)
        {
            throw new ArgumentException("The data encryption key is too short.", nameof(dataEncryptionKey));
        }

        var useSalt = salt.IsEmpty ? RandomNumberGenerator.GetBytes(SaltBytes) : salt.ToArray();
        if (useSalt.Length != SaltBytes)
        {
            throw new ArgumentException($"The salt must be {SaltBytes} bytes.", nameof(salt));
        }

        var info = Encoding.UTF8.GetBytes($"companyguard.blob|v{keyVersion}|{blobId:D}");
        var derived = HKDF.DeriveKey(HashAlgorithmName.SHA256, dataEncryptionKey.ToArray(), KeyBytes, useSalt, info);
        return new BlobKeyContext(derived, useSalt, blobId, keyVersion);
    }
}

/// <summary>Raised when a blob needs more nonces than one derived key can safely provide.</summary>
public sealed class NonceExhaustedException()
    : Exception("The nonce counter for this blob key is exhausted. Start a new blob generation.");

/// <summary>
/// 96-bit monotonic GCM nonce. One allocator per derived key. Not thread-safe by design:
/// a blob is encrypted by one writer at a time.
/// </summary>
public sealed class GcmNonceAllocator
{
    /// <summary>2^64 - 1. A 64-bit counter can never wrap.</summary>
    public const ulong MaximumCounter = ulong.MaxValue;

    private ulong _next;

    public GcmNonceAllocator(ulong start = 0) => _next = start;

    public ulong Allocated => _next;

    /// <summary>Returns the next nonce: 4 zero bytes then the counter, big endian.</summary>
    public byte[] Next()
    {
        if (_next == MaximumCounter)
        {
            throw new NonceExhaustedException();
        }

        var nonce = new byte[12];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), _next);
        _next++;
        return nonce;
    }
}
