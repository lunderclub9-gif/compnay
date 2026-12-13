using CompanyGuard.Contracts;

namespace CompanyGuard.OfflineSync;

/// <summary>
/// Drains the durable outbox through the server push endpoint.
///
/// Ordering: entries are sent oldest first. Acknowledgement: an entry is removed only when the
/// server returns <c>Accepted = true</c>. A null response (network failure, timeout, 5xx) keeps
/// every entry and returns a non-fatal status. A conflict or a permanent refusal is moved to the
/// dead-letter list after a bounded number of attempts, so it is never silently lost.
/// </summary>
public sealed class OfflineSyncService
{
    public const int BatchSize = 100;
    public const int DefaultMaxAttempts = 5;

    private readonly ISyncPushClient _client;
    private readonly SyncOutbox _outbox;
    private readonly object _stateGate = new();
    private DateTimeOffset? _lastSuccessUtc;

    public OfflineSyncService(ISyncPushClient client, SyncOutbox outbox, int maxAttempts = DefaultMaxAttempts)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        MaxAttempts = maxAttempts;
    }

    public int MaxAttempts { get; }

    public DateTimeOffset? LastSuccessUtc
    {
        get { lock (_stateGate) return _lastSuccessUtc; }
    }

    public Task<OutboxEntry> EnqueueAsync(
        string entityType,
        string entityId,
        string operation,
        string? payloadJson,
        long baseRevision,
        CancellationToken cancellationToken = default)
        => _outbox.EnqueueAsync(entityType, entityId, operation, payloadJson, baseRevision, null, cancellationToken);

    /// <summary>
    /// Runs one drain. Never throws for a server or network failure: the queue is kept and the
    /// caller receives a message it can show as a non-fatal status.
    /// </summary>
    public async Task<OfflineSyncStatus> SyncAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<OutboxEntry> pending;
        try
        {
            pending = await _outbox.GetPendingAsync(BatchSize, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return Status(0, 0, 0, 0, $"Journal hors ligne illisible : {exception.Message}", serverUnavailable: false);
        }

        if (pending.Count == 0)
        {
            return Status(0, 0, 0, 0, null, serverUnavailable: false);
        }

        SyncPushResponse? response;
        try
        {
            var operations = pending
                .Select(entry => new SyncPushOperation(
                    entry.EntityType,
                    entry.EntityId,
                    entry.Operation,
                    entry.PayloadJson,
                    entry.BaseRevision,
                    entry.IdempotencyKey))
                .ToList();
            response = await _client.PushAsync(operations, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return Status(await CountRemainingAsync(cancellationToken), 0, 0, 0,
                $"Serveur injoignable. Les modifications restent en attente. {exception.Message}".Trim(),
                serverUnavailable: true);
        }

        if (response is null)
        {
            return Status(await CountRemainingAsync(cancellationToken), 0, 0, 0,
                "Serveur injoignable. Les modifications restent en attente et seront renvoyées.",
                serverUnavailable: true);
        }

        var pushed = 0;
        var conflicts = 0;
        var refused = 0;
        string? message = null;

        for (var index = 0; index < pending.Count; index++)
        {
            var entry = pending[index];
            var result = index < response.Results.Count ? response.Results[index] : null;
            if (result is null)
            {
                message ??= "Réponse de synchronisation incomplète. Les opérations restantes seront renvoyées.";
                break;
            }

            if (result.Accepted)
            {
                await _outbox.RemoveAsync(entry.Id, cancellationToken).ConfigureAwait(false);
                pushed++;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(result.ConflictPayloadJson))
            {
                await _outbox.MoveToDeadLetterAsync(
                    entry.Id,
                    "Conflit de révision.",
                    cancellationToken,
                    result.ConflictPayloadJson).ConfigureAwait(false);
                conflicts++;
                message ??= "Un changement local entre en conflit et a été conservé dans le journal des conflits.";
                continue;
            }

            var attempts = entry.AttemptCount + 1;
            await _outbox.MarkAttemptAsync(entry.Id, result.Error, cancellationToken).ConfigureAwait(false);
            if (attempts >= MaxAttempts)
            {
                await _outbox.MoveToDeadLetterAsync(entry.Id, result.Error ?? "Refus du serveur.", cancellationToken).ConfigureAwait(false);
                refused++;
            }
            message ??= result.Error ?? "Le serveur a refusé une modification.";
        }

        if (pushed > 0)
        {
            lock (_stateGate) _lastSuccessUtc = DateTimeOffset.UtcNow;
        }

        return Status(await CountRemainingAsync(cancellationToken), pushed, conflicts, refused, message, serverUnavailable: false);
    }

    /// <summary>Enqueues a local change and tries to send it immediately. The queue keeps it on failure.</summary>
    public async Task<OfflineSyncStatus> EnqueueAndSyncAsync(
        string entityType,
        string entityId,
        string operation,
        string? payloadJson,
        long baseRevision,
        CancellationToken cancellationToken = default)
    {
        await EnqueueAsync(entityType, entityId, operation, payloadJson, baseRevision, cancellationToken).ConfigureAwait(false);
        return await SyncAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> CountRemainingAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _outbox.CountAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return 0;
        }
    }

    private OfflineSyncStatus Status(int remaining, int pushed, int conflicts, int refused, string? message, bool serverUnavailable)
        => new(remaining, pushed, conflicts, refused, message, LastSuccessUtc, serverUnavailable);
}
