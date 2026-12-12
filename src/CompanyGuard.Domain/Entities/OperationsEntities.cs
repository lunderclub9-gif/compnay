namespace CompanyGuard.Domain;

/// <summary>An application setting. Values are strings; typed accessors live in the service.</summary>
public sealed class AppSetting
{
    public required string Key { get; init; }
    public required string Value { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
}

/// <summary>
/// An audit entry. V1.2 §10.9: append-only, never edited or deleted by the application.
/// </summary>
public sealed class AuditEvent
{
    public required string Id { get; init; }
    public DateTimeOffset OccurredAtUtc { get; init; }
    public string? ActorUserId { get; init; }
    public required string Action { get; init; }
    public string? EntityType { get; init; }
    public string? EntityId { get; init; }
    public required string Outcome { get; init; }
    public string? DetailJson { get; init; }
}

/// <summary>An authentication event: sign-in, failure, lockout, reset, unlock.</summary>
public sealed class AuthEvent
{
    public required string Id { get; init; }
    public DateTimeOffset OccurredAtUtc { get; init; }
    public string? UserId { get; init; }
    public required string EventType { get; init; }
    public required string Outcome { get; init; }
    public string? DetailJson { get; init; }
}

/// <summary>Status of a backup archive.</summary>
public enum BackupStatus
{
    Running = 0,
    Completed = 1,
    Failed = 2,
    Verified = 3,
}

/// <summary>A backup archive and its verification state. V1.2 §12.</summary>
public sealed class BackupRecord
{
    public required string Id { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public required string Path { get; init; }
    public long SizeBytes { get; init; }
    public required string Sha256 { get; init; }
    public int SchemaVersion { get; init; }
    public BackupStatus Status { get; init; }
    public DateTimeOffset? VerifiedAtUtc { get; init; }
    public string? Detail { get; init; }
}
