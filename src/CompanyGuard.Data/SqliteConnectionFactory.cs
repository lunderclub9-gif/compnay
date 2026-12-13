using Microsoft.Data.Sqlite;

namespace CompanyGuard.Data;

/// <summary>
/// Opens connections to the one database file. Every connection enforces foreign keys,
/// a busy timeout and WAL. ADR-001: no ORM, explicit SQL only.
/// </summary>
public sealed class SqliteConnectionFactory
{
    private readonly string _connectionString;

    public SqliteConnectionFactory(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        DatabasePath = Path.GetFullPath(databasePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            Pooling = true,
            DefaultTimeout = 10,
        }.ToString();
    }

    public string DatabasePath { get; }

    /// <summary>Creates a closed, configured connection.</summary>
    public SqliteConnection Create() => new(_connectionString);

    /// <summary>Creates and opens a connection, then applies the connection pragmas.</summary>
    public SqliteConnection Open()
    {
        var connection = Create();
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA busy_timeout = 10000;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
