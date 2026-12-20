using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Service.Records;

public sealed partial class RecordStore
{
    // ---------- employees ----------
    public Employee CreateEmployee(Employee e)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO employee (id,user_id,first_name,last_name,email,job_title,department,is_active,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$first,$last,$email,$job,$dept,$active,$created,$updated,$deleted,1,$origin,0);""";
        BindEmployee(cmd, e);
        cmd.ExecuteNonQuery();
        return e;
    }

    public Employee? GetEmployee(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,first_name,last_name,email,job_title,department,is_active,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM employee WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadEmployee(r) : null;
    }

    public IReadOnlyList<Employee> ListEmployees(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,first_name,last_name,email,job_title,department,is_active,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM employee WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY last_name,first_name;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Employee>();
        while (r.Read()) list.Add(ReadEmployee(r));
        return list;
    }

    public Employee UpdateEmployee(Employee e)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE employee SET first_name=$first,last_name=$last,email=$email,job_title=$job,department=$dept,is_active=$active,updated_at_utc=$updated,deleted_at_utc=$deleted,revision=revision+1 WHERE id=$id;""";
        BindEmployee(cmd, e);
        cmd.ExecuteNonQuery();
        return e;
    }

    public void DeleteEmployee(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE employee SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- vehicles ----------
    public Vehicle CreateVehicle(Vehicle v)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO vehicle (id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$name,$desc,$type,$reg,$ins,$insexp,$tech,$mile,$ident,$resp,$status,$created,$updated,$deleted,1,$origin,0);""";
        BindVehicle(cmd, v);
        cmd.ExecuteNonQuery();
        return v;
    }

    public Vehicle? GetVehicle(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM vehicle WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadVehicle(r) : null;
    }

    public IReadOnlyList<Vehicle> ListVehicles(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,description,vehicle_type,registration,insurance_policy,insurance_expiry_utc,technical_inspection_expiry_utc,mileage,identifier,responsible_user_id,status,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM vehicle WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY name;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Vehicle>();
        while (r.Read()) list.Add(ReadVehicle(r));
        return list;
    }

    public Vehicle UpdateVehicle(Vehicle v)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE vehicle SET name=$name,description=$desc,vehicle_type=$type,registration=$reg,insurance_policy=$ins,insurance_expiry_utc=$insexp,technical_inspection_expiry_utc=$tech,mileage=$mile,identifier=$ident,responsible_user_id=$resp,status=$status,updated_at_utc=$updated,deleted_at_utc=$deleted,revision=revision+1 WHERE id=$id;""";
        BindVehicle(cmd, v);
        cmd.ExecuteNonQuery();
        return v;
    }

    public void DeleteVehicle(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE vehicle SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    private static void BindEmployee(SqliteCommand cmd, Employee e)
    {
        cmd.Parameters.AddWithValue("$id", e.Id);
        cmd.Parameters.AddWithValue("$user", e.UserId);
        cmd.Parameters.AddWithValue("$first", e.FirstName);
        cmd.Parameters.AddWithValue("$last", e.LastName);
        cmd.Parameters.AddWithValue("$email", e.Email);
        cmd.Parameters.AddWithValue("$job", (object?)e.JobTitle ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$dept", (object?)e.Department ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$active", e.IsActive ? 1 : 0);
        cmd.Parameters.AddWithValue("$created", e.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", e.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", (object?)e.DeletedAtUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)e.OriginDeviceId ?? DBNull.Value);
    }

    private static Employee ReadEmployee(SqliteDataReader r)
    {
        return new Employee
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            CreatedByUserId = r.GetString(1),
            FirstName = r.GetString(2),
            LastName = r.GetString(3),
            Email = r.GetString(4),
            JobTitle = r.IsDBNull(5) ? null : r.GetString(5),
            Department = r.IsDBNull(6) ? null : r.GetString(6),
            IsActive = r.GetInt32(7) == 1,
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(10) ? null : DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(11),
            OriginDeviceId = r.IsDBNull(12) ? null : r.GetString(12),
            ChangeSeq = r.GetInt64(13),
        };
    }

    private static void BindVehicle(SqliteCommand cmd, Vehicle v)
    {
        cmd.Parameters.AddWithValue("$id", v.Id);
        cmd.Parameters.AddWithValue("$user", v.UserId);
        cmd.Parameters.AddWithValue("$name", v.Name);
        cmd.Parameters.AddWithValue("$desc", (object?)v.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$type", v.VehicleType);
        cmd.Parameters.AddWithValue("$reg", (object?)v.Registration ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ins", (object?)v.InsurancePolicy ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$insexp", (object?)v.InsuranceExpiryUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tech", (object?)v.TechnicalInspectionExpiryUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$mile", v.Mileage);
        cmd.Parameters.AddWithValue("$ident", (object?)v.Identifier ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$resp", (object?)v.ResponsibleUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$status", v.Status);
        cmd.Parameters.AddWithValue("$created", v.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", v.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", (object?)v.DeletedAtUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)v.OriginDeviceId ?? DBNull.Value);
    }

    // ---------- vehicle maintenance ----------
    public MaintenanceRecord AddVehicleMaintenance(MaintenanceRecord m)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO vehicle_maintenance (id,vehicle_id,performed_at_utc,description,performed_by_user_id,next_due_utc,created_at_utc) VALUES ($id,$vehicle,$perf,$desc,$by,$next,$created);""";
        cmd.Parameters.AddWithValue("$id", m.Id);
        cmd.Parameters.AddWithValue("$vehicle", m.AssetId);
        cmd.Parameters.AddWithValue("$perf", m.PerformedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$desc", m.Description);
        cmd.Parameters.AddWithValue("$by", (object?)m.PerformedByUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$next", m.NextDueUtc.HasValue ? m.NextDueUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$created", m.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
        return m;
    }

    public IReadOnlyList<MaintenanceRecord> ListVehicleMaintenance(string vehicleId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,vehicle_id,performed_at_utc,description,performed_by_user_id,next_due_utc,created_at_utc FROM vehicle_maintenance WHERE vehicle_id=$vehicle ORDER BY performed_at_utc DESC;";
        cmd.Parameters.AddWithValue("$vehicle", vehicleId);
        using var r = cmd.ExecuteReader();
        var list = new List<MaintenanceRecord>();
        while (r.Read())
        {
            list.Add(new MaintenanceRecord
            {
                Id = r.GetString(0),
                AssetId = r.GetString(1),
                PerformedAtUtc = DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture),
                Description = r.GetString(3),
                PerformedByUserId = r.IsDBNull(4) ? null : r.GetString(4),
                NextDueUtc = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
                CreatedAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            });
        }
        return list;
    }

    private static Vehicle ReadVehicle(SqliteDataReader r)
    {
        return new Vehicle
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            CreatedByUserId = r.GetString(1),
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
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(13), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(14), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(15) ? null : DateTimeOffset.Parse(r.GetString(15), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(16),
            OriginDeviceId = r.IsDBNull(17) ? null : r.GetString(17),
            ChangeSeq = r.GetInt64(18),
        };
    }
}
