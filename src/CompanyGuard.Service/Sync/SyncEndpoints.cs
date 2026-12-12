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
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COALESCE(MAX(change_seq),0)+1 FROM change_log;";
                var seq = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO change_log (id, entity_type, entity_id, operation, change_seq, origin_device_id, payload_json, created_at_utc) VALUES ($id,$type,$entity,$op,$seq,$origin,$payload,$created);";
                ins.Parameters.AddWithValue("$id", Ids.NewString());
                ins.Parameters.AddWithValue("$type", op.EntityType);
                ins.Parameters.AddWithValue("$entity", op.EntityId);
                ins.Parameters.AddWithValue("$op", op.Operation);
                ins.Parameters.AddWithValue("$seq", seq);
                ins.Parameters.AddWithValue("$origin", (object?)v.Value.UserId ?? DBNull.Value);
                ins.Parameters.AddWithValue("$payload", (object?)op.PayloadJson ?? DBNull.Value);
                ins.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                ins.ExecuteNonQuery();
                results.Add(new SyncPushResult(op.EntityId, true, null, seq, null));
            }
            return Results.Ok(new SyncPushResponse(results));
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
}