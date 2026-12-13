using CompanyGuard.Contracts;
using CompanyGuard.OfflineSync;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.OfflineSync.Tests;

public sealed class OfflineSyncServiceTests
{
    private const string ReminderPayload = "{\"title\":\"Relancer le fournisseur\",\"dueAtUtc\":\"2026-12-20T09:00:00+01:00\",\"priority\":0,\"completed\":false}";

    [Fact]
    public async Task EnqueuedEntrySurvivesRestartAndIsDrainedOnce()
    {
        using var directory = new TempDirectory();
        var path = directory.Combine("sync-outbox.json");
        var entityId = SyncOutbox.NewEntityId();

        string idempotencyKey;
        var first = new SyncOutbox(path);
        var entry = await first.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);
        idempotencyKey = entry.IdempotencyKey;

        // A new instance simulates a process restart: it reads the file from disk.
        var restarted = new SyncOutbox(path);
        Assert.Equal(1, await restarted.CountAsync());
        var client = new FakePushClient(_ => Accepted(entityId));
        var service = new OfflineSyncService(client, restarted);

        var status = await service.SyncAsync();

        Assert.Equal(0, status.Remaining);
        Assert.Equal(1, status.Pushed);
        Assert.True(status.IsSuccess);
        Assert.Single(client.Received);
        Assert.Equal(entityId, client.Received[0].EntityId);
        Assert.Equal("reminder", client.Received[0].EntityType);
        Assert.Equal("create", client.Received[0].Operation);
        Assert.Equal(idempotencyKey, client.Received[0].IdempotencyKey);
        Assert.Equal(0, await new SyncOutbox(path).CountAsync());

