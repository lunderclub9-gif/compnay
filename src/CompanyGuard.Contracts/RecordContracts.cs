namespace CompanyGuard.Contracts;

public sealed record ContractCreateRequest(string Reference, string Title, string? Parties, string? ContactInfo, DateTimeOffset? StartDateUtc, DateTimeOffset? EndDateUtc, int? Status);
public sealed record ContractUpdateRequest(string Reference, string Title, string? Parties, string? ContactInfo, DateTimeOffset? StartDateUtc, DateTimeOffset? EndDateUtc, int? Status);
public sealed record ContractDto(string Id, string UserId, string Reference, string Title, string? Parties, string? ContactInfo, DateTimeOffset? StartDateUtc, DateTimeOffset? EndDateUtc, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, long Revision = 0);

public sealed record DocumentCreateRequest(string Title, string? Description, string? MimeType, string? Tags);
public sealed record DocumentUpdateRequest(string Title, string? Description, string? MimeType, string? Tags);
public sealed record DocumentDto(string Id, string UserId, string Title, string? Description, string? MimeType, string? Tags, string? CurrentVersionId, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, bool IsArchived, bool IsTrashed, long Revision = 0);
public sealed record DocumentVersionDto(string Id, string DocumentId, int VersionNumber, string BlobId, int KeyVersion, long SizeBytes, string Sha256, string? MimeType, DateTimeOffset CreatedAtUtc);

public sealed record TaskCreateRequest(string Title, string? Description, string? AssigneeUserId, DateTimeOffset? DueAtUtc, int Priority);
public sealed record TaskUpdateRequest(string Title, string? Description, string? AssigneeUserId, DateTimeOffset? DueAtUtc, int Priority, string Status);
public sealed record TaskDto(string Id, string UserId, string Title, string? Description, string? AssigneeUserId, DateTimeOffset? DueAtUtc, int Priority, string Status, DateTimeOffset? CompletedAtUtc, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, long Revision = 0);

public sealed record AssetCreateRequest(string Name, string? Description, string AssetType, string? Identifier, DateTimeOffset? PurchaseDateUtc, string? RegistrationInfo, string? ResponsibleUserId);
public sealed record AssetUpdateRequest(string Name, string? Description, string AssetType, string? Identifier, DateTimeOffset? PurchaseDateUtc, string? RegistrationInfo, string? ResponsibleUserId, string Status);
public sealed record AssetDto(string Id, string UserId, string Name, string? Description, string AssetType, string? Identifier, DateTimeOffset? PurchaseDateUtc, string? RegistrationInfo, string? ResponsibleUserId, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, long Revision = 0);
public sealed record MaintenanceCreateRequest(DateTimeOffset PerformedAtUtc, string Description, string? PerformedByUserId, DateTimeOffset? NextDueUtc);
public sealed record MaintenanceDto(string Id, string AssetId, DateTimeOffset PerformedAtUtc, string Description, string? PerformedByUserId, DateTimeOffset? NextDueUtc);
public sealed record EmployeeDto(string Id, string UserId, string FirstName, string LastName, string Email, string? JobTitle, string? Department, bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, long Revision = 0);
public sealed record EmployeeCreateRequest(string FirstName, string LastName, string Email, string? JobTitle, string? Department);
public sealed record EmployeeUpdateRequest(string FirstName, string LastName, string Email, string? JobTitle, string? Department, bool IsActive);

public sealed record VehicleDto(string Id, string UserId, string Name, string? Description, string VehicleType, string? Registration, string? InsurancePolicy, DateTimeOffset? InsuranceExpiryUtc, DateTimeOffset? TechnicalInspectionExpiryUtc, long Mileage, string? Identifier, string? ResponsibleUserId, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, long Revision = 0);
public sealed record VehicleCreateRequest(string Name, string? Description, string VehicleType, string? Registration, string? InsurancePolicy, DateTimeOffset? InsuranceExpiryUtc, DateTimeOffset? TechnicalInspectionExpiryUtc, long Mileage, string? Identifier, string? ResponsibleUserId);
public sealed record VehicleUpdateRequest(string Name, string? Description, string VehicleType, string? Registration, string? InsurancePolicy, DateTimeOffset? InsuranceExpiryUtc, DateTimeOffset? TechnicalInspectionExpiryUtc, long Mileage, string? Identifier, string? ResponsibleUserId, string Status);
