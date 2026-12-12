namespace CompanyGuard.Domain;

/// <summary>Priority of a reminder.</summary>
public enum ReminderPriority
{
    Normal = 1,
    Important = 2,
    Critical = 0,
}

/// <summary>A reminder. V1.2 §10.</summary>
public sealed class Reminder
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public string? Category { get; init; }
    public ReminderPriority Priority { get; init; } = ReminderPriority.Normal;
    public DateTimeOffset DueAtUtc { get; init; }
    public string? RecurrenceRule { get; init; }
    public string? AssignedUserId { get; init; }
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public DateTimeOffset? SnoozedUntilUtc { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }

    public bool IsDeleted => DeletedAtUtc is not null;
    public bool IsCompleted => CompletedAtUtc is not null;
}

/// <summary>A concrete occurrence of a recurring reminder.</summary>
public sealed class ReminderOccurrence
{
    public required string Id { get; init; }
    public required string ReminderId { get; init; }
    public DateTimeOffset DueAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public DateTimeOffset? SnoozedUntilUtc { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
}
