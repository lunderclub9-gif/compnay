using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace CompanyGuard.Service.Security;

/// <summary>
/// The durable state of one blob generation: which generation it is, which key version it uses,
/// its salt, and the first counter value that has never been handed out.
/// </summary>
public sealed record BlobGenerationState(
    Guid BlobId,
    int KeyVersion,
    string SaltHex,
    ulong NextCounter,
    DateTimeOffset UpdatedAtUtc);

/// <summary>Where the nonce counter state lives. The production store is a file on the data disk.</summary>
public interface INonceLedgerStore
{
    BlobGenerationState? Read(Guid blobId, int keyVersion);

    void Write(BlobGenerationState state);
}

/// <summary>Test double and development store. Loses its state when the process exits.</summary>
public sealed class InMemoryNonceLedgerStore : INonceLedgerStore
{
    private readonly Dictionary<(Guid, int), BlobGenerationState> _states = [];

    public BlobGenerationState? Read(Guid blobId, int keyVersion) =>
        _states.TryGetValue((blobId, keyVersion), out var state) ? state : null;

    public void Write(BlobGenerationState state) => _states[(state.BlobId, state.KeyVersion)] = state;
}

/// <summary>
/// Durable store: one small JSON file per blob generation, replaced atomically. The counter is
/// reserved on disk before any nonce is handed out, so a crash or a power cut can skip counter
/// values but can never reuse one.
/// </summary>
public sealed class FileNonceLedgerStore : INonceLedgerStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private readonly string _directory;

    public FileNonceLedgerStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(_directory);
    }

    public string PathFor(Guid blobId, int keyVersion) =>
        Path.Combine(_directory, $"nonce-{blobId:D}-v{keyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)}.json");

    public BlobGenerationState? Read(Guid blobId, int keyVersion)
    {
        var path = PathFor(blobId, keyVersion);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<BlobGenerationState>(File.ReadAllBytes(path), SerializerOptions);
        }
        catch (JsonException exception)
        {
            // A damaged ledger is not a reason to start again from zero: that could reuse nonces.
            throw new NonceLedgerException("L'état du compteur de nonces est illisible. Écriture refusée.", exception);
        }
    }

    public void Write(BlobGenerationState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var path = PathFor(state.BlobId, state.KeyVersion);
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state, SerializerOptions));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>Raised when the nonce ledger cannot be trusted.</summary>
public sealed class NonceLedgerException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Raised when a generation identifier is reused for different content.</summary>
public sealed class BlobGenerationReuseException(string message) : Exception(message);

/// <summary>
/// The complete nonce lifecycle of ADR-005. One generation, one salt, one derived key, one durable
/// counter. A generation is opened once; opening it again with a different salt is refused, so two
/// different keys can never share a generation identifier.
/// </summary>
public sealed class BlobNonceLedger
{
    /// <summary>How many counters are reserved on disk at a time. A crash skips at most this many.</summary>
    public const int ReservationBlock = 1024;

    private readonly INonceLedgerStore _store;

    public BlobNonceLedger(INonceLedgerStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>Opens (or resumes) the nonce allocator of one blob generation.</summary>
    public BlobNonceAllocator OpenGeneration(Guid blobId, int keyVersion, ReadOnlySpan<byte> salt)
    {
        if (salt.Length != BlobKeyDerivation.SaltBytes)
        {
            throw new ArgumentException($"The salt must be {BlobKeyDerivation.SaltBytes} bytes.", nameof(salt));
        }

        if (blobId == Guid.Empty)
        {
            throw new ArgumentException("A blob generation identifier is required.", nameof(blobId));
        }

        var saltHex = Convert.ToHexStringLower(salt);
        var existing = _store.Read(blobId, keyVersion);
        if (existing is not null)
        {
            if (!string.Equals(existing.SaltHex, saltHex, StringComparison.Ordinal))
            {
                throw new BlobGenerationReuseException(
                    "Cet identifiant de génération existe déjà avec un autre sel. Une génération ne se réutilise jamais.");
            }

            return new BlobNonceAllocator(_store, blobId, keyVersion, saltHex, existing.NextCounter);
        }

        var state = new BlobGenerationState(blobId, keyVersion, saltHex, 0, DateTimeOffset.UtcNow);
        _store.Write(state);
        return new BlobNonceAllocator(_store, blobId, keyVersion, saltHex, 0);
    }
}

/// <summary>
/// Hands out 96-bit nonces for one generation: 4 zero bytes and a 64-bit big-endian counter.
/// Counters are reserved on disk before use, so a restart resumes after every value that may have
/// left the process. The counter never wraps: exhaustion throws.
/// </summary>
public sealed class BlobNonceAllocator
{
    private readonly INonceLedgerStore _store;
    private readonly Guid _blobId;
    private readonly int _keyVersion;
    private readonly string _saltHex;
    private ulong _next;
    private ulong _reserved;

    internal BlobNonceAllocator(INonceLedgerStore store, Guid blobId, int keyVersion, string saltHex, ulong start)
    {
        _store = store;
        _blobId = blobId;
        _keyVersion = keyVersion;
        _saltHex = saltHex;
        _next = start;
        _reserved = start;
    }

    /// <summary>The counter value that will be used next. Never decreases.</summary>
    public ulong NextCounter => _next;

    public byte[] Next()
    {
        if (_next == ulong.MaxValue)
        {
            throw new NonceExhaustedException();
        }

        if (_next >= _reserved)
        {
            Reserve();
        }

        var nonce = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), _next);
        _next++;
        return nonce;
    }

    private void Reserve()
    {
        var target = _next > ulong.MaxValue - BlobNonceLedger.ReservationBlock
            ? ulong.MaxValue
            : _next + BlobNonceLedger.ReservationBlock;

        // Durable first, then in memory: a crash after the write skips counters, never repeats them.
        _store.Write(new BlobGenerationState(_blobId, _keyVersion, _saltHex, target, DateTimeOffset.UtcNow));
        _reserved = target;
    }
}
