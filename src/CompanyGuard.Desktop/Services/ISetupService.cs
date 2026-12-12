using CompanyGuard.Contracts;

namespace CompanyGuard.Desktop.Services;

/// <summary>What the first-run wizard can ask the local service. Nothing here is simulated.</summary>
public interface ISetupService
{
    Task<SetupStatusResponse> GetStatusAsync(CancellationToken cancellationToken);

    Task<RecoveryKitExportResponse> ExportRecoveryKitAsync(string passphrase, string destinationPath, CancellationToken cancellationToken);

    Task<RecoveryKitVerifyResponse> VerifyRecoveryKitAsync(string kitPath, string passphrase, CancellationToken cancellationToken);

    /// <summary>SHA-256 fingerprint of the pinned server certificate, or <c>null</c> before the first call.</summary>
    string? ServerFingerprint { get; }
}
