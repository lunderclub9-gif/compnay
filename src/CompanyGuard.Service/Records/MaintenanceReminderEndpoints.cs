using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using CompanyGuard.Service.Scheduling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Records;

public static class MaintenanceReminderEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, VehicleStore store, ReminderStore reminderStore, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapPost("/vehicles/{id}/maintenance/reminders", (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.ReminderCreate)) return Forbidden();

            var vehicle = store.Get(id);
            if (vehicle is null || vehicle.DeletedAtUtc is not null) return Results.NotFound();
            if (vehicle.UserId != caller.Value.UserId) return Forbidden();

            var history = store.ListForVehicle(id);
            var created = new List<string>();
            foreach (var maintenance in history)
            {
                if (maintenance.NextDueUtc is null) continue;

                var due = maintenance.NextDueUtc.Value;
                if (due <= DateTimeOffset.UtcNow)
                {
                    var existing = reminderStore.GetByVehicleMaintenance(id, maintenance.Id);
                    if (existing is null || existing.CompletedAtUtc is not null)
                    {
                        var reminder = new Reminder
                        {
                            Id = Ids.NewString(),
                            UserId = vehicle.UserId,
                            Title = $"Maintenance {vehicle.Name}",
                            Description = maintenance.Description,
                            Priority = (ReminderPriority)1,
                            DueAtUtc = due,
                            RecurrenceRule = "none",
                            CreatedByUserId = caller.Value.UserId,
                            CreatedAtUtc = DateTimeOffset.UtcNow,
                            UpdatedAtUtc = DateTimeOffset.UtcNow,
                        };
                        reminderStore.Create(reminder);
                        created.Add(reminder.Id);
                    }
                }
            }

            return Results.Ok(new MaintenanceReminderResponse(created.Count, created));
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
}

public sealed record MaintenanceReminderResponse(int Created, IReadOnlyList<string> ReminderIds);
