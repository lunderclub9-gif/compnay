using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using System.Globalization;

namespace CompanyGuard.Service.Sync;

/// <summary>
/// Baseline offline synchronisation. Pull always runs before push on the client.
/// Every operation is checked against the caller's permissions, every accepted change bumps a
/// per-entity revision stored in <c>sync_entity_revision</c>, and a revoked device is refused
/// on every call.
/// </summary>
public static class SyncEndpoints
{
    private const int MaxPullItems = 500;
    private const int MaxPushOperations = 200;

    private sealed record EntityPermissions(string Read, string Create, string Update, string Delete);

    private static readonly Dictionary<string, EntityPermissions> Entities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["reminder"] = new(Permissions.ReminderRead, Permissions.ReminderCreate, Permissions.ReminderUpdate, Permissions.ReminderDelete),
        ["task"] = new(Permissions.TaskRead, Permissions.TaskCreate, Permissions.TaskUpdate, Permissions.TaskDelete),
        ["contract"] = new(Permissions.ContractRead, Permissions.ContractCreate, Permissions.ContractUpdate, Permissions.ContractDelete),
        ["document"] = new(Permissions.DocumentRead, Permissions.DocumentUpload, Permissions.DocumentUpload, Permissions.DocumentDelete),
        ["asset"] = new(Permissions.AssetRead, Permissions.AssetManage, Permissions.AssetManage, Permissions.AssetManage),
    };

    public static void Map(IEndpointRouteBuilder endpoints, SqliteConnectionFactory factory, IdentityStore identity, AccessTokenStore tokens, SyncEntityApplier applier)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet("/sync/pull", (HttpContext ctx, long since, string? deviceId) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is not { } c) return Unauth();
            if (IsDeviceRevoked(factory, deviceId)) return DeviceRevoked();

            var readable = Entities
                .Where(pair => c.Permissions.Contains(pair.Value.Read))
                .Select(pair => pair.Key.ToLowerInvariant())
                .ToList();
            if (readable.Count == 0) return Forbidden("Aucune donnée ne peut être synchronisée pour ce rôle.");

            using var conn = factory.Open();
            using var tx = conn.BeginTransaction();

            var typeParameters = readable.Select((_, index) => "$type" + index.ToString(CultureInfo.InvariantCulture)).ToList();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"""
                SELECT c.entity_type, c.entity_id, c.operation, c.change_seq, c.payload_json,
                       COALESCE(r.revision, 0)
                FROM (
                    SELECT entity_type, entity_id, operation, change_seq, payload_json
                    FROM change_log WHERE change_seq > $since
                    UNION ALL
                    SELECT entity_type, entity_id, 'delete', change_seq, NULL
                    FROM tombstone t
                    WHERE t.change_seq > $since
                      AND NOT EXISTS (
                          SELECT 1 FROM change_log c
                          WHERE c.entity_type = t.entity_type
                            AND c.entity_id = t.entity_id
                            AND c.change_seq = t.change_seq
                      )
                ) c
                LEFT JOIN sync_entity_revision r
                    ON r.entity_type = c.entity_type AND r.entity_id = c.entity_id
                WHERE lower(c.entity_type) IN ({string.Join(",", typeParameters)})
                ORDER BY c.change_seq LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$since", since);
            cmd.Parameters.AddWithValue("$limit", MaxPullItems);
            for (var index = 0; index < readable.Count; index++)
            {
                cmd.Parameters.AddWithValue(typeParameters[index], readable[index]);
            }

            var changes = new List<SyncChangeDto>();
            var next = since;
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var seq = reader.GetInt64(3);
                    changes.Add(new SyncChangeDto(reader.GetString(0), reader.GetString(1), reader.GetString(2), seq, reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetInt64(5)));
                    if (seq > next) next = seq;
                }
            }

            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                TouchDevice(conn, tx, deviceId!);
                UpsertWatermark(conn, tx, deviceId!, next, null);
            }

            tx.Commit();
            return Results.Ok(new SyncPullResponse(since, next, changes));
        });

        group.MapPost("/sync/push", (HttpContext ctx, SyncPushRequest req, string? deviceId) =>
        {
            var caller = Auth(ctx, tokens, identity);
            if (caller is not { } c) return Unauth();
            if (IsDeviceRevoked(factory, deviceId)) return DeviceRevoked();

            if (req.Operations is null || req.Operations.Count == 0)
            {
                return Results.Ok(new SyncPushResponse(Array.Empty<SyncPushResult>()));
            }
            if (req.Operations.Count > MaxPushOperations)
            {
                return Results.Json(new ApiError(ErrorCodes.Validation, $"Un envoi est limité à {MaxPushOperations} opérations."), statusCode: 400);
            }

            var permissions = c.Permissions;
            var ownerUserId = c.UserId;
            var results = new List<SyncPushResult>();
            using var conn = factory.Open();

            var syncLogId = Ids.NewString();
            using (var scmd = conn.CreateCommand())
            {
                scmd.CommandText = "INSERT INTO sync_log (id, device_id, direction, started_at_utc, status) VALUES ($id,$dev,'push',$started,'running');";
                scmd.Parameters.AddWithValue("$id", syncLogId);
                scmd.Parameters.AddWithValue("$dev", (object?)deviceId ?? DBNull.Value);
                scmd.Parameters.AddWithValue("$started", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                scmd.ExecuteNonQuery();
            }

            int accepted = 0;
            try
            {
                foreach (var op in req.Operations)
                {
                    if (string.IsNullOrWhiteSpace(op.EntityId) || string.IsNullOrWhiteSpace(op.EntityType))
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, "Entité invalide."));
                        continue;
                    }
                    if (!Entities.TryGetValue(op.EntityType, out var entityPermissions))
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, "Type d'entité non pris en charge pour la synchronisation."));
                        continue;
                    }

                    var operation = (op.Operation ?? string.Empty).Trim().ToLowerInvariant();
                    var requiredPermission = operation switch
                    {
                        "create" => entityPermissions.Create,
                        "update" => entityPermissions.Update,
                        "delete" => entityPermissions.Delete,
                        _ => null,
                    };
                    if (requiredPermission is null)
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, "Opération de synchronisation inconnue."));
                        continue;
                    }
                    if (!permissions.Contains(requiredPermission))
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, "Permission refusée pour cette opération."));
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(op.IdempotencyKey))
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, "Clé d'idempotence obligatoire."));
                        continue;
                    }

                    if (!applier.Validate(op.EntityType, operation, op.PayloadJson, out var validationError))
                    {
                        results.Add(new SyncPushResult(op.EntityId, false, null, null, null, validationError));
                        continue;
                    }

                    using var tx = conn.BeginTransaction();
                    try
                    {
                        using (var existingCmd = conn.CreateCommand())
                        {
                            existingCmd.Transaction = tx;
                            existingCmd.CommandText = "SELECT change_seq FROM change_log WHERE idempotency_key=$key AND entity_type=$type AND entity_id=$entity LIMIT 1;";
                            existingCmd.Parameters.AddWithValue("$key", op.IdempotencyKey);
                            existingCmd.Parameters.AddWithValue("$type", op.EntityType);
                            existingCmd.Parameters.AddWithValue("$entity", op.EntityId);
                            var existingSeq = existingCmd.ExecuteScalar();
                            if (existingSeq is not null && existingSeq != DBNull.Value)
                            {
                                var revision = GetRevision(conn, tx, op.EntityType, op.EntityId) ?? 0;
                                tx.Commit();
                                // Re-apply the payload: a crash after the change log commit but before
                                // the local row was written is repaired here without duplicating it.
                                if (!applier.Apply(op, ownerUserId))
                                {
                                    results.Add(new SyncPushResult(op.EntityId, false, revision, Convert.ToInt64(existingSeq, CultureInfo.InvariantCulture), null, "L'enregistrement local a échoué."));
                                    continue;
                                }
                                results.Add(new SyncPushResult(op.EntityId, true, revision, Convert.ToInt64(existingSeq, CultureInfo.InvariantCulture), null));
                                accepted++;
                                continue;
                            }
                        }

                        var currentRevision = GetRevision(conn, tx, op.EntityType, op.EntityId) ?? 0;
                        if (currentRevision != op.BaseRevision)
                        {
                            var conflictPayload = GetEntityPayload(conn, tx, op.EntityType, op.EntityId);
                            results.Add(new SyncPushResult(op.EntityId, false, currentRevision, null, conflictPayload, "Conflit de révision."));
                            tx.Commit();
                            continue;
                        }

                        // Allocate the event sequence through the single-row counter created by
                        // migration 0008. Updating that row inside this transaction serializes
                        // concurrent writers; MAX(change_seq)+1 was race-prone under parallel pushes.
                        using var seqCmd = conn.CreateCommand();
                        seqCmd.Transaction = tx;
                        seqCmd.CommandText = "UPDATE sync_sequence SET next_seq = next_seq + 1 WHERE id = 1;";
                        seqCmd.ExecuteNonQuery();
                        seqCmd.CommandText = "SELECT next_seq FROM sync_sequence WHERE id = 1;";
                        var seq = Convert.ToInt64(seqCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

                        using (var ins = conn.CreateCommand())
                        {
                            ins.Transaction = tx;
                            ins.CommandText = "INSERT INTO change_log (id, entity_type, entity_id, operation, change_seq, origin_device_id, payload_json, created_at_utc, idempotency_key) VALUES ($id,$type,$entity,$op,$seq,$origin,$payload,$created,$key);";
                            ins.Parameters.AddWithValue("$id", Ids.NewString());
                            ins.Parameters.AddWithValue("$type", op.EntityType);
                            ins.Parameters.AddWithValue("$entity", op.EntityId);
                            ins.Parameters.AddWithValue("$op", operation);
                            ins.Parameters.AddWithValue("$seq", seq);
                            ins.Parameters.AddWithValue("$origin", (object?)deviceId ?? (object?)c.UserId ?? DBNull.Value);
                            ins.Parameters.AddWithValue("$payload", (object?)op.PayloadJson ?? DBNull.Value);
                            ins.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                            ins.Parameters.AddWithValue("$key", op.IdempotencyKey);
                            ins.ExecuteNonQuery();
                        }

                        if (operation == "delete")
                        {
                            using var tins = conn.CreateCommand();
                            tins.Transaction = tx;
                            tins.CommandText = "INSERT OR REPLACE INTO tombstone (id, entity_type, entity_id, deleted_at_utc, origin_device_id, change_seq) VALUES ($id,$type,$entity,$deleted,$origin,$seq);";
                            tins.Parameters.AddWithValue("$id", Ids.NewString());
                            tins.Parameters.AddWithValue("$type", op.EntityType);
                            tins.Parameters.AddWithValue("$entity", op.EntityId);
                            tins.Parameters.AddWithValue("$deleted", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                            tins.Parameters.AddWithValue("$origin", (object?)deviceId ?? DBNull.Value);
                            tins.Parameters.AddWithValue("$seq", seq);
                            tins.ExecuteNonQuery();
                        }
                        else
                        {
                            BumpRevision(conn, tx, op.EntityType, op.EntityId);
                        }

                        var newRevision = currentRevision + 1;
                        SetRevision(conn, tx, op.EntityType, op.EntityId, newRevision);
                        tx.Commit();

                        if (!applier.Apply(op, ownerUserId))
                        {
                            results.Add(new SyncPushResult(op.EntityId, false, newRevision, seq, null, "L'enregistrement local a échoué."));
                            continue;
                        }

                        results.Add(new SyncPushResult(op.EntityId, true, newRevision, seq, null));
                        accepted++;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }

                if (!string.IsNullOrWhiteSpace(deviceId))
                {
                    var lastSeq = results.Where(r => r.ChangeSeq.HasValue).Select(r => r.ChangeSeq!.Value).DefaultIfEmpty(0).Max();
                    TouchDevice(conn, null, deviceId!);
                    UpsertWatermark(conn, null, deviceId!, null, lastSeq);
                }

                using (var ucmd = conn.CreateCommand())
                {
                    ucmd.CommandText = "UPDATE sync_log SET completed_at_utc=$c, status='completed', item_count=$n WHERE id=$id;";
                    ucmd.Parameters.AddWithValue("$c", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                    ucmd.Parameters.AddWithValue("$n", accepted);
                    ucmd.Parameters.AddWithValue("$id", syncLogId);
                    ucmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                using var ucmd = conn.CreateCommand();
                ucmd.CommandText = "UPDATE sync_log SET completed_at_utc=$c, status='failed', detail=$d WHERE id=$id;";
                ucmd.Parameters.AddWithValue("$c", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                ucmd.Parameters.AddWithValue("$d", ex.Message);
                ucmd.Parameters.AddWithValue("$id", syncLogId);
                ucmd.ExecuteNonQuery();
                return Results.Problem("La synchronisation a échoué.", statusCode: 500);
            }

            return Results.Ok(new SyncPushResponse(results));
        });
    }

    private static bool IsDeviceRevoked(SqliteConnectionFactory factory, string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        using var conn = factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT 1 FROM device_revocation WHERE device_id = $d
            UNION ALL
            SELECT 1 FROM device WHERE id = $d AND revoked_at_utc IS NOT NULL
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$d", deviceId);
        return cmd.ExecuteScalar() is not null;
    }

    private static void TouchDevice(SqliteConnection conn, SqliteTransaction? tx, string deviceId)
    {
        using var cmd = conn.CreateCommand();
        if (tx is not null) cmd.Transaction = tx;
        cmd.CommandText = "UPDATE device SET last_seen_at_utc=$now WHERE id=$d;";
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$d", deviceId);
        cmd.ExecuteNonQuery();
    }

    private static void UpsertWatermark(SqliteConnection conn, SqliteTransaction? tx, string deviceId, long? pulled, long? pushed)
    {
        using var cmd = conn.CreateCommand();
        if (tx is not null) cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO sync_watermark (device_id, last_pulled_seq, last_pushed_seq, updated_at_utc)
VALUES ($d, COALESCE($p,0), COALESCE($q,0), $u)
ON CONFLICT(device_id) DO UPDATE SET
  last_pulled_seq = CASE WHEN $p IS NULL THEN last_pulled_seq ELSE MAX(last_pulled_seq, $p) END,
  last_pushed_seq = CASE WHEN $q IS NULL THEN last_pushed_seq ELSE MAX(last_pushed_seq, $q) END,
  updated_at_utc = $u;";
        cmd.Parameters.AddWithValue("$d", deviceId);
        cmd.Parameters.AddWithValue("$p", (object?)pulled ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$q", (object?)pushed ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$u", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    private static long? GetRevision(SqliteConnection conn, SqliteTransaction tx, string entityType, string entityId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT revision FROM sync_entity_revision WHERE entity_type=$type AND entity_id=$id;";
        cmd.Parameters.AddWithValue("$type", entityType);
        cmd.Parameters.AddWithValue("$id", entityId);
        var value = cmd.ExecuteScalar();
        return value is null || value == DBNull.Value ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static void SetRevision(SqliteConnection conn, SqliteTransaction tx, string entityType, string entityId, long revision)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO sync_entity_revision (entity_type, entity_id, revision, updated_at_utc)
VALUES ($type, $id, $revision, $updated)
ON CONFLICT(entity_type, entity_id) DO UPDATE SET revision = excluded.revision, updated_at_utc = excluded.updated_at_utc;";
        cmd.Parameters.AddWithValue("$type", entityType);
        cmd.Parameters.AddWithValue("$id", entityId);
        cmd.Parameters.AddWithValue("$revision", revision);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    private static string? GetEntityPayload(SqliteConnection conn, SqliteTransaction tx, string entityType, string entityId)
    {
        var table = entityType.ToLowerInvariant() switch
        {
            "reminder" => "reminder",
            "contract" => "contract",
            "document" => "document",
            "task" => "task",
            "asset" => "asset",
            _ => null,
        };
        if (table is not null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"SELECT * FROM {table} WHERE id=$id;";
            cmd.Parameters.AddWithValue("$id", entityId);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                var dict = new Dictionary<string, object?>();
                for (int i = 0; i < r.FieldCount; i++) dict[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                return System.Text.Json.JsonSerializer.Serialize(dict);
            }
        }

        // The entity may exist only in the change log (created through sync).
        using var latest = conn.CreateCommand();
        latest.Transaction = tx;
        latest.CommandText = "SELECT payload_json FROM change_log WHERE entity_type=$type AND entity_id=$id ORDER BY change_seq DESC LIMIT 1;";
        latest.Parameters.AddWithValue("$type", entityType);
        latest.Parameters.AddWithValue("$id", entityId);
        return latest.ExecuteScalar() as string;
    }

    private static void BumpRevision(SqliteConnection conn, SqliteTransaction tx, string entityType, string entityId)
    {
        var table = entityType.ToLowerInvariant() switch
        {
            "contract" => "contract",
            "document" => "document",
            "task" => "task",
            "asset" => "asset",
            _ => null,
        };
        if (table is null) return;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"UPDATE {table} SET revision = revision + 1, updated_at_utc = $u WHERE id = $id;";
        cmd.Parameters.AddWithValue("$u", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", entityId);
        cmd.ExecuteNonQuery();
    }

    private static (string UserId, List<string> Permissions)? Auth(HttpContext ctx, AccessTokenStore tokens, IdentityStore identity)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
        var validated = tokens.Validate(token ?? string.Empty);
        if (validated is null) return null;
        var user = identity.FindUserById(validated.Value.UserId);
        if (user is null) return null;
        return (validated.Value.UserId, identity.PermissionsForRole(user.RoleId).ToList());
    }

    private static IResult Unauth() => Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
    private static IResult DeviceRevoked() => Results.Json(new ApiError(ErrorCodes.Forbidden, "Appareil révoqué."), statusCode: 403);
    private static IResult Forbidden(string message) => Results.Json(new ApiError(ErrorCodes.Forbidden, message), statusCode: 403);
}
