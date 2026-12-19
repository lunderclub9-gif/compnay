using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Records;

public static class EmployeeEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, EmployeeStore store, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet(EmployeeRoutes.List(), (HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeList)) return Forbidden();
            var list = store.ListActive();
            return Results.Ok(list.Select(ToDto).ToList());
        });

        group.MapGet(EmployeeRoutes.Get("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeRead) && !caller.Value.Perms.Contains(Permissions.EmployeeManage))
                return Forbidden();
            var employee = store.Get(id);
            if (employee is null || employee.DeletedAtUtc is not null) return Results.NotFound();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage) && employee.UserId != caller.Value.UserId)
                return Forbidden();
            return Results.Ok(ToDto(employee));
        });

        group.MapPost(EmployeeRoutes.Create(), (EmployeeCreateRequest req, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();

            if (string.IsNullOrWhiteSpace(req.UserId)) return Results.Json(new ApiError(ErrorCodes.Validation, "Utilisateur obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.FirstName)) return Results.Json(new ApiError(ErrorCodes.Validation, "Prénom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.LastName)) return Results.Json(new ApiError(ErrorCodes.Validation, "Nom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.Email)) return Results.Json(new ApiError(ErrorCodes.Validation, "Email obligatoire."), statusCode: 400);

            var user = identity.FindUserById(req.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Utilisateur introuvable."), statusCode: 404);
            if (!user.IsActive || user.DeletedAtUtc is not null)
                return Results.Json(new ApiError(ErrorCodes.Validation, "Utilisateur introuvable ou inactif."), statusCode: 400);
            if (store.ExistsByUserId(req.UserId))
                return Results.Json(new ApiError(ErrorCodes.Validation, "Un employé est déjà lié à cet utilisateur."), statusCode: 409);

            var employee = new Employee
            {
                Id = Ids.NewString(),
                UserId = req.UserId,
                FirstName = req.FirstName.Trim(),
                LastName = req.LastName.Trim(),
                Email = req.Email.Trim(),
                JobTitle = req.JobTitle?.Trim(),
                Department = req.Department?.Trim(),
                IsActive = true,
            };
            store.Create(employee);
            return Results.Ok(ToDto(employee));
        });

        group.MapPut(EmployeeRoutes.Update("{id}"), (string id, EmployeeUpdateRequest req, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null)
                return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();

            if (string.IsNullOrWhiteSpace(req.FirstName)) return Results.Json(new ApiError(ErrorCodes.Validation, "Prénom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.LastName)) return Results.Json(new ApiError(ErrorCodes.Validation, "Nom obligatoire."), statusCode: 400);
            if (string.IsNullOrWhiteSpace(req.Email)) return Results.Json(new ApiError(ErrorCodes.Validation, "Email obligatoire."), statusCode: 400);

            var updated = existing with
            {
                FirstName = req.FirstName.Trim(),
                LastName = req.LastName.Trim(),
                Email = req.Email.Trim(),
                JobTitle = req.JobTitle?.Trim(),
                Department = req.Department?.Trim(),
                IsActive = req.IsActive,
            };
            store.Update(updated);
            return Results.Ok(ToDto(updated));
        });

        group.MapPost(EmployeeRoutes.Deactivate("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null)
                return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();
            if (!existing.IsActive) return Results.Json(new ApiError(ErrorCodes.Validation, "L'employé est déjà inactif."), statusCode: 400);

            store.Deactivate(existing);
            return Results.Ok(ToDto(store.Get(id)!));
        });

        group.MapPost(EmployeeRoutes.Reactivate("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null)
                return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();
            if (existing.IsActive) return Results.Json(new ApiError(ErrorCodes.Validation, "L'employé est déjà actif."), statusCode: 400);

            store.Reactivate(existing);
            return Results.Ok(ToDto(store.Get(id)!));
        });

        group.MapDelete(EmployeeRoutes.Delete("{id}"), (string id, HttpContext ctx) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeManage)) return Forbidden();

            var existing = store.Get(id);
            if (existing is null || existing.DeletedAtUtc is not null)
                return Results.NotFound();
            if (existing.UserId != caller.Value.UserId) return Forbidden();

            store.SoftDelete(id);
            return Results.NoContent();
        });

        group.MapGet(EmployeeRoutes.Search(), (HttpContext ctx, string? q) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is null) return Unauth();
            if (!caller.Value.Perms.Contains(Permissions.EmployeeSearch) && !caller.Value.Perms.Contains(Permissions.EmployeeManage))
                return Forbidden();
            if (string.IsNullOrWhiteSpace(q)) return Results.Ok(Array.Empty<EmployeeDto>());
            var results = store.Search(q);
            return Results.Ok(results.Select(ToDto).ToList());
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

    private static EmployeeDto ToDto(Employee e) => new(
        e.Id,
        e.UserId,
        e.FirstName,
        e.LastName,
        e.Email,
        e.JobTitle,
        e.Department,
        e.IsActive,
        e.CreatedAtUtc,
        e.UpdatedAtUtc,
        e.Revision);
}
