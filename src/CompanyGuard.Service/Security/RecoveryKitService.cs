using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompanyGuard.Service.Security;

/// <summary>One recovery kit file. The data key is inside, sealed with a key derived from the passphrase.</summary>
public sealed class RecoveryKitDocument
{
    // Every member is required on read: a file that lacks one is not a kit, and must not be
    // mistaken for one because a property initialiser filled the gap with a default value.
    [JsonRequired][JsonPropertyName("format")] public string Format { get; set; } = RecoveryKitService.FormatName;
    [JsonRequired][JsonPropertyName("version")] public int Version { get; set; } = RecoveryKitService.FormatVersion;
    [JsonRequired][JsonPropertyName("kitId")] public string KitId { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("createdAtUtc")] public string CreatedAtUtc { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("machineName")] public string MachineName { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("keyVersion")] public int KeyVersion { get; set; } = 1;
    [JsonRequired][JsonPropertyName("kdf")] public RecoveryKitKdf Kdf { get; set; } = new();
    [JsonRequired][JsonPropertyName("cipher")] public RecoveryKitCipher Cipher { get; set; } = new();
}

public sealed class RecoveryKitKdf
{
    [JsonRequired][JsonPropertyName("algorithm")] public string Algorithm { get; set; } = "argon2id";
    [JsonRequired][JsonPropertyName("saltBase64")] public string SaltBase64 { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("memoryKib")] public int MemoryKib { get; set; }
    [JsonRequired][JsonPropertyName("iterations")] public int Iterations { get; set; }
    [JsonRequired][JsonPropertyName("parallelism")] public int Parallelism { get; set; }
}

public sealed class RecoveryKitCipher
{
    [JsonRequired][JsonPropertyName("algorithm")] public string Algorithm { get; set; } = "aes-256-gcm";
    [JsonRequired][JsonPropertyName("nonceBase64")] public string NonceBase64 { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("tagBase64")] public string TagBase64 { get; set; } = string.Empty;
    [JsonRequired][JsonPropertyName("ciphertextBase64")] public string CiphertextBase64 { get; set; } = string.Empty;
}

/// <summary>A sealed kit, ready to hand to the desktop. The service never writes it to disk.</summary>
public sealed record RecoveryKitContent(byte[] Bytes, string KitId, DateTimeOffset CreatedAtUtc);

/// <summary>Result of checking a kit file with a passphrase.</summary>
public sealed record RecoveryKitVerification(
    bool IsValid,
    string KitId,
    DateTimeOffset? CreatedAtUtc,
    string? FailureReason,
    byte[]? DataKey)
{
    public static RecoveryKitVerification Failed(string reason) =>
        new(false, string.Empty, null, reason, null);
}

/// <summary>
/// Exports and verifies the recovery kit (V1.2 §9). The kit holds the DEK, sealed with an
/// Argon2id-derived key in AES-256-GCM. Losing the kit and the machine together is the only
/// irreversible scenario, so verification reads the file back and decrypts it.
/// </summary>
public sealed class RecoveryKitService
{
    public const string FormatName = "companyguard-recovery-kit";
    public const int FormatVersion = 1;
    public const int MinimumPassphraseLength = 12;
    private const int KeyBytes = 32;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly DataEncryptionKeyStore _keyStore;
    private readonly string _machineName;

    public RecoveryKitService(DataEncryptionKeyStore keyStore, string machineName)
    {
        _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
        _machineName = machineName;
    }