        // A second run has nothing to send: no duplicate replay.
        await service.SyncAsync();
        Assert.Single(client.Received);
    }

    [Fact]
    public async Task TransientFailureKeepsEntryAndRetriesWithoutLoss()
    {
        using var directory = new TempDirectory();
        var path = directory.Combine("sync-outbox.json");
        var entityId = SyncOutbox.NewEntityId();
        var outbox = new SyncOutbox(path);
        var entry = await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);

        var client = new FakePushClient(call => call switch
        {
            1 => null, // network failure, timeout or 5xx
            _ => Accepted(entityId),
        });
        var service = new OfflineSyncService(client, outbox);

        var first = await service.SyncAsync();
        Assert.True(first.ServerUnavailable);
        Assert.Equal(1, first.Remaining);
        Assert.False(string.IsNullOrWhiteSpace(first.Message));
        Assert.Equal(1, await outbox.CountAsync());

        var second = await service.SyncAsync();
        Assert.False(second.ServerUnavailable);
        Assert.Equal(0, second.Remaining);
        Assert.Equal(1, second.Pushed);
        Assert.Equal(0, await outbox.CountAsync());

        // The retry reuses the same idempotency key, so the server can detect the replay.
        Assert.Equal(2, client.Received.Count);
        Assert.All(client.Received, operation => Assert.Equal(entry.IdempotencyKey, operation.IdempotencyKey));
    }

    [Fact]
    public async Task ExceptionFromClientIsNonFatalAndKeepsQueue()
    {
        using var directory = new TempDirectory();
        var entityId = SyncOutbox.NewEntityId();
        var outbox = new SyncOutbox(directory.Combine("sync-outbox.json"));
        await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);

        var client = new FakePushClient(_ => throw new IOException("Connexion refusée."));
        var service = new OfflineSyncService(client, outbox);

        var status = await service.SyncAsync();

        Assert.True(status.ServerUnavailable);
        Assert.Equal(1, status.Remaining);
        Assert.Contains("injoignable", status.Message!);
        Assert.Equal(1, await outbox.CountAsync());
    }

    [Fact]
    public async Task ReplayUsesStableKeySoServerAppliesChangeOnce()
    {
        using var directory = new TempDirectory();
        var entityId = SyncOutbox.NewEntityId();
        var outbox = new SyncOutbox(directory.Combine("sync-outbox.json"));
        var original = await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);

        // Same operation re-enqueued with the key the server already saw (crash after ack,
        // before the local delete completed).
        await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0, original.IdempotencyKey);

        var client = new DeduplicatingPushClient();
        var service = new OfflineSyncService(client, outbox);
        var status = await service.SyncAsync();

        Assert.Equal(0, status.Remaining);
        Assert.Equal(1, client.Applied);
        Assert.Equal(2, client.Attempts);
        Assert.Equal(0, await outbox.CountAsync());
    }

    [Fact]
    public async Task RefusedEntryIsRetriedThenDeadLetteredWithPayload()
    {
        using var directory = new TempDirectory();
        var entityId = SyncOutbox.NewEntityId();
        var outbox = new SyncOutbox(directory.Combine("sync-outbox.json"));
        await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);

        var client = new FakePushClient(_ => new SyncPushResponse(
        [
            new SyncPushResult(entityId, Accepted: false, Revision: null, ChangeSeq: null, ConflictPayloadJson: null, Error: "Permission refusée pour cette opération."),
        ]));
        var service = new OfflineSyncService(client, outbox, maxAttempts: 2);

        var first = await service.SyncAsync();
        Assert.Equal(1, first.Remaining);
        Assert.Equal(0, first.Refused);

        var second = await service.SyncAsync();
        Assert.Equal(0, second.Remaining);
        Assert.Equal(1, second.Refused);

        var deadLetters = await outbox.GetDeadLettersAsync();
        Assert.Single(deadLetters);
        Assert.Equal(ReminderPayload, deadLetters[0].PayloadJson);
        Assert.Equal(2, deadLetters[0].AttemptCount);
    }

    [Fact]
    public async Task ConflictIsKeptAsDeadLetterAndQueueIsNotBlocked()
    {
        using var directory = new TempDirectory();
        var entityId = SyncOutbox.NewEntityId();
        var outbox = new SyncOutbox(directory.Combine("sync-outbox.json"));
        await outbox.EnqueueAsync("reminder", entityId, "create", ReminderPayload, 0);

        var client = new FakePushClient(_ => new SyncPushResponse(
        [
            new SyncPushResult(entityId, Accepted: false, Revision: 2, ChangeSeq: null, ConflictPayloadJson: "{\"title\":\"Version serveur\"}", Error: "Conflit de révision."),
        ]));
        var service = new OfflineSyncService(client, outbox);

        var status = await service.SyncAsync();

        Assert.Equal(0, status.Remaining);
        Assert.Equal(1, status.Conflicts);
        Assert.False(string.IsNullOrWhiteSpace(status.Message));
        var deadLetter = Assert.Single(await outbox.GetDeadLettersAsync());
        Assert.Equal(ReminderPayload, deadLetter.PayloadJson);
        Assert.Equal("{\"title\":\"Version serveur\"}", deadLetter.ConflictPayloadJson);
    }

    [Fact]
    public async Task InvalidOperationIsRejectedBeforeAnyWrite()
    {
        using var directory = new TempDirectory();
        var outbox = new SyncOutbox(directory.Combine("sync-outbox.json"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            outbox.EnqueueAsync("reminder", "id-1", "upsert", "{}", 0));

        Assert.Equal(0, await outbox.CountAsync());
    }

    private static SyncPushResponse Accepted(string entityId) => new(
    [
        new SyncPushResult(entityId, Accepted: true, Revision: 1, ChangeSeq: 1, ConflictPayloadJson: null),
    ]);

    private sealed class FakePushClient(Func<int, SyncPushResponse?> response) : ISyncPushClient
    {
        private int _calls;
        public List<SyncPushOperation> Received { get; } = [];

        public Task<SyncPushResponse?> PushAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken = default)
        {
            _calls++;
            Received.AddRange(operations);
            return Task.FromResult(response(_calls));
        }
    }

    private sealed class DeduplicatingPushClient : ISyncPushClient
    {
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
        public int Attempts { get; private set; }
        public int Applied { get; private set; }

        public Task<SyncPushResponse?> PushAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken = default)
        {
            var results = new List<SyncPushResult>();
            foreach (var operation in operations)
            {
                Attempts++;
                if (_keys.Add(operation.IdempotencyKey)) Applied++;
                results.Add(new SyncPushResult(operation.EntityId, Accepted: true, Revision: 1, ChangeSeq: 1, ConflictPayloadJson: null));
            }
            return Task.FromResult<SyncPushResponse?>(new SyncPushResponse(results));
        }
    }
}
