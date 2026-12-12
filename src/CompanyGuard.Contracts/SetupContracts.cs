namespace CompanyGuard.Contracts;

/// <summary>First-run state. Carries no secret.</summary>
public sealed record SetupStatusResponse(bool SetupPending, bool RecoveryKitVerified, string Version, int SchemaVersion);

/// <summary>Request to write a recovery kit file. The passphrase is sent once, never stored.</summary>
public sealed record RecoveryKitExportRequest(string Passphrase, string DestinationPath);

public sealed record RecoveryKitExportResponse(bool Exported, string? Path, string? Error);

/// <summary>Request to check a kit file. The answer never contains the data key.</summary>
public sealed record RecoveryKitVerifyRequest(string KitPath, string Passphrase);

public sealed record RecoveryKitVerifyResponse(bool Valid, string? KitId, string? CreatedAtUtc, string? Error);

/// <summary>Header that carries the one-time first-run token. Never logged.</summary>
public static class SetupHeaders
{
    public const string FirstRunToken = "X-First-Run-Token";
}

/// <summary>Route constants shared by the service and the desktop.</summary>
public static class SetupRoutes
{
    public const string Prefix = "/api/v1/setup";
    public const string Status = Prefix + "/status";
    public const string ExportKit = Prefix + "/recovery-kit";
    public const string VerifyKit = Prefix + "/recovery-kit/verify";
}