    public static void ValidatePassphrase(string passphrase)
    {
        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < MinimumPassphraseLength)
        {
            throw new ArgumentException($"La phrase de passe doit contenir au moins {MinimumPassphraseLength} caractères.", nameof(passphrase));
        }
    }

    /// <summary>
    /// Builds the sealed kit in memory. There is deliberately no file-system write here: a Windows
    /// Service must not become a file-writing service because a desktop client asked for a path.
    /// The desktop saves the returned bytes through its own file-save dialog.
    /// </summary>
    public RecoveryKitContent CreateKit(string passphrase)
    {
        ValidatePassphrase(passphrase);

        var dataKey = _keyStore.Load();
        try
        {
            var createdAt = DateTimeOffset.UtcNow;
            var kitId = Guid.CreateVersion7().ToString("D");
            var salt = RandomNumberGenerator.GetBytes(Argon2Settings.SaltBytes);
            var wrapKey = Argon2PasswordHasher.Derive(passphrase, salt);
            try
            {
                var document = new RecoveryKitDocument
                {
                    KitId = kitId,
                    CreatedAtUtc = createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    MachineName = _machineName,
                    KeyVersion = 1,
                    Kdf = new RecoveryKitKdf
                    {
                        SaltBase64 = Convert.ToBase64String(salt),
                        MemoryKib = Argon2Settings.MemoryKib,
                        Iterations = Argon2Settings.Iterations,
                        Parallelism = Argon2Settings.Parallelism,
                    },
                };

                var nonce = RandomNumberGenerator.GetBytes(12);
                var ciphertext = new byte[dataKey.Length];
                var tag = new byte[16];
                using (var aes = new AesGcm(wrapKey, 16))
                {
                    aes.Encrypt(nonce, dataKey, ciphertext, tag, BuildAssociatedData(document));
                }

                document.Cipher.NonceBase64 = Convert.ToBase64String(nonce);
                document.Cipher.TagBase64 = Convert.ToBase64String(tag);
                document.Cipher.CiphertextBase64 = Convert.ToBase64String(ciphertext);

                var json = JsonSerializer.SerializeToUtf8Bytes(document, SerializerOptions);
                return new RecoveryKitContent(json, kitId, createdAt);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapKey);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    /// <summary>Reads the kit back, derives the key and returns the data key when every check passes.</summary>
    public RecoveryKitVerification Verify(ReadOnlySpan<byte> kitBytes, string passphrase)
    {
        if (kitBytes.IsEmpty)
        {
            return RecoveryKitVerification.Failed("Le fichier du kit est vide.");
        }

        if (kitBytes.Length > Contracts.RecoveryKitLimits.MaxKitBytes)
        {
            return RecoveryKitVerification.Failed("Le fichier du kit est trop volumineux pour être un kit valide.");
        }

        if (string.IsNullOrEmpty(passphrase))
        {
            return RecoveryKitVerification.Failed("La phrase de passe est vide.");
        }

        RecoveryKitDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<RecoveryKitDocument>(kitBytes, SerializerOptions);
        }
        catch (JsonException)
        {
            return RecoveryKitVerification.Failed("Le fichier du kit n'est pas lisible (format JSON invalide).");
        }

        if (document is null)
        {
            return RecoveryKitVerification.Failed("Le fichier du kit est vide.");
        }

        if (!string.Equals(document.Format, FormatName, StringComparison.Ordinal) || document.Version != FormatVersion)
        {
            return RecoveryKitVerification.Failed("Ce fichier n'est pas un kit de récupération COMPANY GUARD de version 1.");
        }

        if (!DateTimeOffset.TryParse(document.CreatedAtUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var createdAt))
        {
            return RecoveryKitVerification.Failed("La date de création du kit est invalide.");
        }

        byte[] salt;
        byte[] nonce;
        byte[] tag;
        byte[] ciphertext;
        try
        {
            salt = Convert.FromBase64String(document.Kdf.SaltBase64);
            nonce = Convert.FromBase64String(document.Cipher.NonceBase64);
            tag = Convert.FromBase64String(document.Cipher.TagBase64);
            ciphertext = Convert.FromBase64String(document.Cipher.CiphertextBase64);
        }
        catch (FormatException)
        {
            return RecoveryKitVerification.Failed("Une valeur du kit est corrompue (base64 invalide).");
        }

        if (ciphertext.Length != KeyBytes || nonce.Length != 12 || tag.Length != 16)
        {
            return RecoveryKitVerification.Failed("Les dimensions du kit sont incohérentes.");
        }

        var wrapKey = Argon2PasswordHasher.Derive(
            passphrase,
            salt,
            document.Kdf.MemoryKib,
            document.Kdf.Iterations,
            document.Kdf.Parallelism);
        try
        {
            var dataKey = new byte[KeyBytes];
            try
            {
                using var aes = new AesGcm(wrapKey, 16);
                aes.Decrypt(nonce, ciphertext, tag, dataKey, BuildAssociatedData(document));
            }
            catch (CryptographicException)
            {
                CryptographicOperations.ZeroMemory(dataKey);
                return RecoveryKitVerification.Failed("La phrase de passe ne correspond pas à ce kit.");
            }

            return new RecoveryKitVerification(true, document.KitId, createdAt, null, dataKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }
    }

    /// <summary>
    /// Authenticated metadata. A modified kit id, version, creation date or KDF parameter makes
    /// decryption fail instead of silently deriving a different key.
    /// </summary>
    private static byte[] BuildAssociatedData(RecoveryKitDocument document) =>
        Encoding.UTF8.GetBytes(string.Join(
            '|',
            document.Format,
            document.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            document.KitId,
            document.CreatedAtUtc,
            document.MachineName,
            document.Kdf.Algorithm,
            document.Kdf.MemoryKib.ToString(System.Globalization.CultureInfo.InvariantCulture),
            document.Kdf.Iterations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            document.Kdf.Parallelism.ToString(System.Globalization.CultureInfo.InvariantCulture),
            document.Kdf.SaltBase64));
}
