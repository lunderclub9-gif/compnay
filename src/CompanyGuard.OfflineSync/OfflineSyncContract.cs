using CompanyGuard.Contracts;

namespace CompanyGuard.OfflineSync;

/// <summary>Push channel used by the offline service. The desktop API client implements it.</summary>
public interface ISyncPushClient
{
    Task<SyncPushResponse?> PushAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken = default);
}

/// <summary>
/// Non-fatal result of one drain. A failure keeps the queue intact and is reported as a message,
/// never as an exception that could close the desktop window or lose data.
/// </summary>
public sealed record OfflineSyncStatus(
    int Remaining,
    int Pushed,
    int Conflicts,
    int Refused,
    string? Message,
    DateTimeOffset? LastSuccessUtc,
    bool ServerUnavailable)
{
    public bool HasPendingChanges => Remaining > 0;
    public bool IsSuccess => Message is null;
}
