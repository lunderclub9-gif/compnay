using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Records;

public static class VehicleEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, VehicleStore store, ReminderStore reminderStore, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet(VehicleRoutes.List(), (HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetRead) && !caller.Value.Perms.Contains(Permissions.AssetManage))
                return Forbidden();
            var list = store.List(caller.Value.UserId);
            return Results.Ok(list.Select(ToDto).ToList());
        });

        group.MapGet(VehicleRoutes.Get("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetRead) && !caller.Value.Perms.Contains(Permissions.AssetManage))
                return Forbidden();
            var vehicle = store.Get(id);
            if (vehicle is null || vehicle.DeletedAtUtc is not null) return Results.NotFound();
            if (vehicle.UserId != caller.Value.UserId) return Forbidden();
            return Results.Ok(ToDto(vehicle));
        });

        group.MapPost(VehicleRoutes.Create(), (VehicleCreateRequest req, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();

            if (string.IsNullOrWhiteSpace(req.UserId)) return Results.Json(new ApiError(ErrorCodes.Validation, "Utilisateur obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.Name)) return Results.Json(new ApiError(ErrorCodes.Validation, "Nom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.VehicleType)) return Results.Json(new ApiError(ErrorCodes.Validation, "Type de bien obligatoire."), statusCode: 400);

            var user = identity.FindUserById(req.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Utilisateur introuvable."), statusCode: 404);
            if (!user.IsActive || user.DeletedAtUtc is not null)
                return Results.Json(new ApiError(ErrorCodes.Validation, "Utilisateur introuvable ou inactif."), statusCode: 400);

            var vehicle = new Vehicle
            {
                Id = Ids.NewString(),
                UserId = req.UserId,
                Name = req.Name.Trim(),
                Description = req.Description?.Trim(),
                VehicleType = req.VehicleType.Trim(),
                Registration = req.Registration?.Trim(),
                InsurancePolicy = req.InsurancePolicy?.Trim(),
                InsuranceExpiryUtc = req.InsuranceExpiryUtc,
                TechnicalInspectionExpiryUtc = req.TechnicalInspectionExpiryUtc,
                Mileage = req.Mileage,
                Identifier = req.Identifier?.Trim(),
                ResponsibleUserId = req.ResponsibleUserId,
                Status = "active",
            };
            store.Create(vehicle);
            return Results.Ok(ToDto(vehicle));
        });

        group.MapPut(VehicleRoutes.Update("{id}"), (string id, VehicleUpdateRequest req, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null) return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();

            if (string.IsNullOrWhiteSpace(req.Name)) return Results.Json(new ApiError(ErrorCodes.Validation, "Nom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.VehicleType)) return Results.Json(new ApiError(ErrorCodes.Validation, "Type de bien obligatoire."), statusCode: 400);

            var updated = existing with
            {
                Name = req.Name.Trim(),
                Description = req.Description?.Trim(),
                VehicleType = req.VehicleType.Trim(),
                Registration = req.Registration?.Trim(),
                InsurancePolicy = req.InsurancePolicy?.Trim(),
                InsuranceExpiryUtc = req.InsuranceExpiryUtc,
                TechnicalInspectionExpiryUtc = req.TechnicalInspectionExpiryUtc,
                Mileage = req.Mileage,
                Identifier = req.Identifier?.Trim(),
                ResponsibleUserId = req.ResponsibleUserId,
                Status = req.Status,
            };
            store.Update(updated);
            return Results.Ok(ToDto(updated));
        });

        group.MapDelete(VehicleRoutes.Delete("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null) return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();

            store.SoftDelete(id);
            return Results.NoContent();
        });

        group.MapGet(VehicleRoutes.Maintenance("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetRead) && !caller.Value.Perms.Contains(Permissions.AssetManage))
                return Forbidden();
            var vehicle = store.Get(id);
            if (vehicle is null || vehicle.DeletedAtUtc is not null) return Results.NotFound();
            if (vehicle.UserId != caller.Value.UserId) return Forbidden();
            var history = store.ListForVehicle(id);
            return Results.Ok(history.Select(ToMaintenanceDto).ToList());
        });

        group.MapPost(VehicleRoutes.AddMaintenance("{id}"), (MaintenanceCreateRequest req, string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null) return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();
            if (string.IsNullOrWhiteSpace(req.Description)) return Results.Json(new ApiError(ErrorCodes.Validation, "Description obligatoire."), statusCode: 400);

            var performedBy = req.PerformedByUserId;
            if (performedBy is not null)
            {
                var performer = identity.FindUserById(performedBy);
                if (performer is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Utilisateur introuvable."), statusCode: 404);
            }

            var record = new MaintenanceRecord
            {
                Id = Ids.NewString(),
                VehicleId = id,
                PerformedAtUtc = req.PerformedAtUtc,
                Description = req.Description.Trim(),
                PerformedByUserId = performedBy,
                NextDueUtc = req.NextDueUtc,
            };
            store.AddMaintenance(record);
            return Results.Ok(ToMaintenanceDto(record));
        });
    }

    private static (string UserId, List<string> Perms)? Auth(HttpContext ctx, AccessTokenStore tokens, IdentityStore identity, ReminderStore reminderStore)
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

    private static VehicleDto ToDto(Vehicle v) => new(
        v.Id,
        v.UserId,
        v.Name,
        v.Description,
        v.VehicleType,
        v.Registration,
        v.InsurancePolicy,
        v.InsuranceExpiryUtc,
        v.TechnicalInspectionExpiryUtc,
        v.Mileage,
        v.Identifier,
        v.ResponsibleUserId,
        v.Status,
        v.CreatedAtUtc,
        v.UpdatedAtUtc,
        v.Revision);

    private static MaintenanceDto ToMaintenanceDto(MaintenanceRecord m) => new(
        m.Id,
        m.VehicleId,
        m.PerformedAtUtc,
        m.Description,
        m.PerformedByUserId,
        m.NextDueUtc,
        m.CreatedAtUtc,
        m.Revision);

        public static void MapMaintenanceReminders(IEndpointRouteBuilder endpoints, VehicleStore store, ReminderStore reminderStore, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapPost("/vehicles/{id}/maintenance/reminders", (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity, reminderStore);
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

