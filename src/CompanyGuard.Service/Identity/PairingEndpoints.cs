using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Identity;

public static class PairingEndpoints
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public static void Map(IEndpointRouteBuilder endpoints, IdentityStore store, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapPost("/pairing/keys", (HttpContext context, PairingKeyCreateRequest request) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);

            var user = store.FindUserById(validated.Value.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);

            var permissions = store.PermissionsForRole(user.RoleId);
            var canPairOther = permissions.Contains(Permissions.DevicePairOther);
            var canPairOwn = permissions.Contains(Permissions.DevicePairOwn);
            if (!canPairOwn && !canPairOther) return Results.Json(new ApiError(ErrorCodes.Forbidden, "Permission refusée."), statusCode: 403);

            var targetUserId = request.TargetUserId;
            if (targetUserId is not null && targetUserId != user.Id && !canPairOther)
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Association pour un autre utilisateur refusée."), statusCode: 403);
            }
            if (targetUserId is null) targetUserId = user.Id;

            var (key, code) = store.CreatePairingKey(user.Id, targetUserId, request.LifetimeMinutes ?? 10);
            return Results.Ok(new PairingKeyCreateResponse(key.Id, code, key.ExpiresAtUtc));
        });

        group.MapPost("/pairing/redeem", (PairingRedeemRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.Code)) return Results.Json(new ApiError(ErrorCodes.Validation, "Code manquant."), statusCode: 400);

            var key = store.FindPairingKeyByCode(request.Code);
            if (key is null) return Results.Json(new ApiError(ErrorCodes.Validation, "Code inconnu."), statusCode: 400);

            var now = DateTimeOffset.UtcNow;
            if (key.IsUsed) return Results.Json(new ApiError(ErrorCodes.Validation, "Code déjà utilisé."), statusCode: 400);
            if (key.IsExpired(now)) return Results.Json(new ApiError(ErrorCodes.Validation, "Code expiré."), statusCode: 400);
            if (key.AttemptCount >= 5) return Results.Json(new ApiError(ErrorCodes.Validation, "Trop de tentatives."), statusCode: 429);

            // Code matched by hash (FindPairingKeyByCode already hashed), so attempt count not incremented here.
            var targetUserId = key.TargetUserId;
            if (targetUserId is null) return Results.Json(new ApiError(ErrorCodes.Validation, "Code invalide."), statusCode: 400);

            var user = store.FindUserById(targetUserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Validation, "Utilisateur cible introuvable."), statusCode: 400);

            var device = store.CreateDevice(user.Id, request.DeviceName, request.Platform, request.PublicKey);
            store.MarkPairingUsed(key.Id, device.Id);

            var (session, refresh) = store.CreateSession(device.Id, user.Id, RefreshTokenLifetime);
            // Link to original family? new device family is fine.
            var access = tokens.Issue(user.Id, device.Id, AccessTokenLifetime);

            return Results.Ok(new PairingRedeemResponse(
                device.Id,
                access,
                refresh,
                DateTimeOffset.UtcNow.Add(AccessTokenLifetime),
                session.ExpiresAtUtc));
        });

        group.MapGet("/devices", (HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);

            var user = store.FindUserById(validated.Value.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);

            var permissions = store.PermissionsForRole(user.RoleId);
            string targetUser = validated.Value.UserId;
            // DeviceRead allows listing all; otherwise own devices.
            if (!permissions.Contains(Permissions.DeviceRead))
            {
                // only own
            }
            var devices = store.DevicesForUser(targetUser);
            var summaries = devices.Select(d => new DeviceSummary(d.Id, d.UserId, d.DeviceName, d.Platform, d.PairedAtUtc, d.LastSeenAtUtc, d.IsRevoked)).ToList();
            return Results.Ok(summaries);
        });

        group.MapDelete("/devices/{id}", (string id, HttpContext context, [Microsoft.AspNetCore.Mvc.FromBody] DeviceRevokeRequest? body) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
            var validated = tokens.Validate(token ?? string.Empty);
            if (validated is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);

            var user = store.FindUserById(validated.Value.UserId);
            if (user is null) return Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Utilisateur introuvable."), statusCode: 401);

            var permissions = store.PermissionsForRole(user.RoleId);
            if (!permissions.Contains(Permissions.DeviceRevoke))
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Permission refusée."), statusCode: 403);
            }

            var device = store.FindDevice(id);
            if (device is null) return Results.Json(new ApiError(ErrorCodes.NotFound, "Appareil introuvable."), statusCode: 404);

            store.RevokeDevice(id, body?.Reason ?? "revoked");
            tokens.RevokeForDevice(id);
            return Results.NoContent();
        });
    }
}
