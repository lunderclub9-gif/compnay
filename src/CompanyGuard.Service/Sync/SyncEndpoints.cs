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

public static class SyncEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, SqliteConnectionFactory factory, IdentityStore identity, AccessTokenStore tokens)
    {
        var group = endpoints.MapGroup("/api/v1");

        group.MapGet("/sync/pull", (HttpContext ctx, long since, string? deviceId) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (IsDeviceRevoked(factory, deviceId)) return DeviceRevoked();

            using var conn = factory.Open();
            using var tx = conn.BeginTransaction();

            // Regular changes.
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT id, entity_type, entity_id, operation, change_seq, payload_json, created_at_utc FROM change_log WHERE change_seq > $since ORDER BY change_seq LIMIT 500;";
            cmd.Parameters.AddWithValue("$since", since);
            using var r = cmd.ExecuteReader();
            var changes = new List<SyncChangeDto>();
            long next = since;
            while (r.Read())
            {
                var seq = r.GetInt64(4);
                changes.Add(new SyncChangeDto(r.GetString(1), r.GetString(2), r.GetString(3), seq, r.IsDBNull(5) ? null : r.GetString(5)));
                if (seq > next) next = seq;
            }
            r.Dispose();

            // Tombstones for deleted entities.
            using var tcmd = conn.CreateCommand();
            tcmd.Transaction = tx;
            tcmd.CommandText = "SELECT entity_type, entity_id, change_seq FROM tombstone WHERE change_seq > $since ORDER BY change_seq LIMIT 500;";
            tcmd.Parameters.AddWithValue("$since", since);
            using var tr = tcmd.ExecuteReader();
            while (tr.Read())
            {
                var seq = tr.GetInt64(2);
                changes.Add(new SyncChangeDto(tr.GetString(0), tr.GetString(1), "delete", seq, null));
                if (seq > next) next = seq;
            }

            // Update watermark.
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                UpsertWatermark(conn, tx, deviceId!, next, null);
            }

            tx.Commit();
            return Results.Ok(new SyncPullResponse(since, next, changes));
        });

        group.MapPost("/sync/push", (HttpContext ctx, SyncPushRequest req, string? deviceId) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (IsDeviceRevoked(factory, deviceId)) return DeviceRevoked();

            var results = new List<SyncPushResult>();
            using var conn = factory.Open();

            // Log sync start.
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
                    using var tx = conn.BeginTransaction();
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(op.IdempotencyKey))
                        {
                            using var existingCmd = conn.CreateCommand();
                            existingCmd.Transaction = tx;
                            existingCmd.CommandText = "SELECT change_seq FROM change_log WHERE idempotency_key=$key LIMIT 1;";
                            existingCmd.Parameters.AddWithValue("$key", op.IdempotencyKey);
                            var existingSeq = existingCmd.ExecuteScalar();
                            if (existingSeq is not null && existingSeq != DBNull.Value)
                            {
                                results.Add(new SyncPushResult(op.EntityId, true, op.BaseRevision, Convert.ToInt64(existingSeq, CultureInfo.InvariantCulture), null));
                                tx.Commit();
                                accepted++;
                                continue;
                            }
                        }

                        var currentRevision = GetRevision(conn, tx, op.EntityType, op.EntityId);
                        if (currentRevision.HasValue && currentRevision.Value != op.BaseRevision)
                        {
                            // Conflict: return current payload for client merge.
                            var conflictPayload = GetEntityPayload(conn, tx, op.EntityType, op.EntityId);
                            results.Add(new SyncPushResult(op.EntityId, false, currentRevision.Value, null, conflictPayload));
                            tx.Commit();
                            continue;
                        }

                        using var seqCmd = conn.CreateCommand();
                        seqCmd.Transaction = tx;
                        seqCmd.CommandText = "SELECT COALESCE(MAX(change_seq),0)+1 FROM change_log;";
                        var seq = Convert.ToInt64(seqCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

                        using var ins = conn.CreateCommand();
                        ins.Transaction = tx;
                        ins.CommandText = "INSERT INTO change_log (id, entity_type, entity_id, operation, change_seq, origin_device_id, payload_json, created_at_utc, idempotency_key) VALUES ($id,$type,$entity,$op,$seq,$origin,$payload,$created,$key);";
                        ins.Parameters.AddWithValue("$id", Ids.NewString());
                        ins.Parameters.AddWithValue("$type", op.EntityType);
                        ins.Parameters.AddWithValue("$entity", op.EntityId);
                        ins.Parameters.AddWithValue("$op", op.Operation);
                        ins.Parameters.AddWithValue("$seq", seq);
                        ins.Parameters.AddWithValue("$origin", (object?)deviceId ?? (object?)v.Value.UserId ?? DBNull.Value);
                        ins.Parameters.AddWithValue("$payload", (object?)op.PayloadJson ?? DBNull.Value);
                        ins.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                        ins.Parameters.AddWithValue("$key", (object?)op.IdempotencyKey ?? DBNull.Value);
                        ins.ExecuteNonQuery();

                        // Tombstone on delete.
                        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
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
                            // Bump revision on the entity if table supports it.
                            BumpRevision(conn, tx, op.EntityType, op.EntityId);
                        }

                        results.Add(new SyncPushResult(op.EntityId, true, (currentRevision ?? 0) + 1, seq, null));
                        tx.Commit();
                        accepted++;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }

                // Update watermark.
                if (!string.IsNullOrWhiteSpace(deviceId))
                {
                    var lastSeq = results.Where(r => r.ChangeSeq.HasValue).Select(r => r.ChangeSeq!.Value).DefaultIfEmpty(0).Max();
                    UpsertWatermark(conn, null, deviceId!, null, lastSeq);
                }

                // Mark sync log complete.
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
        cmd.CommandText = "SELECT 1 FROM device_revocation WHERE device_id=$d ORDER BY revoked_at_utc DESC LIMIT 1;";
        cmd.Parameters.AddWithValue("$d", deviceId);
        return cmd.ExecuteScalar() is not null;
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
        var table = entityType.ToLowerInvariant() switch
        {
            "contract" => "contract",
            "document" => "document",
            "task" => "task",
            "asset" => "asset",
            _ => null,
        };
        if (table is null) return null;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT revision FROM {table} WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", entityId);
        var value = cmd.ExecuteScalar();
        if (value is null || value == DBNull.Value) return null;
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static string? GetEntityPayload(SqliteConnection conn, SqliteTransaction tx, string entityType, string entityId)
    {
        // Return a minimal JSON payload with current revision for client merge.
        var table = entityType.ToLowerInvariant() switch
        {
            "contract" => "contract",
            "document" => "document",
            "task" => "task",
            "asset" => "asset",
            _ => null,
        };
        if (table is null) return null;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT * FROM {table} WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", entityId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        var dict = new Dictionary<string, object?>();
        for (int i = 0; i < r.FieldCount; i++) dict[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return System.Text.Json.JsonSerializer.Serialize(dict);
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
    private static IResult DeviceRevoked() => Results.Json(new ApiError(ErrorCodes.Forbidden, "Appareil révoqué."), statusCode: 403);
}
