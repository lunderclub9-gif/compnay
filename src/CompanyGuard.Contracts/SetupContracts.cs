namespace CompanyGuard.Contracts;

/// <summary>First-run state. Carries no secret.</summary>
public sealed record SetupStatusResponse(bool SetupPending, bool RecoveryKitVerified, string Version, int SchemaVersion);

/// <summary>
/// Request to build a recovery kit. The passphrase is sent once, never stored, and the service does
/// not accept a file path here: it must never write to a path chosen by a client.
/// </summary>
public sealed record RecoveryKitExportRequest(string Passphrase);

/// <summary>The sealed kit, carried in the response and saved by the desktop itself.</summary>
public sealed record RecoveryKitExportResponse(
    bool Exported,
    string? KitBase64,
    string? KitId,
    string? CreatedAtUtc,
    string? Error);

/// <summary>Request to check a kit the desktop already holds. The answer never contains the data key.</summary>
public sealed record RecoveryKitVerifyRequest(string KitBase64, string Passphrase);

public sealed record RecoveryKitVerifyResponse(bool Valid, string? KitId, string? CreatedAtUtc, string? Error);

/// <summary>Request to create the administrator account during first-run setup.</summary>
public sealed record AdminAccountCreateRequest(string UserName, string? DisplayName, string Password);

/// <summary>Answer to administrator account creation.</summary>
public sealed record AdminAccountCreateResponse(string UserId, string UserName);

/// <summary>Bounds that keep a hostile request from turning into a memory or CPU cost.</summary>
public static class RecoveryKitLimits
{
    /// <summary>A real kit is under 4 KiB. Anything larger is refused before parsing.</summary>
    public const int MaxKitBytes = 64 * 1024;

    public const int MaxKitBase64Length = MaxKitBytes * 4 / 3 + 4;
}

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
