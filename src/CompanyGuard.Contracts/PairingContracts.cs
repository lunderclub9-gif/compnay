namespace CompanyGuard.Contracts;

/// <summary>Request to create a pairing key. Target user is optional (D1 approved: admin may pair for another).</summary>
public sealed record PairingKeyCreateRequest(string? TargetUserId, int? LifetimeMinutes);

/// <summary>Answer to pairing-key creation: a short code to type on the phone.</summary>
public sealed record PairingKeyCreateResponse(string PairingKeyId, string Code, DateTimeOffset ExpiresAtUtc);

/// <summary>Request to redeem a pairing code from a device.</summary>
public sealed record PairingRedeemRequest(string Code, string DeviceName, string Platform, string PublicKey);

/// <summary>Answer to a successful redeem: device id and tokens.</summary>
public sealed record PairingRedeemResponse(
    string DeviceId,
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc);

/// <summary>A device as seen by an administrator.</summary>
public sealed record DeviceSummary(
    string Id,
    string UserId,
    string DeviceName,
    string Platform,
    DateTimeOffset PairedAtUtc,
    DateTimeOffset? LastSeenAtUtc,
    bool IsRevoked);

/// <summary>Request to revoke a device.</summary>
public sealed record DeviceRevokeRequest(string Reason);
