using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Service.Configuration;
using System.Security.Cryptography;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.IO.Compression;

namespace CompanyGuard.Service.Backup;

public static class BackupEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, SqliteConnectionFactory factory, GuardPaths paths, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapPost("/backup/run", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRun)) return Forbid();

            var now = DateTimeOffset.UtcNow;
            var backupId = Ids.NewString();
            var fileName = $"backup-{now:yyyyMMdd-HHmmss}-{backupId}.zip";
            var filePath = Path.Combine(paths.BackupDirectory, fileName);
            Directory.CreateDirectory(paths.BackupDirectory);

            var tempDb = Path.Combine(Path.GetTempPath(), $"companyguard-snapshot-{backupId}.db");
            try
            {
                // Snapshot DB to a temp file then zip.
                using (var source = new SqliteConnection($"Data Source={paths.DatabaseFile}"))
                using (var dest = new SqliteConnection($"Data Source={tempDb}"))
                {
                    source.Open();
                    dest.Open();
                    source.BackupDatabase(dest);
                }

                using (var zip = ZipFile.Open(filePath, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(tempDb, "companyguard.db");
                    if (Directory.Exists(paths.BlobDirectory))
                    {
                        foreach (var f in Directory.GetFiles(paths.BlobDirectory, "*", SearchOption.AllDirectories))
                        {
                            var entryName = "blobs/" + Path.GetRelativePath(paths.BlobDirectory, f).Replace('\\', '/');
                            zip.CreateEntryFromFile(f, entryName);
                        }
                    }
                }

                var sha = ComputeSha256(filePath);
                var size = new FileInfo(filePath).Length;
                using var conn = factory.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "INSERT INTO backup_record (id, created_at_utc, completed_at_utc, path, size_bytes, sha256, schema_version, status) VALUES ($id,$created,$completed,$path,$size,$sha,0,1);";
                cmd.Parameters.AddWithValue("$id", backupId);
                cmd.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$completed", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$path", filePath);
                cmd.Parameters.AddWithValue("$size", size);
                cmd.Parameters.AddWithValue("$sha", sha);
                cmd.ExecuteNonQuery();

                return Results.Ok(new { Id = backupId, Sha256 = sha, SizeBytes = size });
            }
            catch
            {
                try { if (File.Exists(filePath)) File.Delete(filePath); } catch { }
                return Results.Problem("La sauvegarde a échoué.", statusCode: 500);
            }
            finally
            {
                try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
            }
        });

        group.MapGet("/backup/list", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRead)) return Forbid();

            using var conn = factory.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, created_at_utc, size_bytes, sha256, status FROM backup_record ORDER BY created_at_utc DESC;";
            using var r = cmd.ExecuteReader();
            var list = new List<object>();
            while (r.Read())
            {
                list.Add(new { Id = r.GetString(0), CreatedAtUtc = r.GetString(1), SizeBytes = r.GetInt64(2), Sha256 = r.GetString(3), Status = r.GetInt32(4) });
            }
            return Results.Ok(list);
        });
    }

    private static string ComputeSha256(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(sha.ComputeHash(stream));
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

    private static IResult Forbid() => Results.Json(new ApiError(ErrorCodes.Forbidden, "Accès refusé."), statusCode: 403);
}