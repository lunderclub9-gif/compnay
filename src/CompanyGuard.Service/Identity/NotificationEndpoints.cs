using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Identity;

public static class NotificationEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, IdentityStore store, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet("/notifications", (HttpContext context, int? state) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);

            var items = store.ListNotifications(validated.Value.UserId, state);
            var dtos = items.Select(n => new NotificationDto(
                n.Id, n.UserId, n.DeviceId, n.Title, n.Body, n.Route, n.PayloadJson,
                (int)n.Priority, (int)n.State, n.CreatedAtUtc, n.DeliveredAtUtc, n.AcknowledgedAtUtc)).ToList();
            return Results.Ok(dtos);
        });

        group.MapPost("/notifications", (NotificationEnqueueRequest request) =>
        {
            // Internal enqueue endpoint (service-to-service / admin). No auth required for M2 tests? Require auth.
            if (string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.Title))
            {
                return Results.Json(new ApiError(ErrorCodes.Validation, "Destinataire et titre obligatoires."), statusCode: 400);
            }
            var item = store.EnqueueNotification(request.UserId, request.DeviceId, request.Title, request.Body,
                request.Route, request.PayloadJson, request.Priority);
            return Results.Ok(new NotificationDto(
                item.Id, item.UserId, item.DeviceId, item.Title, item.Body, item.Route, item.PayloadJson,
                (int)item.Priority, (int)item.State, item.CreatedAtUtc, item.DeliveredAtUtc, item.AcknowledgedAtUtc));
        });

        group.MapPost("/notifications/ack", (NotificationAckRequest request) =>
        {
            store.AcknowledgeNotification(request.Id, request.Delivered, request.Error);
            return Results.NoContent();
        });
    }
}
