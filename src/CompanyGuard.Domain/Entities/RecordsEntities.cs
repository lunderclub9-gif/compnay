namespace CompanyGuard.Domain;

public sealed class Contract
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Reference { get; init; }
    public required string Title { get; init; }
    public string? Parties { get; init; }
    public string? ContactInfo { get; init; }
    public DateTimeOffset? StartDateUtc { get; init; }
    public DateTimeOffset? EndDateUtc { get; init; }
    public string Status { get; init; } = "draft";
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
}

public sealed class Document
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public string? MimeType { get; init; }
    public string? Tags { get; init; }
    public string? CurrentVersionId { get; init; }
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public DateTimeOffset? ArchivedAtUtc { get; init; }
    public DateTimeOffset? TrashedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
    public bool IsTrashed => TrashedAtUtc is not null;
}

public sealed class DocumentVersion
{
    public required string Id { get; init; }
    public required string DocumentId { get; init; }
    public int VersionNumber { get; init; }
    public required string BlobId { get; init; }
    public int KeyVersion { get; init; } = 1;
    public long SizeBytes { get; init; }
    public required string Sha256 { get; init; }
    public string? MimeType { get; init; }
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

public sealed class BlobRecord
{
    public required string Id { get; init; }
    public required string Sha256 { get; init; }
    public long SizeBytes { get; init; }
    public int KeyVersion { get; init; } = 1;
    public required string StoragePath { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

public sealed class TaskItem
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public string? AssigneeUserId { get; init; }
    public DateTimeOffset? DueAtUtc { get; init; }
    public ReminderPriority Priority { get; init; } = ReminderPriority.Normal;
    public string Status { get; init; } = "todo";
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public string? CompletedByUserId { get; init; }
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
}

public sealed class Asset
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string AssetType { get; init; } = "equipment";
    public string? Identifier { get; init; }
    public DateTimeOffset? PurchaseDateUtc { get; init; }
    public string? RegistrationInfo { get; init; }
    public string? ResponsibleUserId { get; init; }
    public string Status { get; init; } = "active";
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
}

public sealed class MaintenanceRecord
{
    public required string Id { get; init; }
    public required string AssetId { get; init; }
    public DateTimeOffset PerformedAtUtc { get; init; }
    public required string Description { get; init; }
    public string? PerformedByUserId { get; init; }
    public DateTimeOffset? NextDueUtc { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

public sealed class Tag
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Name { get; init; }
    public string? Color { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

public sealed class EntityTag
{
    public required string EntityType { get; init; }
    public required string EntityId { get; init; }
    public required string TagId { get; init; }
}

public sealed class ChangeLogEntry
{
    public required string Id { get; init; }
    public required string EntityType { get; init; }
    public required string EntityId { get; init; }
    public required string Operation { get; init; }
    public long ChangeSeq { get; init; }
    public string? OriginDeviceId { get; init; }
    public string? PayloadJson { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

public sealed class SyncLogEntry
{
    public required string Id { get; init; }
    public string? DeviceId { get; init; }
    public required string Direction { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public string Status { get; init; } = "running";
    public int ItemCount { get; init; }
    public string? Detail { get; init; }
}
public sealed class Employee
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string Email { get; init; }
    public string? JobTitle { get; init; }
    public string? Department { get; init; }
    public bool IsActive { get; init; } = true;
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
}

public sealed class Vehicle
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public required string VehicleType { get; init; }
    public string? Registration { get; init; }
    public string? InsurancePolicy { get; init; }
    public DateTimeOffset? InsuranceExpiryUtc { get; init; }
    public DateTimeOffset? TechnicalInspectionExpiryUtc { get; init; }
    public long Mileage { get; init; }
    public string? Identifier { get; init; }
    public string? ResponsibleUserId { get; init; }
    public string Status { get; init; } = "active";
    public required string CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
    public string? OriginDeviceId { get; init; }
    public long ChangeSeq { get; init; }
    public bool IsDeleted => DeletedAtUtc is not null;
}
