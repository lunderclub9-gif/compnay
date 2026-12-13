using Microsoft.Data.Sqlite;

namespace CompanyGuard.Data;

/// <summary>Outcome of one <see cref="MigrationRunner.Migrate"/> call.</summary>
public sealed record MigrationResult(
    int FromVersion,
    int ToVersion,
    IReadOnlyList<string> Applied,
    string? BackupPath);

/// <summary>
/// Applies forward-only SQL migrations in order, one transaction each, with an automatic
/// pre-migration backup and <c>PRAGMA user_version</c> as the schema version (V1.2 §7).
/// </summary>
public sealed class MigrationRunner
{
    private readonly IReadOnlyList<Migration> _migrations;
    private readonly SqliteConnectionFactory _factory;

    public MigrationRunner(SqliteConnectionFactory factory, IEnumerable<Migration>? migrations = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
        _migrations = (migrations ?? MigrationCatalog.All).OrderBy(migration => migration.Version).ToList();
    }

    public int LatestVersion => _migrations.Count == 0 ? 0 : _migrations[^1].Version;

    /// <summary>Reads <c>PRAGMA user_version</c> without changing the database.</summary>
    public int ReadSchemaVersion()
    {
        using var connection = _factory.Open();
        return ReadUserVersion(connection);
    }

    /// <summary>
    /// Brings the database to the newest migration. Refuses to touch a database written by a
    /// newer build. A no-op when the database is already current.
    /// </summary>
    /// <param name="backupDirectory">Where the pre-migration copy is written. Defaults to <c>backups</c> next to the database.</param>
    public MigrationResult Migrate(string? backupDirectory = null)
    {
        var directory = Path.GetDirectoryName(_factory.DatabasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var connection = _factory.Open();
        ConfigureDatabase(connection);

        var fromVersion = ReadUserVersion(connection);
        if (fromVersion > LatestVersion)
        {
            throw new SchemaNewerThanApplicationException(fromVersion, LatestVersion);
        }

        VerifyAppliedChecksums(connection, fromVersion);

        var pending = _migrations.Where(migration => migration.Version > fromVersion).ToList();
        if (pending.Count == 0)
        {
            return new MigrationResult(fromVersion, fromVersion, [], null);
        }

        var backupPath = fromVersion > 0
            ? CreateBackup(connection, backupDirectory, fromVersion)
            : null;

        var applied = new List<string>(pending.Count);
        foreach (var migration in pending)
        {
            Apply(connection, migration);
            applied.Add(migration.ToString());
        }

        var toVersion = ReadUserVersion(connection);
        return new MigrationResult(fromVersion, toVersion, applied, backupPath);
    }

    private static void ConfigureDatabase(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        // WAL keeps readers off the writer's back. Foreign keys are checked on every connection.
        command.CommandText =
            """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            PRAGMA foreign_keys = ON;
            """;
        command.ExecuteNonQuery();
    }

    private static int ReadUserVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private void VerifyAppliedChecksums(SqliteConnection connection, int currentVersion)
    {
        if (currentVersion == 0 || !TableExists(connection, "schema_migrations"))
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT version, checksum FROM schema_migrations ORDER BY version;";
        using var reader = command.ExecuteReader();
        var recorded = new Dictionary<int, string>();
        while (reader.Read())
        {
            recorded[reader.GetInt32(0)] = reader.GetString(1);
        }

        reader.Close();

        foreach (var (version, checksum) in recorded)
        {
            var migration = _migrations.FirstOrDefault(candidate => candidate.Version == version);
            if (migration is not null && !string.Equals(migration.Checksum, checksum, StringComparison.Ordinal))
            {
                throw new MigrationChecksumMismatchException(version, checksum, migration.Checksum);
            }
        }
    }

    private static bool TableExists(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return command.ExecuteScalar() is not null;
    }

    private static string CreateBackup(SqliteConnection connection, string? backupDirectory, int fromVersion)
    {
        var directory = backupDirectory
            ?? Path.Combine(Path.GetDirectoryName(connection.DataSource) ?? ".", "backups");
        Directory.CreateDirectory(directory);

        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssZ", System.Globalization.CultureInfo.InvariantCulture);
        var target = Path.Combine(directory, $"companyguard-pre-migration-v{fromVersion}-{stamp}.db");

        using var command = connection.CreateCommand();
        // VACUUM INTO writes a consistent copy without stopping the writer.
        command.CommandText = "VACUUM INTO $target;";
        command.Parameters.AddWithValue("$target", target);
        command.ExecuteNonQuery();
        return target;
    }

    private static void Apply(SqliteConnection connection, Migration migration)
    {
        using var transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable, deferred: false);
        try
        {
            using (var script = connection.CreateCommand())
            {
                script.Transaction = transaction;
                script.CommandText = migration.Sql;
                script.ExecuteNonQuery();
            }

            using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText =
                    """
                    INSERT INTO schema_migrations (version, name, applied_at_utc, checksum)
                    VALUES ($version, $name, $applied, $checksum);
                    """;
                record.Parameters.AddWithValue("$version", migration.Version);
                record.Parameters.AddWithValue("$name", migration.Name);
                record.Parameters.AddWithValue("$applied", DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
                record.Parameters.AddWithValue("$checksum", migration.Checksum);
                record.ExecuteNonQuery();
            }

            // PRAGMA does not accept parameters. The value comes from the embedded migration, never from input.
            using (var version = connection.CreateCommand())
            {
                version.Transaction = transaction;
                version.CommandText = $"PRAGMA user_version = {migration.Version};";
                version.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        catch (Exception exception) when (exception is not MigrationFailedException)
        {
            transaction.Rollback();
            throw new MigrationFailedException(migration.Version, migration.Name, exception);
        }
    }
}
