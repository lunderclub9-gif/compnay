using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace CompanyGuard.Service.Security;

/// <summary>
/// Argon2id parameters (V1.2 §8): memory cost dominates, so 32 MiB is used to stay inside the
/// service memory budget during a first-run hash. Parameters are stored inside every encoded
/// hash, so a later change stays verifiable against old values.
/// </summary>
public static class Argon2Settings
{
    public const int MemoryKib = 32 * 1024;
    public const int Iterations = 3;
    public const int Parallelism = 2;
    public const int HashBytes = 32;
    public const int SaltBytes = 16;
    public const int Version = 19;
}

/// <summary>Encodes and checks Argon2id hashes and derives keys from passphrases.</summary>
public static class Argon2PasswordHasher
{
    public static string Hash(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        var salt = RandomNumberGenerator.GetBytes(Argon2Settings.SaltBytes);
        var hash = Derive(secret, salt, Argon2Settings.MemoryKib, Argon2Settings.Iterations, Argon2Settings.Parallelism, Argon2Settings.HashBytes);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"$argon2id$v={Argon2Settings.Version}$m={Argon2Settings.MemoryKib},t={Argon2Settings.Iterations},p={Argon2Settings.Parallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}");
    }

    /// <summary>Constant-time check of a secret against an encoded hash.</summary>
    public static bool Verify(string secret, string encoded)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(encoded))
        {
            return false;
        }

        var parts = encoded.Split('$');
        if (parts.Length != 6 || parts[1] != "argon2id")
        {
            return false;
        }

        if (!TryParseParameters(parts[3], out var memoryKib, out var iterations, out var parallelism))
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[4]);
            expected = Convert.FromBase64String(parts[5]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Derive(secret, salt, memoryKib, iterations, parallelism, expected.Length);
        var matches = CryptographicOperations.FixedTimeEquals(actual, expected);
        CryptographicOperations.ZeroMemory(actual);
        return matches;
    }

    /// <summary>Derives key material from a passphrase. Used by the recovery kit.</summary>
    public static byte[] Derive(
        string passphrase,
        byte[] salt,
        int memoryKib = Argon2Settings.MemoryKib,
        int iterations = Argon2Settings.Iterations,
        int parallelism = Argon2Settings.Parallelism,
        int outputBytes = 32)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        ArgumentNullException.ThrowIfNull(salt);

        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(passphrase))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon2.GetBytes(outputBytes);
    }

    private static bool TryParseParameters(string text, out int memoryKib, out int iterations, out int parallelism)
    {
        memoryKib = iterations = parallelism = 0;
        foreach (var part in text.Split(','))
        {
            var pair = part.Split('=');
            if (pair.Length != 2 || !int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                return false;
            }

            switch (pair[0])
            {
                case "m": memoryKib = value; break;
                case "t": iterations = value; break;
                case "p": parallelism = value; break;
                default: return false;
            }
        }

        return memoryKib > 0 && iterations > 0 && parallelism > 0;
    }
}
