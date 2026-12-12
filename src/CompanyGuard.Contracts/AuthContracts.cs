namespace CompanyGuard.Contracts;

/// <summary>Credentials for a username/password sign-in.</summary>
public sealed record LoginRequest(string UserName, string Password);

/// <summary>Answer to a successful sign-in.</summary>
public sealed record LoginResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    string UserId,
    string UserName,
    string DisplayName,
    string Role,
    string DeviceId);

/// <summary>Request to rotate a refresh token.</summary>
public sealed record RefreshRequest(string RefreshToken);

/// <summary>Answer to a successful refresh rotation.</summary>
public sealed record RefreshResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc);

/// <summary>Request to revoke the current session.</summary>
public sealed record LogoutRequest(string RefreshToken);

/// <summary>Current user summary.</summary>
public sealed record MeResponse(string UserId, string UserName, string DisplayName, string Role, IReadOnlyList<string> Permissions);

/// <summary>Windows Hello unlock challenge request.</summary>
public sealed record UnlockHelloRequest(string DeviceId, string ChallengeBase64, string SignatureBase64);

/// <summary>Reset code consumption request.</summary>
public sealed record ResetCodeUseRequest(string Code, string NewPassword);
