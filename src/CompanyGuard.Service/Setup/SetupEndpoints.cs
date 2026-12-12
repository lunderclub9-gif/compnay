using CompanyGuard.Contracts;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Setup;

/// <summary>
/// First-run setup endpoints. They exist only while the one-time token is valid. They export and
/// verify the recovery kit and never return the data key, so the desktop can confirm the kit
/// without learning the encryption key.
/// </summary>
public static class SetupEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, StartupState state, FirstRunTokenStore tokens, RecoveryKitService kits)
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

        group.MapPost("/recovery-kit", async (HttpContext context, RecoveryKitExportRequest request) =>
        {
            if (!tokens.IsValid(context.Request.Headers[SetupHeaders.FirstRunToken]))
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Le jeton de première installation est absent ou expiré."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (string.IsNullOrWhiteSpace(request.Passphrase) || request.Passphrase.Length < RecoveryKitService.MinimumPassphraseLength)
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, $"La phrase de passe doit contenir au moins {RecoveryKitService.MinimumPassphraseLength} caractères."));
            }

            if (!TryResolveDestination(request.DestinationPath, out var destination, out var pathError))
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, pathError));
            }

            try
            {
                var written = kits.Export(destination, request.Passphrase);
                return Results.Ok(new RecoveryKitExportResponse(true, written, null));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, "Le kit n'a pas pu être écrit à cet emplacement."));
            }
            catch (ArgumentException exception)
            {
                return Results.Ok(new RecoveryKitExportResponse(false, null, exception.Message));
            }
        });

        group.MapPost("/recovery-kit/verify", (HttpContext context, RecoveryKitVerifyRequest request) =>
        {
            if (!tokens.IsValid(context.Request.Headers[SetupHeaders.FirstRunToken]))
            {
                return Results.Json(new ApiError(ErrorCodes.Forbidden, "Le jeton de première installation est absent ou expiré."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (!TryResolveExistingFile(request.KitPath, out var kitPath, out var pathError))
            {
                return Results.Ok(new RecoveryKitVerifyResponse(false, null, null, pathError));
            }

            var verification = kits.Verify(kitPath, request.Passphrase);
            if (verification.DataKey is { } key)
            {
                // The desktop only needs the boolean. The key never leaves the service.
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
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
        });
    }

    private static bool TryResolveDestination(string? requested, out string destination, out string error)
    {
        destination = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(requested))
        {
            error = "Indiquez l'emplacement du fichier du kit.";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(requested);
        }
        catch (ArgumentException)
        {
            error = "Le chemin du kit n'est pas valide.";
            return false;
        }

        var directory = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            error = "Le dossier de destination n'existe pas.";
            return false;
        }

        if (Directory.Exists(full))
        {
            error = "Le chemin du kit désigne un dossier.";
            return false;
        }

        destination = full;
        return true;
    }

    private static bool TryResolveExistingFile(string? requested, out string path, out string error)
    {
        path = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(requested))
        {
            error = "Indiquez le fichier du kit à vérifier.";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(requested);
        }
        catch (ArgumentException)
        {
            error = "Le chemin du kit n'est pas valide.";
            return false;
        }

        if (!File.Exists(full))
        {
            error = "Le fichier du kit est introuvable.";
            return false;
        }

        path = full;
        return true;
    }
}
