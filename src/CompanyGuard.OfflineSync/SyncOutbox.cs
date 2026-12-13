using System.Text.Json;

namespace CompanyGuard.OfflineSync;

/// <summary>
/// Durable local outbox for the Windows client.
///
/// Entries are appended to a JSON file with an atomic replace, so a process restart or a power
/// loss leaves either the previous file or the new file, never a half-written one. An entry is
/// removed only after the server acknowledged it; a failed send keeps it for the next run.
/// The entity id and idempotency key are fixed at enqueue time, so a replay cannot create a
/// duplicate record on the server.
/// </summary>
public sealed class SyncOutbox
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private OutboxDocument? _document;

    public SyncOutbox(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Chemin du journal hors ligne obligatoire.", nameof(filePath));
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    /// <summary>Default location used by the desktop application.</summary>
    public static string DefaultFilePath
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = AppContext.BaseDirectory;
            return Path.Combine(root, "COMPANY GUARD", "sync-outbox.json");
        }
    }

    /// <summary>Stable UUIDv7-like identifier for a locally created record.</summary>
    public static string NewEntityId() => Guid.CreateVersion7().ToString();

    public async Task<OutboxEntry> EnqueueAsync(
        string entityType,
        string entityId,
        string operation,
        string? payloadJson,
        long baseRevision,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = (entityType ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedType.Length == 0) throw new ArgumentException("Type d'entité obligatoire.", nameof(entityType));
        if (string.IsNullOrWhiteSpace(entityId)) throw new ArgumentException("Identifiant d'entité obligatoire.", nameof(entityId));
        var normalizedOperation = (operation ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedOperation is not ("create" or "update" or "delete"))
        {
            throw new ArgumentException("Opération hors ligne inconnue.", nameof(operation));
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var entry = new OutboxEntry(
                Id: Guid.NewGuid().ToString("N"),
                EntityType: normalizedType,
                EntityId: entityId,
                Operation: normalizedOperation,
                PayloadJson: payloadJson,
                BaseRevision: baseRevision,
                IdempotencyKey: string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey,
                CreatedAtUtc: DateTimeOffset.UtcNow);
            document.Entries.Add(entry);
            await SaveAsync(document, cancellationToken).ConfigureAwait(false);
            return entry;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<OutboxEntry>> GetPendingAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            return document.Entries
                .OrderBy(entry => entry.CreatedAtUtc)
                .ThenBy(entry => entry.Id, StringComparer.Ordinal)
                .Take(limit)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<OutboxEntry>> GetDeadLettersAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            return document.DeadLetters.ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            return document.Entries.Count;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Removes an entry. Call this only after the server acknowledged the operation.</summary>
    public async Task<bool> RemoveAsync(string entryId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var removed = document.Entries.RemoveAll(entry => entry.Id == entryId) > 0;
            if (removed) await SaveAsync(document, cancellationToken).ConfigureAwait(false);
            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task MarkAttemptAsync(string entryId, string? error, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var index = document.Entries.FindIndex(entry => entry.Id == entryId);
            if (index < 0) return;
            document.Entries[index] = document.Entries[index] with
            {
                AttemptCount = document.Entries[index].AttemptCount + 1,
                LastError = error,
            };
            await SaveAsync(document, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Moves a permanently refused entry out of the retry queue but keeps its payload, so a
    /// rejected local change is visible instead of being silently dropped.
    /// </summary>
    public async Task<bool> MoveToDeadLetterAsync(
        string entryId,
        string? error,
        CancellationToken cancellationToken = default,
        string? conflictPayloadJson = null)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var index = document.Entries.FindIndex(entry => entry.Id == entryId);
            if (index < 0) return false;
            // Keep the attempt count already recorded by MarkAttemptAsync; dead-lettering is not
            // a new network attempt.
            var entry = document.Entries[index] with
            {
                LastError = error,
                ConflictPayloadJson = conflictPayloadJson,
            };
            document.Entries.RemoveAt(index);
            document.DeadLetters.Add(entry);
            await SaveAsync(document, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OutboxDocument> LoadAsync(CancellationToken cancellationToken)
    {
        if (_document is not null) return _document;
        if (!File.Exists(_filePath))
        {
            _document = OutboxDocument.Empty();
            return _document;
        }
        await using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        var document = await JsonSerializer.DeserializeAsync<OutboxDocument>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        _document = document ?? OutboxDocument.Empty();
        return _document;
    }

    private async Task SaveAsync(OutboxDocument document, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

        var temporary = _filePath + ".tmp";
        await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        File.Move(temporary, _filePath, overwrite: true);
        _document = document;
    }
}
