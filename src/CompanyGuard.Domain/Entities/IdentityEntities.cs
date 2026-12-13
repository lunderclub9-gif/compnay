namespace CompanyGuard.Domain;

/// <summary>A paired device (phone, desktop, notifier). V1.2 §17 Device.</summary>
public sealed class Device
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string DeviceName { get; init; }
    public required string Platform { get; init; }
    public required string PublicKey { get; init; }
    public string? WrappedDek { get; init; }
    public DateTimeOffset PairedAtUtc { get; init; }
    public DateTimeOffset? LastSeenAtUtc { get; init; }
    public DateTimeOffset? RevokedAtUtc { get; init; }
    public string? RevokedReason { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }

    public bool IsRevoked => RevokedAtUtc is not null;
}

/// <summary>A refresh-token session bound to a device. V1.2 §8: 30-day rotating refresh, reuse revokes the family.</summary>
public sealed class DeviceSession
{
    public required string Id { get; init; }
    public required string DeviceId { get; init; }
    public required string UserId { get; init; }
    public required string RefreshTokenHash { get; init; }
    public required string FamilyId { get; init; }
    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public DateTimeOffset? RotatedAtUtc { get; init; }
    public DateTimeOffset? RevokedAtUtc { get; init; }
    public string? RevokedReason { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }

    public bool IsRevoked => RevokedAtUtc is not null;
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAtUtc;
}

/// <summary>A short-lived pairing code. V1.2 §8: hashed code, expiry, attempt limit.</summary>
public sealed class PairingKey
{
    public required string Id { get; init; }
    public required string CodeHash { get; init; }
    public string? TargetUserId { get; init; }
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public DateTimeOffset? UsedAtUtc { get; init; }
    public string? UsedByDeviceId { get; init; }
    public int AttemptCount { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }

    public bool IsUsed => UsedAtUtc is not null;
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAtUtc;
}

/// <summary>State of a queued notification. V1.2 §6.</summary>
public enum NotificationState
{
    Pending = 0,
    Delivered = 1,
    Acknowledged = 2,
    Failed = 3,
}

/// <summary>Priority of a queued notification.</summary>
public enum NotificationPriority
{
    Normal = 1,
    Important = 2,
    Critical = 0,
}

/// <summary>A notification waiting for delivery. V1.2 §6.</summary>
public sealed class NotificationQueueItem
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public string? DeviceId { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public string? Route { get; init; }
    public string? PayloadJson { get; init; }
    public NotificationPriority Priority { get; init; } = NotificationPriority.Normal;
    public NotificationState State { get; init; } = NotificationState.Pending;
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? DeliveredAtUtc { get; init; }
    public DateTimeOffset? AcknowledgedAtUtc { get; init; }
    public string? FailedReason { get; init; }
}

/// <summary>Per-user notification preferences. V1.2 §6.</summary>
public sealed class NotificationPreference
{
    public required string UserId { get; init; }
    public string? QuietHoursStart { get; init; }
    public string? QuietHoursEnd { get; init; }
    public bool AllowCriticalOverride { get; init; } = true;
    public int BatchThreshold { get; init; } = 5;
    public DateTimeOffset UpdatedAtUtc { get; init; }
}
