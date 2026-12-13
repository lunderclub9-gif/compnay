using System.Text.Json.Serialization;

namespace CompanyGuard.OfflineSync;

/// <summary>
/// One durable offline change. The idempotency key is created once, when the entry is enqueued,
/// and never changes, so a replay after a crash is safe for the server's replay check.
/// </summary>
public sealed record OutboxEntry(
    string Id,
    string EntityType,
    string EntityId,
    string Operation,
    string? PayloadJson,
    long BaseRevision,
    string IdempotencyKey,
    DateTimeOffset CreatedAtUtc,
    int AttemptCount = 0,
    string? LastError = null,
    string? ConflictPayloadJson = null);

/// <summary>Persisted shape of the outbox file.</summary>
internal sealed record OutboxDocument(
    int Version,
    List<OutboxEntry> Entries,
    List<OutboxEntry> DeadLetters)
{
    [JsonIgnore]
    public bool IsEmpty => Entries.Count == 0 && DeadLetters.Count == 0;

    public static OutboxDocument Empty() => new(1, [], []);
}
