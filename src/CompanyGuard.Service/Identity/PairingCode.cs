using System.Security.Cryptography;

namespace CompanyGuard.Service.Identity;

/// <summary>
/// Generates and normalises pairing codes in the <c>CG-XXXX-XXXX</c> form required by
/// V1.2 §8: Crockford Base32, 40 bits of entropy, grouped as two blocks of four.
/// </summary>
public static class PairingCode
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford Base32

    /// <summary>Generates a new <c>CG-XXXX-XXXX</c> code with 40 bits of entropy.</summary>
    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(5); // 40 bits
        var value = 0UL;
        foreach (var b in bytes) value = (value << 8) | b;

        var chars = new char[8];
        for (var i = 7; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }
        return $"CG-{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
    }

    /// <summary>
    /// Normalises user input: trims, upper-cases, removes separators and maps visually
    /// ambiguous letters to their Crockford equivalents (I->1, L->1, O->0, U->V is not
    /// mapped; only the unambiguous ones).
    /// </summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var sb = new System.Text.StringBuilder();
        foreach (var ch in input.Trim().ToUpperInvariant())
        {
            if (ch is '-' or ' ') continue;
            var mapped = ch switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                _ => ch,
            };
            sb.Append(mapped);
        }
        // Strip the leading "CG" prefix if present so the hash is computed on the data chars only? 
        // We keep the full normalised form including CG for hashing consistency.
        return sb.ToString();
    }

    /// <summary>Returns true when the normalised code has the expected shape.</summary>
    public static bool IsValidShape(string normalized)
    {
        if (normalized.Length != 10) return false; // "CG" + 8
        if (!normalized.StartsWith("CG", StringComparison.Ordinal)) return false;
        for (var i = 2; i < normalized.Length; i++)
        {
            if (Alphabet.IndexOf(normalized[i]) < 0) return false;
        }
        return true;
    }
}