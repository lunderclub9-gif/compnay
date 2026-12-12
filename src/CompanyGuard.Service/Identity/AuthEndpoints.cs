using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using CompanyGuard.Service.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Identity;

public static class AuthEndpoints
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public static void Map(IEndpointRouteBuilder endpoints, IdentityStore store, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1/auth");

        group.MapPost("/login", (LoginRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.Json(new ApiError(ErrorCodes.Validation, "Identifiant et mot de passe obligatoires."), statusCode: 400);
            }

            var user = store.FindUserByUserName(request.UserName);
            if (user is null || !user.IsActive || user.DeletedAtUtc is not null)
            {
                return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Identifiant ou mot de passe incorrect."), statusCode: 401);
            }
            if (user.LockedUntilUtc is { } locked && locked > DateTimeOffset.UtcNow)
            {
                return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Compte verrouillé."), statusCode: 423);
            }
            if (!Argon2PasswordHasher.Verify(request.Password, user.PasswordHash))
            {
                return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Identifiant ou mot de passe incorrect."), statusCode: 401);
            }

            // Create a device session for this login. The desktop is its own device.
            var device = store.CreateDevice(user.Id, "Bureau", "windows", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            var (session, refresh) = store.CreateSession(device.Id, user.Id, RefreshTokenLifetime);
            var access = tokens.Issue(user.Id, device.Id, AccessTokenLifetime);

            var role = store.RoleName(user.RoleId) ?? user.RoleId;
            return Results.Ok(new LoginResponse(
                access,
                refresh,
                DateTimeOffset.UtcNow.Add(AccessTokenLifetime),
                session.ExpiresAtUtc,
                user.Id,
                user.UserName,
                user.DisplayName,
                role,
                device.Id));
        });

        group.MapPost("/refresh", (RefreshRequest request) =>
        {
            var (session, newRefresh, reuse) = store.RotateRefresh(request.RefreshToken);
            if (reuse)
            {
                return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Jeton de rafraîchissement réutilisé. Toutes les sessions de cette famille sont révoquées."), statusCode: 401);
            }
            if (session is null || newRefresh is null)
            {
                return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Jeton de rafraîchissement invalide ou expiré."), statusCode: 401);
            }
            store.RevokeSession(session.Id, "rotated"); // mark old as rotated already done; ensure
            var user = store.FindUserById(session.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);
            tokens.RevokeForDevice(session.DeviceId);
            var access = tokens.Issue(user.Id, session.DeviceId, AccessTokenLifetime);
            return Results.Ok(new RefreshResponse(access, newRefresh, DateTimeOffset.UtcNow.Add(AccessTokenLifetime), session.ExpiresAtUtc));
        });

        group.MapPost("/logout", (LogoutRequest request) =>
        {
            var session = store.FindSessionByRefreshToken(request.RefreshToken);
            if (session is not null)
            {
                store.RevokeSession(session.Id, "logout");
                tokens.RevokeForDevice(session.DeviceId);
            }
            return Results.NoContent();
        });

        group.MapGet("/me", (HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
            var user = store.FindUserById(validated.Value.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);
            var permissions = store.PermissionsForRole(user.RoleId);
            var role = store.RoleName(user.RoleId) ?? user.RoleId;
            return Results.Ok(new MeResponse(user.Id, user.UserName, user.DisplayName, role, permissions));
        });
    }
}
