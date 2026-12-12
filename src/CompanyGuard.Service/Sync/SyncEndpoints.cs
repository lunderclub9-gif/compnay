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

        group.MapGet("/sync/pull", (HttpContext ctx, long since) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            using var conn = factory.Open();
            using var cmd = conn.CreateCommand();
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
            return Results.Ok(new SyncPullResponse(since, next, changes));
        });

        group.MapPost("/sync/push", (HttpContext ctx, SyncPushRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            var results = new List<SyncPushResult>();
            using var conn = factory.Open();
            foreach (var op in req.Operations)
            {
                if (!string.IsNullOrWhiteSpace(op.IdempotencyKey))
                {
                    using var existingCmd = conn.CreateCommand();
                    existingCmd.CommandText = "SELECT change_seq FROM change_log WHERE idempotency_key=$key LIMIT 1;";
                    existingCmd.Parameters.AddWithValue("$key", op.IdempotencyKey);
                    var existingSeq = existingCmd.ExecuteScalar();
                    if (existingSeq is not null && existingSeq != DBNull.Value)
                    {
                        results.Add(new SyncPushResult(op.EntityId, true, op.BaseRevision, Convert.ToInt64(existingSeq, CultureInfo.InvariantCulture), null));
                        continue;
                    }
                }

                var currentRevision = GetRevision(conn, op.EntityType, op.EntityId);
                if (currentRevision.HasValue && currentRevision.Value != op.BaseRevision)
                {
                    results.Add(new SyncPushResult(op.EntityId, false, currentRevision.Value, null, null));
                    continue;
                }

                using var seqCmd = conn.CreateCommand();
                seqCmd.CommandText = "SELECT COALESCE(MAX(change_seq),0)+1 FROM change_log;";
                var seq = Convert.ToInt64(seqCmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO change_log (id, entity_type, entity_id, operation, change_seq, origin_device_id, payload_json, created_at_utc, idempotency_key) VALUES ($id,$type,$entity,$op,$seq,$origin,$payload,$created,$key);";
                ins.Parameters.AddWithValue("$id", Ids.NewString());
                ins.Parameters.AddWithValue("$type", op.EntityType);
                ins.Parameters.AddWithValue("$entity", op.EntityId);
                ins.Parameters.AddWithValue("$op", op.Operation);
                ins.Parameters.AddWithValue("$seq", seq);
                ins.Parameters.AddWithValue("$origin", (object?)v.Value.UserId ?? DBNull.Value);
                ins.Parameters.AddWithValue("$payload", (object?)op.PayloadJson ?? DBNull.Value);
                ins.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                ins.Parameters.AddWithValue("$key", (object?)op.IdempotencyKey ?? DBNull.Value);
                ins.ExecuteNonQuery();
                results.Add(new SyncPushResult(op.EntityId, true, (currentRevision ?? 0) + 1, seq, null));
            }
            return Results.Ok(new SyncPushResponse(results));
        });
    }

    private static long? GetRevision(SqliteConnection conn, string entityType, string entityId)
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
        cmd.CommandText = $"SELECT revision FROM {table} WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", entityId);
        var value = cmd.ExecuteScalar();
        if (value is null || value == DBNull.Value) return null;
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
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
}
