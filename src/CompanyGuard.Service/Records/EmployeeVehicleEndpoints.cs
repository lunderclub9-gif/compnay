using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Records;

public static class EmployeeVehicleEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, RecordStore store, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet("/employees", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeRead)) return Forbidden();
            var list = store.ListEmployees(v.Value.UserId).Select(e => ToDto(store, e)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/employees", (HttpContext ctx, EmployeeCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var e = new Employee
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, FirstName = req.FirstName, LastName = req.LastName,
                Email = req.Email, JobTitle = req.JobTitle, Department = req.Department, IsActive = true,
                CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateEmployee(e);
            store.BumpSyncRevision("employee", e.Id);
            return Results.Ok(ToDto(store, e));
        });
        group.MapGet("/employees/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeRead)) return Forbidden();
            var e = store.GetEmployee(id);
            if (e is null || e.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, e));
        });
        group.MapPut("/employees/{id}", (string id, HttpContext ctx, EmployeeUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();
            var existing = store.GetEmployee(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var e = new Employee
            {
                Id = existing.Id, UserId = existing.UserId, FirstName = req.FirstName, LastName = req.LastName,
                Email = req.Email, JobTitle = req.JobTitle, Department = req.Department, IsActive = req.IsActive,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateEmployee(e);
            store.BumpSyncRevision("employee", e.Id);
            return Results.Ok(ToDto(store, e));
        });
        group.MapPost("/employees/{id}/deactivate", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();
            var existing = store.GetEmployee(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var updated = new Employee
            {
                Id = existing.Id, UserId = existing.UserId, CreatedByUserId = existing.CreatedByUserId,
                FirstName = existing.FirstName, LastName = existing.LastName, Email = existing.Email,
                JobTitle = existing.JobTitle, Department = existing.Department, IsActive = false,
                CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = DateTimeOffset.UtcNow,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision,
                OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateEmployee(updated);
            store.BumpSyncRevision("employee", id);
            return Results.Ok(ToDto(store, updated));
        });
        group.MapPost("/employees/{id}/reactivate", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();
            var existing = store.GetEmployee(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var updated = new Employee
            {
                Id = existing.Id, UserId = existing.UserId, CreatedByUserId = existing.CreatedByUserId,
                FirstName = existing.FirstName, LastName = existing.LastName, Email = existing.Email,
                JobTitle = existing.JobTitle, Department = existing.Department, IsActive = true,
                CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = DateTimeOffset.UtcNow,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision,
                OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateEmployee(updated);
            store.BumpSyncRevision("employee", id);
            return Results.Ok(ToDto(store, updated));
        });
        group.MapGet("/employees/search", (string q, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeRead)) return Forbidden();
            var needle = q?.Trim() ?? string.Empty;
            var list = store.ListEmployees(v.Value.UserId)
                .Where(employee =>
                    string.IsNullOrEmpty(needle) ||
                    employee.FirstName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    employee.LastName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    employee.Email.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    (employee.JobTitle?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (employee.Department?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false))
                .Select(employee => ToDto(store, employee))
                .ToList();
            return Results.Ok(list);
        });
        group.MapDelete("/employees/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();
            var existing = store.GetEmployee(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteEmployee(id);
            store.BumpSyncRevision("employee", id);
            return Results.NoContent();
        });

        group.MapGet("/vehicles", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleRead)) return Forbidden();
            var list = store.ListVehicles(v.Value.UserId).Select(x => ToDto(store, x)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/vehicles", (HttpContext ctx, VehicleCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleManage)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var vehicle = new Vehicle
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, Name = req.Name, Description = req.Description,
                VehicleType = req.VehicleType, Registration = req.Registration, InsurancePolicy = req.InsurancePolicy,
                InsuranceExpiryUtc = req.InsuranceExpiryUtc, TechnicalInspectionExpiryUtc = req.TechnicalInspectionExpiryUtc,
                Mileage = req.Mileage, Identifier = req.Identifier, ResponsibleUserId = req.ResponsibleUserId, Status = "active",
                CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateVehicle(vehicle);
            store.BumpSyncRevision("vehicle", vehicle.Id);
            return Results.Ok(ToDto(store, vehicle));
        });
        group.MapGet("/vehicles/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleRead)) return Forbidden();
            var vehicle = store.GetVehicle(id);
            if (vehicle is null || vehicle.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, vehicle));
        });
        group.MapPut("/vehicles/{id}", (string id, HttpContext ctx, VehicleUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleManage)) return Forbidden();
            var existing = store.GetVehicle(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var vehicle = new Vehicle
            {
                Id = existing.Id, UserId = existing.UserId, Name = req.Name, Description = req.Description,
                VehicleType = req.VehicleType, Registration = req.Registration, InsurancePolicy = req.InsurancePolicy,
                InsuranceExpiryUtc = req.InsuranceExpiryUtc, TechnicalInspectionExpiryUtc = req.TechnicalInspectionExpiryUtc,
                Mileage = req.Mileage, Identifier = req.Identifier, ResponsibleUserId = req.ResponsibleUserId, Status = req.Status,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateVehicle(vehicle);
            store.BumpSyncRevision("vehicle", vehicle.Id);
            return Results.Ok(ToDto(store, vehicle));
        });
        group.MapDelete("/vehicles/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleManage)) return Forbidden();
            var existing = store.GetVehicle(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteVehicle(id);
            store.BumpSyncRevision("vehicle", id);
            return Results.NoContent();
        });
        group.MapGet("/vehicles/{id}/maintenance", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleRead)) return Forbidden();
            var vehicle = store.GetVehicle(id);
            if (vehicle is null || vehicle.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(store.ListVehicleMaintenance(id).ToList());
        });
        group.MapPost("/vehicles/{id}/maintenance", (string id, HttpContext ctx, MaintenanceCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.VehicleManage)) return Forbidden();
            var vehicle = store.GetVehicle(id);
            if (vehicle is null || vehicle.UserId != v.Value.UserId) return Results.NotFound();
            var maintenance = new MaintenanceRecord
            {
                Id = Ids.NewString(),
                AssetId = id,
                PerformedAtUtc = req.PerformedAtUtc,
                Description = req.Description,
                PerformedByUserId = req.PerformedByUserId ?? v.Value.UserId,
                NextDueUtc = req.NextDueUtc,
                CreatedAtUtc = DateTimeOffset.UtcNow,
            };
            store.AddVehicleMaintenance(maintenance);
            store.BumpSyncRevision("vehicle", id);
            return Results.Ok(maintenance);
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

    private static EmployeeDto ToDto(RecordStore store, Employee e) => new(e.Id, e.UserId, e.FirstName, e.LastName, e.Email, e.JobTitle, e.Department, e.IsActive, e.CreatedAtUtc, e.UpdatedAtUtc, store.SyncRevision("employee", e.Id));
    private static VehicleDto ToDto(RecordStore store, Vehicle v) => new(v.Id, v.UserId, v.Name, v.Description, v.VehicleType, v.Registration, v.InsurancePolicy, v.InsuranceExpiryUtc, v.TechnicalInspectionExpiryUtc, v.Mileage, v.Identifier, v.ResponsibleUserId, v.Status, v.CreatedAtUtc, v.UpdatedAtUtc, store.SyncRevision("vehicle", v.Id));
}
