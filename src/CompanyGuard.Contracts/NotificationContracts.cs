namespace CompanyGuard.Contracts;

/// <summary>Request to enqueue a notification for a user.</summary>
public sealed record NotificationEnqueueRequest(
    string UserId,
    string? DeviceId,
    string Title,
    string Body,
    string? Route,
    string? PayloadJson,
    int Priority);

/// <summary>A notification returned to a client.</summary>
public sealed record NotificationDto(
    string Id,
    string UserId,
    string? DeviceId,
    string Title,
    string Body,
    string? Route,
    string? PayloadJson,
    int Priority,
    int State,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset? AcknowledgedAtUtc);

/// <summary>Acknowledgement of delivery or failure.</summary>
public sealed record NotificationAckRequest(string Id, bool Delivered, string? Error);
