namespace CompanyGuard.Contracts;

public sealed record EmployeeDto(
    string Id,
    string UserId,
    string FirstName,
    string LastName,
    string Email,
    string? JobTitle,
    string? Department,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    long Revision);

public sealed record EmployeeCreateRequest(
    string UserId,
    string FirstName,
    string LastName,
    string Email,
    string? JobTitle,
    string? Department);

public sealed record EmployeeUpdateRequest(
    string FirstName,
    string LastName,
    string Email,
    string? JobTitle,
    string? Department,
    bool IsActive);

public static class EmployeeRoutes
{
    public const string Prefix = "/api/v1/employees";
    public static string List() => Prefix;
    public static string Create() => Prefix;
    public static string Get(string id) => Prefix + "/" + id;
    public static string Update(string id) => Prefix + "/" + id;
    public static string Deactivate(string id) => Prefix + "/" + id + "/deactivate";
    public static string Reactivate(string id) => Prefix + "/" + id + "/reactivate";
    public static string Delete(string id) => Prefix + "/" + id;
    public static string Search() => Prefix + "/search";
}
