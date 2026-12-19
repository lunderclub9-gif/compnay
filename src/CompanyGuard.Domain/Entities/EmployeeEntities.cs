using System.Globalization;

namespace CompanyGuard.Domain;

public sealed class Employee
{
    public string Id { get; init; } = null!;
    public string UserId { get; init; } = null!;
    public string FirstName { get; init; } = null!;
    public string LastName { get; init; } = null!;
    public string Email { get; init; } = null!;
    public string? JobTitle { get; init; }
    public string? Department { get; init; }
    public bool IsActive { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public long Revision { get; init; }
    public string? DeletedAtUtc { get; init; }
}

public static class EmployeeMapper
{
    public static Employee FromReader(Global::Microsoft.Data.Sqlite.SqliteDataReader r)
    {
        return new Employee
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            FirstName = r.GetString(2),
            LastName = r.GetString(3),
            Email = r.GetString(4),
            JobTitle = r.IsDBNull(5) ? null : r.GetString(5),
            Department = r.IsDBNull(6) ? null : r.GetString(6),
            IsActive = r.GetInt32(7) == 1,
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(10),
            DeletedAtUtc = r.IsDBNull(11) ? null : r.GetString(11),
        };
    }
}
