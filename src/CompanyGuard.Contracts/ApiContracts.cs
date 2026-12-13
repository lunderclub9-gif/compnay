namespace CompanyGuard.Contracts;

/// <summary>
/// Answer of <c>GET /api/v1/health</c>. The endpoint reports real state only: it never claims
/// a component is healthy unless that component answered during the request.
/// </summary>
public sealed record HealthResponse(
    string Status,
    string Version,
    int SchemaVersion,
    bool DatabaseReady,
    bool CertificateReady,
    bool DataKeyReady,
    bool NotificationPipeReady,
    long UptimeSeconds,
    string? Detail);

/// <summary>Stable error codes returned in error bodies. French text comes from resources.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";
    public const string Forbidden = "auth.forbidden";
    public const string NotFound = "resource.not_found";
    public const string Validation = "request.invalid";
    public const string Conflict = "resource.stale_revision";
    public const string RateLimited = "request.rate_limited";
    public const string ServiceNotReady = "service.not_ready";
    public const string Internal = "service.internal_error";
}

/// <summary>Standard error body.</summary>
public sealed record ApiError(string Code, string Message, string? Detail = null);

/// <summary>The single notification the service sends to a user's notifier process.</summary>
public sealed record NotificationMessage(
    string Id,
    string Title,
    string Body,
    string? Route,
    string? PayloadJson);

/// <summary>Notifier answer after the user agent delivered, or failed to deliver, a toast.</summary>
public sealed record NotificationAck(string Id, bool Delivered, string? Error);
