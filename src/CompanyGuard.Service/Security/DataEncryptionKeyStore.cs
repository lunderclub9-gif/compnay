using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using CompanyGuard.Service.Configuration;

namespace CompanyGuard.Service.Security;

/// <summary>
/// The data encryption key (DEK). 32 random bytes, generated once, stored only in protected
/// form, and never written to configuration, a log or source control.
/// </summary>
public sealed class DataEncryptionKeyStore
{
    private static readonly byte[] Magic = "CGDEK1"u8.ToArray();
    private const int KeyLength = 32;

    private readonly GuardPaths _paths;
    private readonly IKeyProtector _protector;

    public DataEncryptionKeyStore(GuardPaths paths, IKeyProtector protector)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public string FilePath => Path.Combine(_paths.SecretDirectory, "dek.v1.bin");

    public bool Exists => File.Exists(FilePath);

    /// <summary>Loads the existing key. Throws when the file is missing: startup must not create a second key.</summary>
    public byte[] Load()
    {
        var stored = ReadStored();
        var key = _protector.Unprotect(stored.Payload);
        if (key.Length != KeyLength)
        {
            throw new KeyUnprotectException($"The data key is {key.Length} bytes, expected {KeyLength}.");
        }

        return key;
    }

    /// <summary>
    /// Returns the existing key, or creates and stores a new one when none exists.
    /// The write is atomic: a temporary file is flushed, then renamed.
    /// </summary>
    public (byte[] Key, bool Created) LoadOrCreate()
    {
        if (Exists)
        {
            return (Load(), false);
        }

        var key = RandomNumberGenerator.GetBytes(KeyLength);
        Store(key);
        return (key, true);
    }

    /// <summary>Writes the key in protected form. Refuses to overwrite an existing key.</summary>
    public void Store(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException($"The data key must be {KeyLength} bytes.", nameof(key));
        }

        Directory.CreateDirectory(_paths.SecretDirectory);
        var protectedKey = _protector.Protect(key);
        var temporary = FilePath + ".tmp";

        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var header = BuildHeader(protectedKey.Length);
            stream.Write(header);
            stream.Write(protectedKey);
            stream.Flush(flushToDisk: true);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, FilePath, overwrite: false);
    }

    private (string Scheme, byte[] Payload) ReadStored()
    {
        var bytes = File.ReadAllBytes(FilePath);
        if (bytes.Length < Magic.Length + 4 + 2 + 8)
        {
            throw new KeyUnprotectException("The data key file is truncated.");
        }

        if (!bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new KeyUnprotectException("The data key file has an unknown format.");
        }

        var offset = Magic.Length;
        var schemeLength = bytes[offset];
        offset += 1;
        var scheme = Encoding.UTF8.GetString(bytes, offset, schemeLength);
        offset += schemeLength;
        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4));
        offset += 4;

        if (payloadLength <= 0 || offset + payloadLength != bytes.Length)
        {
            throw new KeyUnprotectException("The data key file has an inconsistent length.");
        }

        if (!string.Equals(scheme, _protector.Scheme, StringComparison.Ordinal))
        {
            throw new KeyUnprotectException($"The data key was protected with '{scheme}', this build uses '{_protector.Scheme}'.");
        }

        return (scheme, bytes[offset..]);
    }

    private byte[] BuildHeader(int payloadLength)
    {
        var scheme = Encoding.UTF8.GetBytes(_protector.Scheme);
        var header = new byte[Magic.Length + 1 + scheme.Length + 4];
        Magic.CopyTo(header, 0);
        header[Magic.Length] = (byte)scheme.Length;
        scheme.CopyTo(header, Magic.Length + 1);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(Magic.Length + 1 + scheme.Length, 4), payloadLength);
        return header;
    }
}
