using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompanyGuard.Service.Configuration;

namespace CompanyGuard.Service.Setup;

/// <summary>
/// One-time token that lets the elevated first-run wizard call the setup API before any account
/// exists. The token is generated at the first start, stored in the configuration directory
/// (readable by the service account and local administrators only, see <see cref="AclHardener"/>),
/// and invalidated once the recovery kit has been verified. Nothing else in M1 accepts it.
/// </summary>
public sealed class FirstRunTokenStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    private readonly GuardPaths _paths;

    public FirstRunTokenStore(GuardPaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        Directory.CreateDirectory(paths.ConfigDirectory);
    }

    public string FilePath => Path.Combine(_paths.ConfigDirectory, "first-run.token.json");

    public TokenState Read() => Load();

    /// <summary>Creates the token on the first call. Later calls return the existing state.</summary>
    public TokenState EnsureCreated()
    {
        var state = Load();
        if (state.Exists)
        {
            return state;
        }

        var created = new TokenState(
            Token: Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
            CreatedAtUtc: DateTimeOffset.UtcNow,
            ConsumedAtUtc: null);

        Save(created);
        return created;
    }

    /// <summary>Constant-time check that the presented token is the current, unused token.</summary>
    public bool IsValid(string? presented)
    {
        if (string.IsNullOrWhiteSpace(presented))
        {
            return false;
        }

        var state = Load();
        if (state.ConsumedAtUtc is not null)
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(state.Token);
        var actual = Encoding.UTF8.GetBytes(presented.Trim());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <summary>Marks the first-run setup complete. The token can never be used again.</summary>
    public void Consume()
    {
        var state = Load();
        if (!state.Exists)
        {
            return;
        }

        Save(new TokenState(state.Token, state.CreatedAtUtc, DateTimeOffset.UtcNow));
    }

    public bool SetupCompleted => Load().ConsumedAtUtc is not null;

    private TokenState Load()
    {
        if (!File.Exists(FilePath))
        {
            return TokenState.Missing;
        }

        try
        {
            var state = JsonSerializer.Deserialize<TokenState>(File.ReadAllBytes(FilePath), SerializerOptions);
            return state is null || string.IsNullOrEmpty(state.Token) ? TokenState.Missing : state;
        }
        catch (JsonException)
        {
            return TokenState.Missing;
        }
    }

    private void Save(TokenState state)
    {
        var temporary = FilePath + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state, SerializerOptions));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, FilePath, overwrite: true);
    }

    /// <summary>The persisted token state. <see cref="Missing"/> means no setup is pending.</summary>
    public sealed record TokenState(string Token, DateTimeOffset CreatedAtUtc, DateTimeOffset? ConsumedAtUtc)
    {
        public static TokenState Missing { get; } = new(string.Empty, default, null);

        public bool Exists => !string.IsNullOrEmpty(Token);
    }
}
