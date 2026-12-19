using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using CompanyGuard.Domain;

namespace CompanyGuard.Data;

public sealed class VehicleStore
{
    private readonly SqliteConnection _conn;

    public VehicleStore(SqliteConnection conn) => _conn = conn;

    public static string CreateTableSql => VehicleStore.CreateTableSql;
    public static string IndexUserSql => VehicleStore.IndexUserSql;

    public void EnsureCreated()
    {
        using var c = _conn.CreateCommand();
        c.CommandText = CreateTableSql;
        c.ExecuteNonQuery();
        using var c2 = _conn.CreateCommand();
        c2.CommandText = IndexUserSql;
        c2.ExecuteNonQuery();
    }

    public Vehicle Create(Vehicle vehicle)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            INSERT INTO vehicle (id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc)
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
        command.Parameters.AddWithValue("$created", vehicle.CreatedAtUtc);
        command.Parameters.AddWithValue("$updated", vehicle.UpdatedAtUtc);
        command.ExecuteNonQuery();
        return vehicle;
    }

    public IReadOnlyList<Vehicle> ListForUser(string userId)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc
            FROM vehicle WHERE user_id = $userId AND deleted_at_utc IS NULL ORDER BY created_at_utc DESC;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        var list = new List<Vehicle>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(ReadVehicle(reader));
        return list;
    }

    public Vehicle? Get(string id)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc
            FROM vehicle WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return ReadVehicle(reader);
    }

    public Vehicle? GetForUser(string userId, string id)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc
            FROM vehicle WHERE user_id = $userId AND id = $id;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return ReadVehicle(reader);
    }

    public void SoftDelete(string id)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            UPDATE vehicle SET deleted_at_utc = $deleted, updated_at_utc = $updated WHERE id = $id AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$deleted", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public void Update(Vehicle vehicle)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            UPDATE vehicle SET name = $name,description = $desc,vehicle_type = $type,registration = $reg,insurance_policy = $pol,insurance_expiry_utc = $insExp,technical_inspection_expiry_utc = $techExp,mileage = $mileage,identifier = $ident,responsible_user_id = $resp,status = $status,updated_at_utc = $updated WHERE id = $id;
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

    public IReadOnlyList<Vehicle> ListAll()
    {
        using var command = _conn.CreateCommand();
        command.CommandText = $$"""
            SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc
            FROM vehicle WHERE deleted_at_utc IS NULL ORDER BY created_at_utc DESC;
            """;
        var list = new List<Vehicle>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(ReadVehicle(reader));
        return list;
    }

    public long GetRevision(string id)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = "SELECT revision FROM vehicle WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        var result = command.ExecuteScalar();
        return result is long l ? l : 0L;
    }

    private static Vehicle ReadVehicle(SqliteDataReader r)
    {
        return new Vehicle
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            Name = r.GetString(2),
            Description = r.IsDBNull(3) ? null : r.GetString(3),
            VehicleType = r.GetString(4),
            Registration = r.IsDBNull(5) ? null : r.GetString(5),
            InsurancePolicy = r.IsDBNull(6) ? null : r.GetString(6),
            InsuranceExpiryUtc = r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture),
            TechnicalInspectionExpiryUtc = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            Mileage = r.GetInt64(9),
            Identifier = r.IsDBNull(10) ? null : r.GetString(10),
            ResponsibleUserId = r.IsDBNull(11) ? null : r.GetString(11),
            Status = r.GetString(12),
            CreatedAtUtc = r.GetString(13),
            UpdatedAtUtc = r.GetString(14),
            DeletedAtUtc = r.IsDBNull(15) ? null : DateTimeOffset.Parse(r.GetString(15), CultureInfo.InvariantCulture),
        };
    }
}
