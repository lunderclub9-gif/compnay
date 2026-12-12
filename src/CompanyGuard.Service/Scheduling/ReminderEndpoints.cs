using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using CompanyGuard.Service.Scheduling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Scheduling;

public static class ReminderEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, ReminderStore store, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet("/reminders", (HttpContext context, DateTimeOffset? from, DateTimeOffset? to) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var items = store.List(validated.Value.UserId, from, to);
            return Results.Ok(items.Select(ToDto).ToList());
        });

        group.MapPost("/reminders", (HttpContext context, ReminderCreateRequest request) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var user = identity.FindUserById(validated.Value.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);

            var reminder = new Reminder
            {
                Id = Ids.NewString(),
                UserId = validated.Value.UserId,
                Title = request.Title,
                Description = request.Description,
                Category = request.Category,
                Priority = (ReminderPriority)request.Priority,
                DueAtUtc = request.DueAtUtc,
                RecurrenceRule = request.RecurrenceRule,
                AssignedUserId = request.AssignedUserId,
                CreatedByUserId = validated.Value.UserId,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            };
            store.Create(reminder);
            return Results.Ok(ToDto(reminder));
        });

        group.MapGet("/reminders/{id}", (string id, HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var r = store.Get(id);
            if (r is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Rappel introuvable."), statusCode: 404);
            return Results.Ok(ToDto(r));
        });

        group.MapPut("/reminders/{id}", (string id, HttpContext context, ReminderUpdateRequest request) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var existing = store.Get(id);
            if (existing is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Rappel introuvable."), statusCode: 404);
            var updated = new Reminder
            {
                Id = existing.Id,
                UserId = existing.UserId,
                Title = request.Title,
                Description = request.Description,
                Category = request.Category,
                Priority = (ReminderPriority)request.Priority,
                DueAtUtc = request.DueAtUtc,
                RecurrenceRule = request.RecurrenceRule,
                AssignedUserId = request.AssignedUserId,
                CreatedByUserId = existing.CreatedByUserId,
                CompletedAtUtc = existing.CompletedAtUtc,
                SnoozedUntilUtc = existing.SnoozedUntilUtc,
                CreatedAtUtc = existing.CreatedAtUtc,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
                DeletedAtUtc = existing.DeletedAtUtc,
                OriginDeviceId = existing.OriginDeviceId,
                ChangeSeq = existing.ChangeSeq,
                Revision = existing.Revision,
            };
            store.Update(updated);
            return Results.Ok(ToDto(updated));
        });

        group.MapDelete("/reminders/{id}", (string id, HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            store.Delete(id);
            return Results.NoContent();
        });

        group.MapPost("/reminders/{id}/complete", (string id, HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            store.Complete(id);
            var r = store.Get(id);
            return r is null ? Results.NotFound() : Results.Ok(ToDto(r));
        });

        group.MapPost("/reminders/{id}/snooze", (string id, HttpContext context, SnoozeRequest request) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            store.Snooze(id, request.UntilUtc);
            var r = store.Get(id);
            return r is null ? Results.NotFound() : Results.Ok(ToDto(r));
        });

        group.MapGet("/occurrences", (HttpContext context, DateTimeOffset from, DateTimeOffset to) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var items = store.Occurrences(validated.Value.UserId, from, to);
            return Results.Ok(items.Select(o => new ReminderOccurrenceDto(o.Id, o.ReminderId, o.DueAtUtc, o.CompletedAtUtc, o.SnoozedUntilUtc)).ToList());
        });

        group.MapGet("/calendar", (HttpContext context, DateTimeOffset from, DateTimeOffset to) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var items = store.Calendar(validated.Value.UserId, from, to);
            return Results.Ok(items.Select(ToDto).ToList());
        });
    }

    private static ReminderDto ToDto(Reminder r) => new(
        r.Id, r.UserId, r.Title, r.Description, r.Category, (int)r.Priority, r.DueAtUtc,
        r.RecurrenceRule, r.AssignedUserId, r.CreatedByUserId, r.CompletedAtUtc, r.SnoozedUntilUtc,
        r.CreatedAtUtc, r.UpdatedAtUtc);
}
