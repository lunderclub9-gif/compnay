namespace CompanyGuard.Contracts;

public sealed record ReminderCreateRequest(
    string Title,
    string? Description,
    string? Category,
    int Priority,
    DateTimeOffset DueAtUtc,
    string? RecurrenceRule,
    string? AssignedUserId);

public sealed record ReminderUpdateRequest(
    string Title,
    string? Description,
    string? Category,
    int Priority,
    DateTimeOffset DueAtUtc,
    string? RecurrenceRule,
    string? AssignedUserId);

public sealed record ReminderDto(
    string Id,
    string UserId,
    string Title,
    string? Description,
    string? Category,
    int Priority,
    DateTimeOffset DueAtUtc,
    string? RecurrenceRule,
    string? AssignedUserId,
    string CreatedByUserId,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? SnoozedUntilUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    long Revision = 0);

public sealed record ReminderOccurrenceDto(
    string Id,
    string ReminderId,
    DateTimeOffset DueAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? SnoozedUntilUtc);

public sealed record SnoozeRequest(DateTimeOffset UntilUtc);
public sealed record PostponeRequest(DateTimeOffset NewDueUtc);
