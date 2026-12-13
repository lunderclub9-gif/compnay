namespace CompanyGuard.Contracts;

public sealed record BackupRunRequest(string? Passphrase, string? Destination, string? RetentionClass);
public sealed record BackupRunResponse(string Id, string Sha256, long SizeBytes, bool Encrypted, string Destination);
public sealed record BackupVerifyRequest(string Id, string? Passphrase);
public sealed record BackupVerifyResponse(string Id, bool IntegrityOk, bool DecryptionOk, string? Detail);
public sealed record BackupRestoreRequest(string Id, string? Passphrase, string? TargetDirectory);
public sealed record BackupRestoreResponse(string Id, bool Restored, string TargetDirectory, string? Detail);
public sealed record BackupPruneResponse(int DeletedCount, int KeptDaily, int KeptMonthly);
public sealed record BackupListItem(string Id, DateTimeOffset CreatedAtUtc, long SizeBytes, string Sha256, int Status, bool Encrypted, string Destination, string RetentionClass);
