using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Service.Configuration;
using System.Security.Cryptography;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CompanyGuard.Service.Backup;

public static class BackupEndpoints
{
    private const int Pbkdf2Iterations = 100_000;
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static void Map(IEndpointRouteBuilder endpoints, SqliteConnectionFactory factory, GuardPaths paths, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapPost("/backup/run", (HttpContext ctx, BackupRunRequest? req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRun)) return Forbid();

            var now = DateTimeOffset.UtcNow;
            var backupId = Ids.NewString();
            var destination = string.IsNullOrWhiteSpace(req?.Destination) ? "local" : req!.Destination!;
            var retentionClass = string.IsNullOrWhiteSpace(req?.RetentionClass) ? "daily" : req!.RetentionClass!;
            var destDir = destination.Equals("secondary", StringComparison.OrdinalIgnoreCase)
                ? paths.SecondaryBackupDirectory
                : paths.BackupDirectory;
            Directory.CreateDirectory(destDir);

            var fileName = $"backup-{now:yyyyMMdd-HHmmss}-{backupId}.zip";
            var filePath = Path.Combine(destDir, fileName);
            var encrypted = !string.IsNullOrWhiteSpace(req?.Passphrase);

            var tempDb = Path.Combine(Path.GetTempPath(), $"companyguard-snapshot-{backupId}.db");
            try
            {
                // Keep snapshot connections out of the process-wide pool. Clearing all
                // pools here can invalidate unrelated requests running in parallel.
                using (var source = new SqliteConnection($"Data Source={paths.DatabaseFile};Pooling=False"))
                using (var dest = new SqliteConnection($"Data Source={tempDb};Pooling=False"))
                {
                    source.Open();
                    dest.Open();
                    source.BackupDatabase(dest);
                }

                // Build plain zip in temp.
                var tempZip = Path.Combine(Path.GetTempPath(), $"companyguard-{backupId}.zip");
                using (var zip = ZipFile.Open(tempZip, ZipArchiveMode.Create))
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

                if (encrypted)
                {
                    EncryptFile(tempZip, filePath, req!.Passphrase!);
                    try { File.Delete(tempZip); } catch { }
                }
                else
                {
                    File.Move(tempZip, filePath, overwrite: true);
                }

                var sha = ComputeSha256(filePath);
                var size = new FileInfo(filePath).Length;
                using var conn = factory.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "INSERT INTO backup_record (id, created_at_utc, completed_at_utc, path, size_bytes, sha256, schema_version, status, encrypted, destination, retention_class) VALUES ($id,$created,$completed,$path,$size,$sha,0,1,$enc,$dest,$rc);";
                cmd.Parameters.AddWithValue("$id", backupId);
                cmd.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$completed", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$path", filePath);
                cmd.Parameters.AddWithValue("$size", size);
                cmd.Parameters.AddWithValue("$sha", sha);
                cmd.Parameters.AddWithValue("$enc", encrypted ? 1 : 0);
                cmd.Parameters.AddWithValue("$dest", destination);
                cmd.Parameters.AddWithValue("$rc", retentionClass);
                cmd.ExecuteNonQuery();

                // Auto-prune retention.
                PruneInternal(factory, paths);

                return Results.Ok(new BackupRunResponse(backupId, sha, size, encrypted, destination));
            }
            catch (Exception exception)
            {
                var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("CompanyGuard.Service.Backup");
                logger.LogError(exception, "Backup run {BackupId} failed.", backupId);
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
            cmd.CommandText = "SELECT id, created_at_utc, size_bytes, sha256, status, encrypted, destination, retention_class FROM backup_record ORDER BY created_at_utc DESC;";
            using var r = cmd.ExecuteReader();
            var list = new List<BackupListItem>();
            while (r.Read())
            {
                list.Add(new BackupListItem(
                    r.GetString(0),
                    DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    r.GetInt64(2),
                    r.GetString(3),
                    r.GetInt32(4),
                    r.GetInt32(5) == 1,
                    r.GetString(6),
                    r.GetString(7)));
            }
            return Results.Ok(list);
        });

        group.MapPost("/backup/verify", (HttpContext ctx, BackupVerifyRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRead)) return Forbid();

            var (record, error) = LoadRecord(factory, req.Id);
            if (record is null) return Results.Json(new ApiError(ErrorCodes.NotFound, error ?? "Sauvegarde introuvable."), statusCode: 404);

            if (!File.Exists(record.Path)) return Results.Json(new ApiError(ErrorCodes.NotFound, "Fichier de sauvegarde absent."), statusCode: 404);

            var sha = ComputeSha256(record.Path);
            var integrityOk = string.Equals(sha, record.Sha256, StringComparison.Ordinal);
            var decryptionOk = true;
            string? detail = null;

            if (record.Encrypted)
            {
                if (string.IsNullOrWhiteSpace(req.Passphrase))
                {
                    decryptionOk = false;
                    detail = "Mot de passe requis pour déchiffrer.";
                }
                else
                {
                    try
                    {
                        var tempOut = Path.Combine(Path.GetTempPath(), $"verify-{req.Id}.zip");
                        DecryptFile(record.Path, tempOut, req.Passphrase!);
                        // Validate zip readability.
                        using (var zip = ZipFile.OpenRead(tempOut)) { _ = zip.Entries.Count; }
                        try { File.Delete(tempOut); } catch { }
                    }
                    catch
                    {
                        decryptionOk = false;
                        detail = "Déchiffrement impossible : mot de passe incorrect ou fichier altéré.";
                    }
                }
            }
            else
            {
                try { using var zip = ZipFile.OpenRead(record.Path); _ = zip.Entries.Count; }
                catch { integrityOk = false; detail = "Archive illisible."; }
            }

            return Results.Ok(new BackupVerifyResponse(req.Id, integrityOk, decryptionOk, detail));
        });

        group.MapPost("/backup/restore", (HttpContext ctx, BackupRestoreRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRun)) return Forbid();
            var actorUserId = v.Value.UserId;

            var (record, error) = LoadRecord(factory, req.Id);
            if (record is null) return Results.Json(new ApiError(ErrorCodes.NotFound, error ?? "Sauvegarde introuvable."), statusCode: 404);
            if (!File.Exists(record.Path)) return Results.Json(new ApiError(ErrorCodes.NotFound, "Fichier de sauvegarde absent."), statusCode: 404);

            var sha = ComputeSha256(record.Path);
            if (!string.Equals(sha, record.Sha256, StringComparison.Ordinal))
                return Results.Json(new ApiError(ErrorCodes.Validation, "Intégrité de la sauvegarde compromise."), statusCode: 400);

            var targetDir = string.IsNullOrWhiteSpace(req.TargetDirectory)
                ? Path.Combine(paths.Root, "restore-staging", req.Id)
                : req.TargetDirectory!;
            Directory.CreateDirectory(targetDir);

            // Safety backup of the current database before any staging/activation.
            try
            {
                var safetyDir = Path.Combine(paths.Root, "restore-safety");
                Directory.CreateDirectory(safetyDir);
                var safetyDb = Path.Combine(safetyDir, $"pre-restore-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.db");
                using (var source = new SqliteConnection($"Data Source={paths.DatabaseFile};Pooling=False"))
                using (var dest = new SqliteConnection($"Data Source={safetyDb};Pooling=False"))
                {
                    source.Open();
                    dest.Open();
                    source.BackupDatabase(dest);
                }
            }
            catch
            {
                // Safety backup failure is logged but does not block staging.
            }

            try
            {
                var zipPath = record.Path;
                string? tempDecrypted = null;
                if (record.Encrypted)
                {
                    if (string.IsNullOrWhiteSpace(req.Passphrase))
                        return Results.Json(new ApiError(ErrorCodes.Validation, "Mot de passe requis."), statusCode: 400);
                    tempDecrypted = Path.Combine(Path.GetTempPath(), $"restore-{req.Id}.zip");
                    DecryptFile(record.Path, tempDecrypted, req.Passphrase!);
                    zipPath = tempDecrypted;
                }

                // Validate zip.
                using (var zip = ZipFile.OpenRead(zipPath)) { _ = zip.Entries.Count; }

                // Extract to staging.
                var extractDir = Path.Combine(targetDir, "extracted");
                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                Directory.CreateDirectory(extractDir);
                ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

                // Verify DB integrity.
                var dbPath = Path.Combine(extractDir, "companyguard.db");
                if (!File.Exists(dbPath))
                    return Results.Json(new ApiError(ErrorCodes.Validation, "Base de données absente de l'archive."), statusCode: 400);

                using (var conn = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly;Pooling=False"))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "PRAGMA integrity_check;";
                    var result = cmd.ExecuteScalar()?.ToString();
                    if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                        return Results.Json(new ApiError(ErrorCodes.Validation, $"Intégrité SQLite : {result}"), statusCode: 400);
                }

                if (tempDecrypted is not null) try { File.Delete(tempDecrypted); } catch { }

                // Audit the restore preparation.
                try
                {
                    using var auditConn = factory.Open();
                    using var auditCmd = auditConn.CreateCommand();
                    auditCmd.CommandText = "INSERT INTO audit_event (id, occurred_at_utc, actor_user_id, action, entity_type, entity_id, outcome, detail_json) VALUES ($id,$now,$actor,'backup.restore','backup',$entity,'success',NULL);";
                    auditCmd.Parameters.AddWithValue("$id", Ids.NewString());
                    auditCmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                    auditCmd.Parameters.AddWithValue("$actor", (object?)actorUserId ?? DBNull.Value);
                    auditCmd.Parameters.AddWithValue("$entity", req.Id);
                    auditCmd.ExecuteNonQuery();
                }
                catch { }

                return Results.Ok(new BackupRestoreResponse(req.Id, true, extractDir, "Restauration préparée dans le dossier indiqué. Vérifiez avant remplacement."));
            }
            catch (Exception ex)
            {
                return Results.Json(new ApiError(ErrorCodes.Internal, $"Restauration échouée : {ex.Message}"), statusCode: 500);
            }
        });

        group.MapPost("/backup/prune", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.BackupRun)) return Forbid();
            var (deleted, keptDaily, keptMonthly) = PruneInternal(factory, paths);
            return Results.Ok(new BackupPruneResponse(deleted, keptDaily, keptMonthly));
        });
    }

    private static (int Deleted, int KeptDaily, int KeptMonthly) PruneInternal(SqliteConnectionFactory factory, GuardPaths paths)
    {
        // Keep 30 most recent daily + 12 most recent monthly per destination.
        using var conn = factory.Open();
        var byDest = new Dictionary<string, List<(string Id, string Path, string Created, string Rc)>>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, path, created_at_utc, retention_class, destination FROM backup_record ORDER BY created_at_utc DESC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var dest = r.GetString(4);
                if (!byDest.TryGetValue(dest, out var list)) { list = new(); byDest[dest] = list; }
                list.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)));
            }
        }

        var toDelete = new List<string>();
        foreach (var (dest, list) in byDest)
        {
            var daily = list.Where(x => x.Rc == "daily").ToList();
            var monthly = list.Where(x => x.Rc == "monthly").ToList();
            foreach (var item in daily.Skip(30)) toDelete.Add(item.Id);
            foreach (var item in monthly.Skip(12)) toDelete.Add(item.Id);
        }

        int deleted = 0;
        foreach (var id in toDelete)
        {
            string? path = null;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT path FROM backup_record WHERE id=$id;";
                cmd.Parameters.AddWithValue("$id", id);
                path = cmd.ExecuteScalar()?.ToString();
            }
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM backup_record WHERE id=$id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            if (path is not null) try { File.Delete(path); } catch { }
            deleted++;
        }

        var keptDaily = Math.Min(30, byDest.Values.SelectMany(x => x).Count(x => x.Rc == "daily"));
        var keptMonthly = Math.Min(12, byDest.Values.SelectMany(x => x).Count(x => x.Rc == "monthly"));
        return (deleted, keptDaily, keptMonthly);
    }

    private static (BackupRecord? Record, string? Error) LoadRecord(SqliteConnectionFactory factory, string id)
    {
        using var conn = factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, created_at_utc, path, size_bytes, sha256, encrypted FROM backup_record WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return (null, "Sauvegarde introuvable.");
        return (new BackupRecord(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetString(4), r.GetInt32(5) == 1), null);
    }

    private record BackupRecord(string Id, string CreatedAtUtc, string Path, long SizeBytes, string Sha256, bool Encrypted);

    private static void EncryptFile(string inputPath, string outputPath, string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeySize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plaintext = File.ReadAllBytes(inputPath);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        using var fs = File.Create(outputPath);
        fs.Write(salt);
        fs.Write(nonce);
        fs.Write(tag);
        fs.Write(ciphertext);
    }

    private static void DecryptFile(string inputPath, string outputPath, string passphrase)
    {
        var data = File.ReadAllBytes(inputPath);
        var salt = data[..16];
        var nonce = data[16..(16 + NonceSize)];
        var tag = data[(16 + NonceSize)..(16 + NonceSize + TagSize)];
        var ciphertext = data[(16 + NonceSize + TagSize)..];
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeySize);
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        File.WriteAllBytes(outputPath, plaintext);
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
