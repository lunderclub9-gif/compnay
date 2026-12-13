using System.Security.Cryptography;

namespace CompanyGuard.Service.Security;

/// <summary>
/// Test and development protector. It encrypts with a machine-local key file, so it proves the
/// storage logic without DPAPI. It is refused unless <see cref="AllowVariable"/> is set, and it
/// is never used by the installed service.
/// </summary>
public sealed class FileKeyProtector : IKeyProtector
{
    public const string AllowVariable = "COMPANYGUARD_ALLOW_FILE_KEY_PROTECTOR";
    private const string KeyFileName = ".devprotect.key";

    private readonly string _keyPath;
    private readonly byte[] _key;

    private FileKeyProtector(string keyPath, byte[] key)
    {
        _keyPath = keyPath;
        _key = key;
    }

    public string Scheme => "file-dev";

    public static FileKeyProtector Create(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory.CreateDirectory(directory);
        var keyPath = Path.Combine(directory, KeyFileName);

        if (File.Exists(keyPath))
        {
            var existing = File.ReadAllBytes(keyPath);
            if (existing.Length != 32)
            {
                throw new KeyUnprotectException("The development key file is not 32 bytes.");
            }

            return new FileKeyProtector(keyPath, existing);
        }

        var key = RandomNumberGenerator.GetBytes(32);
        var temporary = keyPath + ".tmp";
        File.WriteAllBytes(temporary, key);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, keyPath, overwrite: false);
        return new FileKeyProtector(keyPath, key);
    }

    /// <summary>True when the installed service must refuse this protector.</summary>
    public static bool IsRefusedInProduction() =>
        !string.Equals(Environment.GetEnvironmentVariable(AllowVariable), "1", StringComparison.Ordinal);

    public string KeyPath => _keyPath;

    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var output = new byte[12 + 16 + ciphertext.Length];
        nonce.CopyTo(output, 0);
        tag.CopyTo(output, 12);
        ciphertext.CopyTo(output, 28);
        return output;
    }

    public byte[] Unprotect(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 28)
        {
            throw new KeyUnprotectException("The protected value is truncated.");
        }

        var plaintext = new byte[payload.Length - 28];
        try
        {
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(payload[..12], payload[28..], payload.Slice(12, 16), plaintext);
            return plaintext;
        }
        catch (CryptographicException exception)
        {
            throw new KeyUnprotectException("The protected value cannot be opened.", exception);
        }
    }
}
