using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Identity;
using CompanyGuard.Service.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Setup;

/// <summary>
/// First-run setup endpoints. They exist only while the one-time token is valid. They build and
/// verify the recovery kit and never return the data key, so the desktop can confirm the kit
/// without learning the encryption key.
///
/// Security review note: the service never accepts a destination path. The kit travels back in the
/// response body (over the pinned HTTPS channel) and the desktop saves it locally. A Windows
/// Service must not be an arbitrary file writer on behalf of a client.
/// </summary>
public static class SetupEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, StartupState state, FirstRunTokenStore tokens, RecoveryKitService kits, IdentityStore? identity = null)
    {
        var group = endpoints.MapGroup(SetupRoutes.Prefix);

        group.MapGet("/status", () =>
        {
            var tokenState = tokens.Read();
            return Results.Ok(new SetupStatusResponse(
                SetupPending: tokenState.ConsumedAtUtc is null,
                RecoveryKitVerified: tokenState.ConsumedAtUtc is not null,
                Version: state.Version,
                SchemaVersion: state.SchemaVersion));
        });

        group.MapPost("/recovery-kit", (HttpContext context, RecoveryKitExportRequest request) =>
        {
            if (!tokens.IsValid(context.Request.Headers[SetupHeaders.FirstRunToken]))
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Le jeton de première installation est absent ou expiré."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (string.IsNullOrWhiteSpace(request.Passphrase) || request.Passphrase.Length < RecoveryKitService.MinimumPassphraseLength)
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, null, null, $"La phrase de passe doit contenir au moins {RecoveryKitService.MinimumPassphraseLength} caractères."));
            }

            try
            {
                var kit = kits.CreateKit(request.Passphrase);
                return Results.Ok(new RecoveryKitExportResponse(
                    Exported: true,
                    KitBase64: Convert.ToBase64String(kit.Bytes),
                    KitId: kit.KitId,
                    CreatedAtUtc: kit.CreatedAtUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    Error: null));
            }
            catch (ArgumentException exception)
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, null, null, exception.Message));
            }
        });

        group.MapPost("/recovery-kit/verify", (HttpContext context, RecoveryKitVerifyRequest request) =>
        {
            if (!tokens.IsValid(context.Request.Headers[SetupHeaders.FirstRunToken]))
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Le jeton de première installation est absent ou expiré."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (!TryDecodeKit(request.KitBase64, out var kitBytes, out var decodeError))
            {
                return Results.Ok(new RecoveryKitVerifyResponse(false, null, null, decodeError));
            }

            try
            {
                var verification = kits.Verify(kitBytes, request.Passphrase);
                if (verification.DataKey is { } key)
                {
                    // The desktop only needs the boolean. The key never leaves the service.
                    CryptographicOperations.ZeroMemory(key);
                }

                if (verification.IsValid)
                {
                    tokens.Consume();
                }

                return Results.Ok(new RecoveryKitVerifyResponse(
                    Valid: verification.IsValid,
                    KitId: verification.IsValid ? verification.KitId : null,
                    CreatedAtUtc: verification.CreatedAtUtc?.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    Error: verification.FailureReason));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kitBytes);
            }
        });

        if (identity is not null)
        {
            group.MapPost("/admin", (HttpContext context, AdminAccountCreateRequest request) =>
            {
                if (!tokens.IsValid(context.Request.Headers[SetupHeaders.FirstRunToken]))
                {
                    return Results.Json(new ApiError(ErrorCodes.Forbidden, "Le jeton de première installation est absent ou expiré."), statusCode: StatusCodes.Status403Forbidden);
                }
                if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
                {
                    return Results.Json(new ApiError(ErrorCodes.Validation, "Identifiant et mot de passe (8 caractères min.) obligatoires."), statusCode: 400);
                }
                var hash = Argon2PasswordHasher.Hash(request.Password);
                var user = identity.CreateUser(request.UserName, request.DisplayName ?? request.UserName, hash, "role-administrator");
                return Results.Ok(new AdminAccountCreateResponse(user.Id, user.UserName));
            });
        }
    }

    private static bool TryDecodeKit(string? base64, out byte[] bytes, out string error)
    {
        bytes = [];
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(base64))
        {
            error = "Aucun contenu de kit n'a été fourni.";
            return false;
        }

        if (base64.Length > RecoveryKitLimits.MaxKitBase64Length)
        {
            error = "Le contenu du kit est trop volumineux pour être un kit valide.";
            return false;
        }

        var buffer = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64, buffer, out var written))
        {
            error = "Le contenu du kit n'est pas encodé correctement.";
            return false;
        }

        if (written == 0 || written > RecoveryKitLimits.MaxKitBytes)
        {
            error = "Le contenu du kit est vide ou trop volumineux.";
            return false;
        }

        bytes = buffer[..written];
        return true;
    }
}
