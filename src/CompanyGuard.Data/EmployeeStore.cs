using System.Globalization;
using CompanyGuard.Domain;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Data;

public sealed class EmployeeStore
{
    private readonly SqliteConnectionFactory _factory;

    public EmployeeStore(SqliteConnectionFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    public Employee Create(Employee employee)
    {
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO employee (id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc)
            VALUES ($id, $user, $first, $last, $email, $job, $dept, 1, $now, $now, 1, NULL);
            """;
        command.Parameters.AddWithValue("$id", employee.Id);
        command.Parameters.AddWithValue("$user", employee.UserId);
        command.Parameters.AddWithValue("$first", employee.FirstName);
        command.Parameters.AddWithValue("$last", employee.LastName);
        command.Parameters.AddWithValue("$email", employee.Email);
        command.Parameters.AddWithValue("$job", (object?)employee.JobTitle ?? DBNull.Value);
        command.Parameters.AddWithValue("$dept", (object?)employee.Department ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
        return employee with { CreatedAtUtc = DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), UpdatedAtUtc = DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), Revision = 1 };
    }

    public Employee? Get(string id)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc
            FROM employee WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? EmployeeMapper.FromReader(reader) : null;
    }

    public Employee? GetByUserId(string userId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc
            FROM employee WHERE user_id = $user AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$user", userId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? EmployeeMapper.FromReader(reader) : null;
    }

    public IReadOnlyList<Employee> ListActive(string userId = null)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc
            FROM employee
            WHERE deleted_at_utc IS NULL AND is_active = 1
            ORDER BY last_name, first_name;
            """;
        if (userId is not null)
        {
            command.CommandText = """
                SELECT id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc
                FROM employee
                WHERE user_id = $user AND deleted_at_utc IS NULL AND is_active = 1
                ORDER BY last_name, first_name;
                """;
            command.Parameters.AddWithValue("$user", userId);
        }
        using var reader = command.ExecuteReader();
        var list = new List<Employee>();
        while (reader.Read()) list.Add(EmployeeMapper.FromReader(reader));
        return list;
    }

    public IReadOnlyList<Employee> Search(string term)
    {
        var lowered = term.Trim().ToLowerInvariant();
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, first_name, last_name, email, job_title, department, is_active, created_at_utc, updated_at_utc, revision, deleted_at_utc
            FROM employee
            WHERE deleted_at_utc IS NULL AND is_active = 1
              AND (
                  lower(first_name) LIKE $term
                  OR lower(last_name) LIKE $term
                  OR lower(email) LIKE $term
                  OR lower(job_title) LIKE $term
                  OR lower(department) LIKE $term
              )
            ORDER BY last_name, first_name;
            """;
        command.Parameters.AddWithValue("$term", $"%{lowered}%");
        using var reader = command.ExecuteReader();
        var list = new List<Employee>();
        while (reader.Read()) list.Add(EmployeeMapper.FromReader(reader));
        return list;
    }

    public Employee Update(Employee employee)
    {
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE employee
            SET first_name = $first, last_name = $last, email = $email,
                job_title = $job, department = $dept, is_active = $active,
                updated_at_utc = $now, revision = revision + 1
            WHERE id = $id AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$id", employee.Id);
        command.Parameters.AddWithValue("$first", employee.FirstName);
        command.Parameters.AddWithValue("$last", employee.LastName);
        command.Parameters.AddWithValue("$email", employee.Email);
        command.Parameters.AddWithValue("$job", (object?)employee.JobTitle ?? DBNull.Value);
        command.Parameters.AddWithValue("$dept", (object?)employee.Department ?? DBNull.Value);
        command.Parameters.AddWithValue("$active", employee.IsActive ? 1 : 0);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
        return employee with { UpdatedAtUtc = DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), Revision = employee.Revision + 1 };
    }

    public Employee Deactivate(Employee employee)
    {
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE employee
            SET is_active = 0, updated_at_utc = $now, revision = revision + 1
            WHERE id = $id AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$id", employee.Id);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
        return employee with { IsActive = false, UpdatedAtUtc = DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), Revision = employee.Revision + 1 };
    }

    public Employee Reactivate(Employee employee)
    {
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE employee
            SET is_active = 1, updated_at_utc = $now, revision = revision + 1
            WHERE id = $id AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$id", employee.Id);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
        return employee with { IsActive = true, UpdatedAtUtc = DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), Revision = employee.Revision + 1 };
    }

    public void SoftDelete(string id)
    {
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE employee
            SET deleted_at_utc = $now, updated_at_utc = $now, is_active = 0, revision = revision + 1
            WHERE id = $id AND deleted_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
    }

    public bool ExistsByUserId(string userId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM employee WHERE user_id = $user AND deleted_at_utc IS NULL LIMIT 1;";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteScalar() is not null;
    }
}
