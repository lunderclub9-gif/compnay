namespace CompanyGuard.Contracts;

public sealed record SyncPullResponse(long Since, long NextSeq, IReadOnlyList<SyncChangeDto> Changes);
public sealed record SyncChangeDto(string EntityType, string EntityId, string Operation, long ChangeSeq, string? PayloadJson, long Revision = 0);
public sealed record SyncPushRequest(IReadOnlyList<SyncPushOperation> Operations);
public sealed record SyncPushOperation(string EntityType, string EntityId, string Operation, string? PayloadJson, long BaseRevision, string IdempotencyKey);
public sealed record SyncPushResponse(IReadOnlyList<SyncPushResult> Results);
public sealed record SyncPushResult(string EntityId, bool Accepted, long? Revision, long? ChangeSeq, string? ConflictPayloadJson, string? Error = null);