using System;

namespace CompanyGuard.Contracts;

public sealed record VehicleDto(
    string Id,
    string UserId,
    string Name,
    string? Description,
    string VehicleType,
    string? Registration,
    string? InsurancePolicy,
    DateTimeOffset? InsuranceExpiryUtc,
    DateTimeOffset? TechnicalInspectionExpiryUtc,
    long Mileage,
    string? Identifier,
    string? ResponsibleUserId,
    string Status,
    string CreatedAtUtc,
    string UpdatedAtUtc,
    long Revision = 0
);

public sealed record VehicleCreateRequest(
    string UserId,
    string Name,
    string? Description,
    string VehicleType,
    string? Registration,
    string? InsurancePolicy,
    DateTimeOffset? InsuranceExpiryUtc,
    DateTimeOffset? TechnicalInspectionExpiryUtc,
    long Mileage,
    string? Identifier,
    string? ResponsibleUserId
);

public sealed record VehicleUpdateRequest(
    string Name,
    string? Description,
    string VehicleType,
    string? Registration,
    string? InsurancePolicy,
    DateTimeOffset? InsuranceExpiryUtc,
    DateTimeOffset? TechnicalInspectionExpiryUtc,
    long Mileage,
    string? Identifier,
    string? ResponsibleUserId,
    string Status
);

public sealed record MaintenanceDto(
    string Id,
    string AssetId,
    string PerformedAtUtc,
    string Description,
    string? PerformedByUserId,
    string? NextDueUtc
);

public sealed record MaintenanceCreateRequest(
    string PerformedAtUtc,
    string Description,
    string? PerformedByUserId,
    string? NextDueUtc
);
