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
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderRead)) return Forbidden();
            var items = store.List(v.Value.UserId, from, to);
            return Results.Ok(items.Select(item => ToDto(store, item)).ToList());
        });

        group.MapPost("/reminders", (HttpContext context, ReminderCreateRequest request) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderCreate)) return Forbidden();
            var user = identity.FindUserById(v.Value.UserId);
            if (user is null) return Unauth();

            var reminder = new Reminder
            {
                Id = Ids.NewString(),
                UserId = v.Value.UserId,
                Title = request.Title,
                Description = request.Description,
                Category = request.Category,
                Priority = (ReminderPriority)request.Priority,
                DueAtUtc = request.DueAtUtc,
                RecurrenceRule = request.RecurrenceRule,
                AssignedUserId = request.AssignedUserId,
                CreatedByUserId = v.Value.UserId,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            };
            store.Create(reminder);
            store.BumpSyncRevision(reminder.Id);
            return Results.Ok(ToDto(store, reminder));
        });

        group.MapGet("/reminders/{id}", (string id, HttpContext context) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderRead)) return Forbidden();
            var r = store.Get(id);
            if (r is null || r.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, r));
        });

        group.MapPut("/reminders/{id}", (string id, HttpContext context, ReminderUpdateRequest request) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderUpdate)) return Forbidden();
            var existing = store.Get(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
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
            store.BumpSyncRevision(updated.Id);
            return Results.Ok(ToDto(store, updated));
        });

        group.MapDelete("/reminders/{id}", (string id, HttpContext context) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderDelete)) return Forbidden();
            var existing = store.Get(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            store.Delete(id);
            store.BumpSyncRevision(id);
            return Results.NoContent();
        });

        group.MapPost("/reminders/{id}/complete", (string id, HttpContext context) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderUpdate)) return Forbidden();
            var existing = store.Get(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            store.Complete(id);
            store.BumpSyncRevision(id);
            var r = store.Get(id);
            return r is null ? Results.NotFound() : Results.Ok(ToDto(store, r));
        });

        group.MapPost("/reminders/{id}/snooze", (string id, HttpContext context, SnoozeRequest request) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderUpdate)) return Forbidden();
            var existing = store.Get(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            store.Snooze(id, request.UntilUtc);
            store.BumpSyncRevision(id);
            var r = store.Get(id);
            return r is null ? Results.NotFound() : Results.Ok(ToDto(store, r));
        });

        group.MapGet("/occurrences", (HttpContext context, DateTimeOffset from, DateTimeOffset to) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderRead)) return Forbidden();
            var items = store.Occurrences(v.Value.UserId, from, to);
            return Results.Ok(items.Select(o => new ReminderOccurrenceDto(o.Id, o.ReminderId, o.DueAtUtc, o.CompletedAtUtc, o.SnoozedUntilUtc)).ToList());
        });

        group.MapGet("/calendar", (HttpContext context, DateTimeOffset from, DateTimeOffset to) =>
        {
            var v = Auth(context, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ReminderRead)) return Forbidden();
            var items = store.Calendar(v.Value.UserId, from, to);
            return Results.Ok(items.Select(item => ToDto(store, item)).ToList());
        });
    }

    private static (string UserId, List<string> Perms)? Auth(HttpContext ctx, AccessTokenStore tokens, IdentityStore identity)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
        var validated = tokens.Validate(token ?? string.Empty);
        if (validated is null) return null;
        var user = identity.FindUserById(validated.Value.UserId);
        if (user is null) return null;
        var perms = identity.PermissionsForRole(user.RoleId).ToList();
        return (validated.Value.UserId, perms);
    }

    private static IResult Unauth() => Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
    private static IResult Forbidden() => Results.Json(new ApiError(ErrorCodes.Forbidden, "Permission refusée."), statusCode: 403);

    private static ReminderDto ToDto(ReminderStore store, Reminder r) => new(
        r.Id, r.UserId, r.Title, r.Description, r.Category, (int)r.Priority, r.DueAtUtc,
        r.RecurrenceRule, r.AssignedUserId, r.CreatedByUserId, r.CompletedAtUtc, r.SnoozedUntilUtc,
        r.CreatedAtUtc, r.UpdatedAtUtc, store.SyncRevision(r.Id));
}