using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Domain;

public sealed class Vehicle
{
    public string Id { get; init; } = Ids.NewString();
    public string UserId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string VehicleType { get; init; } = string.Empty;
    public string? Registration { get; init; }
    public string? InsurancePolicy { get; init; }
    public DateTimeOffset? InsuranceExpiryUtc { get; init; }
    public DateTimeOffset? TechnicalInspectionExpiryUtc { get; init; }
    public long Mileage { get; init; }
    public string? Identifier { get; init; }
    public string? ResponsibleUserId { get; init; }
    public string Status { get; init; } = VehicleStatus.Active.ToString();
    public string CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    public string UpdatedAtUtc { get; init; } = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public void Touch() => UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
}

public static class VehicleStatus
{
    public const string Active = "active";
    public const string Inactive = "inactive";
    public const string Deleted = "deleted";
}

public static class VehicleMapper
{
    public static Vehicle FromReader(SqliteDataReader r, int idxUserId, int idxName, int idxDesc, int idxType, int idxReg, int idxPol, int idxInsExp, int idxTechExp, int idxMileage, int idxIdent, int idxResp, int idxStatus, int idxCreated, int idxUpdated, int idxDeleted)
    {
        return new Vehicle
        {
            Id = r.GetString(0),
            UserId = r.GetString(idxUserId),
            Name = r.GetString(idxName),
            Description = r.IsDBNull(idxDesc) ? null : r.GetString(idxDesc),
            VehicleType = r.GetString(idxType),
            Registration = r.IsDBNull(idxReg) ? null : r.GetString(idxReg),
            InsurancePolicy = r.IsDBNull(idxPol) ? null : r.GetString(idxPol),
            InsuranceExpiryUtc = r.IsDBNull(idxInsExp) ? null : DateTimeOffset.Parse(r.GetString(idxInsExp), CultureInfo.InvariantCulture),
            TechnicalInspectionExpiryUtc = r.IsDBNull(idxTechExp) ? null : DateTimeOffset.Parse(r.GetString(idxTechExp), CultureInfo.InvariantCulture),
            Mileage = r.GetInt64(idxMileage),
            Identifier = r.IsDBNull(idxIdent) ? null : r.GetString(idxIdent),
            ResponsibleUserId = r.IsDBNull(idxResp) ? null : r.GetString(idxResp),
            Status = r.GetString(idxStatus),
            CreatedAtUtc = r.GetString(idxCreated),
            UpdatedAtUtc = r.GetString(idxUpdated),
            DeletedAtUtc = r.IsDBNull(idxDeleted) ? null : DateTimeOffset.Parse(r.GetString(idxDeleted), CultureInfo.InvariantCulture),
        };
    }
}

public static class VehicleStore
{
    private const string Table = "vehicle";
    private const string IdCol = "id";
    private const string UserIdCol = "user_id";
    private const string NameCol = "name";
    private const string DescCol = "description";
    private const string TypeCol = "vehicle_type";
    private const string RegCol = "registration";
    private const string PolCol = "insurance_policy";
    private const string InsExpCol = "insurance_expiry_utc";
    private const string TechExpCol = "technical_inspection_expiry_utc";
    private const string MileCol = "mileage";
    private const string IdentCol = "identifier";
    private const string RespCol = "responsible_user_id";
    private const string StatusCol = "status";
    private const string CreatedCol = "created_at_utc";
    private const string UpdatedCol = "updated_at_utc";
    private const string DeletedCol = "deleted_at_utc";
    private const string RevCol = "revision";

    public static string CreateTableSql => $$"""
        CREATE TABLE IF NOT EXISTS {{Table}} (
            {{IdCol}} TEXT PRIMARY KEY,
            {{UserIdCol}} TEXT NOT NULL,
            {{NameCol}} TEXT NOT NULL,
            {{DescCol}} TEXT,
            {{TypeCol}} TEXT NOT NULL,
            {{RegCol}} TEXT,
            {{PolCol}} TEXT,
            {{InsExpCol}} TEXT,
            {{TechExpCol}} TEXT,
            {{MileCol}} INTEGER NOT NULL DEFAULT 0,
            {{IdentCol}} TEXT,
            {{RespCol}} TEXT,
            {{StatusCol}} TEXT NOT NULL DEFAULT 'active',
            {{CreatedCol}} TEXT NOT NULL,
            {{UpdatedCol}} TEXT NOT NULL,
            {{DeletedCol}} TEXT,
            {{RevCol}} INTEGER NOT NULL DEFAULT 1
        );
        """;

