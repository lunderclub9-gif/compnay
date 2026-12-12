using CompanyGuard.Contracts;

namespace CompanyGuard.Desktop.Services;

/// <summary>What the first-run wizard can ask the local service. Nothing here is simulated.</summary>
public interface ISetupService
{
    Task<SetupStatusResponse> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Asks the service to seal a kit. The desktop saves the returned bytes itself.</summary>
    Task<RecoveryKitExportResponse> ExportRecoveryKitAsync(string passphrase, CancellationToken cancellationToken);

    /// <summary>Sends the bytes the desktop holds and gets a verdict. No path crosses the API.</summary>
    Task<RecoveryKitVerifyResponse> VerifyRecoveryKitAsync(string kitBase64, string passphrase, CancellationToken cancellationToken);

    /// <summary>SHA-256 fingerprint of the pinned server certificate, or <c>null</c> before the first call.</summary>
    string? ServerFingerprint { get; }
}