    public static string IndexUserSql => $$"""
        CREATE INDEX IF NOT EXISTS idx_vehicle_user_id ON {{Table}}({{UserIdCol}});
        """;

    public static Vehicle Insert(CompanyGuardDbContext ctx, Vehicle vehicle)
    {
        using var command = ctx.CreateCommand();
        command.CommandText = $$"""
            INSERT INTO {{Table}} ({{IdCol}},{{UserIdCol}},{{NameCol}},{{DescCol}},{{TypeCol}},{{RegCol}},{{PolCol}},{{InsExpCol}},{{TechExpCol}},{{MileCol}},{{IdentCol}},{{RespCol}},{{StatusCol}},{{CreatedCol}},{{UpdatedCol}})
            VALUES ($id,$userId,$name,$desc,$type,$reg,$pol,$insExp,$techExp,$mileage,$ident,$resp,$status,$created,$updated);
            """;
        command.Parameters.AddWithValue("$id", vehicle.Id);
        command.Parameters.AddWithValue("$userId", vehicle.UserId);
        command.Parameters.AddWithValue("$name", vehicle.Name.Trim());
        command.Parameters.AddWithValue("$desc", (object?)vehicle.Description?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$type", vehicle.VehicleType.Trim());
        command.Parameters.AddWithValue("$reg", (object?)vehicle.Registration?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$pol", (object?)vehicle.InsurancePolicy?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$insExp", vehicle.InsuranceExpiryUtc.HasValue ? vehicle.InsuranceExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$techExp", vehicle.TechnicalInspectionExpiryUtc.HasValue ? vehicle.TechnicalInspectionExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$mileage", vehicle.Mileage);
        command.Parameters.AddWithValue("$ident", (object?)vehicle.Identifier?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$resp", (object?)vehicle.ResponsibleUserId?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", vehicle.Status);
        command.Parameters.AddWithValue("$created", vehicle.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", vehicle.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
        return vehicle;
    }

    public static IReadOnlyList<Vehicle> ListForUser(SqliteConnection connection, string userId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            SELECT {{IdCol}},{{UserIdCol}},{{NameCol}},{{DescCol}},{{TypeCol}},{{RegCol}},{{PolCol}},{{InsExpCol}},{{TechExpCol}},{{MileCol}},{{IdentCol}},{{RespCol}},{{StatusCol}},{{CreatedCol}},{{UpdatedCol}},{{DeletedCol}}
            FROM {{Table}}
            WHERE {{UserIdCol}} = $userId AND {{DeletedCol}} IS NULL
            ORDER BY {{CreatedCol}} DESC;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        var list = new List<Vehicle>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(VehicleMapper.FromReader(reader, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15));
        return list;
    }

    public static Vehicle? Get(SqliteConnection connection, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            SELECT {{IdCol}},{{UserIdCol}},{{NameCol}},{{DescCol}},{{TypeCol}},{{RegCol}},{{PolCol}},{{InsExpCol}},{{TechExpCol}},{{MileCol}},{{IdentCol}},{{RespCol}},{{StatusCol}},{{CreatedCol}},{{UpdatedCol}},{{DeletedCol}}
            FROM {{Table}} WHERE {{IdCol}} = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return VehicleMapper.FromReader(reader, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);
    }

    public static Vehicle? GetForUser(SqliteConnection connection, string userId, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            SELECT {{IdCol}},{{UserIdCol}},{{NameCol}},{{DescCol}},{{TypeCol}},{{RegCol}},{{PolCol}},{{InsExpCol}},{{TechExpCol}},{{MileCol}},{{IdentCol}},{{RespCol}},{{StatusCol}},{{CreatedCol}},{{UpdatedCol}},{{DeletedCol}}
            FROM {{Table}} WHERE {{UserIdCol}} = $userId AND {{IdCol}} = $id;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return VehicleMapper.FromReader(reader, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);
    }

    public static void SoftDelete(SqliteConnection connection, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            UPDATE {{Table}} SET {{DeletedCol}} = $deleted, {{UpdatedAtUtc}} = $updated WHERE {{IdCol}} = $id AND {{DeletedCol}} IS NULL;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$deleted", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public static void Update(SqliteConnection connection, Vehicle vehicle)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            UPDATE {{Table}} SET {{NameCol}} = $name,{{DescCol}} = $desc,{{TypeCol}} = $type,{{RegCol}} = $reg,{{PolCol}} = $pol,{{InsExpCol}} = $insExp,{{TechExpCol}} = $techExp,{{MileCol}} = $mileage,{{IdentCol}} = $ident,{{RespCol}} = $resp,{{StatusCol}} = $status,{{UpdatedAtUtc}} = $updated WHERE {{IdCol}} = $id;
            """;
        command.Parameters.AddWithValue("$id", vehicle.Id);
        command.Parameters.AddWithValue("$name", vehicle.Name.Trim());
        command.Parameters.AddWithValue("$desc", (object?)vehicle.Description?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$type", vehicle.VehicleType.Trim());
        command.Parameters.AddWithValue("$reg", (object?)vehicle.Registration?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$pol", (object?)vehicle.InsurancePolicy?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$insExp", vehicle.InsuranceExpiryUtc.HasValue ? vehicle.InsuranceExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$techExp", vehicle.TechnicalInspectionExpiryUtc.HasValue ? vehicle.TechnicalInspectionExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$mileage", vehicle.Mileage);
        command.Parameters.AddWithValue("$ident", (object?)vehicle.Identifier?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$resp", (object?)vehicle.ResponsibleUserId?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", vehicle.Status);
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public static void UpdateSoft(SqliteConnection connection, Vehicle vehicle)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            UPDATE {{Table}} SET {{NameCol}} = $name,{{DescCol}} = $desc,{{TypeCol}} = $type,{{RegCol}} = $reg,{{PolCol}} = $pol,{{InsExpCol}} = $insExp,{{TechExpCol}} = $techExp,{{MileCol}} = $mileage,{{IdentCol}} = $ident,{{RespCol}} = $resp,{{StatusCol}} = $status,{{UpdatedAtUtc}} = $updated WHERE {{IdCol}} = $id;
            """;
        command.Parameters.AddWithValue("$id", vehicle.Id);
        command.Parameters.AddWithValue("$name", vehicle.Name.Trim());
        command.Parameters.AddWithValue("$desc", (object?)vehicle.Description?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$type", vehicle.VehicleType.Trim());
        command.Parameters.AddWithValue("$reg", (object?)vehicle.Registration?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$pol", (object?)vehicle.InsurancePolicy?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$insExp", vehicle.InsuranceExpiryUtc.HasValue ? vehicle.InsuranceExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$techExp", vehicle.TechnicalInspectionExpiryUtc.HasValue ? vehicle.TechnicalInspectionExpiryUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        command.Parameters.AddWithValue("$mileage", vehicle.Mileage);
        command.Parameters.AddWithValue("$ident", (object?)vehicle.Identifier?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$resp", (object?)vehicle.ResponsibleUserId?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", vehicle.Status);
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public static IEnumerable<Vehicle> ListAll(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $$"""
            SELECT {{IdCol}},{{UserIdCol}},{{NameCol}},{{DescCol}},{{TypeCol}},{{RegCol}},{{PolCol}},{{InsExpCol}},{{TechExpCol}},{{MileCol}},{{IdentCol}},{{RespCol}},{{StatusCol}},{{CreatedCol}},{{UpdatedCol}},{{DeletedCol}}
            FROM {{Table}} WHERE {{DeletedCol}} IS NULL ORDER BY {{CreatedCol}} DESC;
            """;
        using var reader = command.ExecuteReader();
        var list = new List<Vehicle>();
        while (reader.Read())
            list.Add(VehicleMapper.FromReader(reader, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15));
        return list;
    }
}
