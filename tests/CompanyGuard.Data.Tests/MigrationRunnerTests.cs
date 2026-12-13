using System.Globalization;
using CompanyGuard.Data;
using CompanyGuard.TestSupport;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CompanyGuard.Data.Tests;

public sealed class MigrationRunnerTests
{
    [Fact]
    public void MigratingAnEmptyDatabaseCreatesTheCoreSchema()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("db", "companyguard.db"));
        var runner = new MigrationRunner(factory);

        var result = runner.Migrate(directory.Combine("backups"));

        Assert.Equal(0, result.FromVersion);
        Assert.Equal(MigrationCatalog.LatestVersion, result.ToVersion);
        Assert.Equal(MigrationCatalog.All.Count, result.Applied.Count);
        Assert.Equal(MigrationCatalog.All.Select(migration => migration.ToString()).ToList(), result.Applied);
        Assert.Null(result.BackupPath);

        using var connection = factory.Open();
        Assert.Equal(MigrationCatalog.LatestVersion, ScalarInt(connection, "PRAGMA user_version;"));
        Assert.Equal("wal", Scalar(connection, "PRAGMA journal_mode;") as string);
        Assert.Equal(1, ScalarInt(connection, "PRAGMA foreign_keys;"));
        foreach (var table in new[] { "app_user", "role", "permission", "role_permission", "recovery_code", "app_setting", "audit_event", "auth_event", "backup_record" })
        {
            Assert.True(TableExists(connection, table), $"Table {table} is missing.");
        }
    }

    [Fact]
    public void RunningTheSameMigrationTwiceDoesNothing()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        var runner = new MigrationRunner(factory);

        runner.Migrate(directory.Combine("backups"));
        var second = runner.Migrate(directory.Combine("backups"));

        Assert.Empty(second.Applied);
        Assert.Equal(second.FromVersion, second.ToVersion);
        Assert.Null(second.BackupPath);
        Assert.Equal(MigrationCatalog.LatestVersion, runner.ReadSchemaVersion());
    }

    [Fact]
    public void ANewMigrationTakesABackupFirst()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        var backups = directory.Combine("backups");

        var first = new Migration(1, "first", "CREATE TABLE one (id INTEGER PRIMARY KEY) STRICT; CREATE TABLE schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, applied_at_utc TEXT NOT NULL, checksum TEXT NOT NULL) STRICT;");
        var second = new Migration(2, "second", "CREATE TABLE two (id INTEGER PRIMARY KEY) STRICT;");

        new MigrationRunner(factory, [first]).Migrate(backups);
        var result = new MigrationRunner(factory, [first, second]).Migrate(backups);

        Assert.Equal(2, result.ToVersion);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(2, new MigrationRunner(factory, [first, second]).ReadSchemaVersion());
        Assert.True(File.Exists(result.BackupPath));
    }

    [Fact]
    public void ANonEmptyDatabaseCannotBeOpenedByAnOlderBuild()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        new MigrationRunner(factory).Migrate(directory.Combine("backups"));

        using (var connection = factory.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version = 999;";
            command.ExecuteNonQuery();
        }

        var exception = Assert.Throws<SchemaNewerThanApplicationException>(() => new MigrationRunner(factory).Migrate(directory.Combine("backups")));
        Assert.Equal(999, exception.DatabaseVersion);
        Assert.Equal(MigrationCatalog.LatestVersion, exception.SupportedVersion);
    }

    [Fact]
    public void AFailedMigrationIsRolledBack()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));

        var first = new Migration(1, "first", "CREATE TABLE one (id INTEGER PRIMARY KEY) STRICT; CREATE TABLE schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, applied_at_utc TEXT NOT NULL, checksum TEXT NOT NULL) STRICT;");
        var broken = new Migration(2, "broken", "CREATE TABLE two (id INTEGER PRIMARY KEY) STRICT; CREATE TABLE three (id INTEGER NOT NULL CHECK (id > 10)) STRICT; INSERT INTO three (id) VALUES (1);");

        var runner = new MigrationRunner(factory, [first]).Migrate(directory.Combine("backups"));
        Assert.Equal(1, runner.ToVersion);

        var exception = Assert.Throws<MigrationFailedException>(() => new MigrationRunner(factory, [first, broken]).Migrate(directory.Combine("backups")));
        Assert.Equal(2, exception.Version);

        using var connection = factory.Open();
        Assert.Equal(1, ScalarInt(connection, "PRAGMA user_version;"));
        Assert.False(TableExists(connection, "two"), "The rolled-back migration must not leave a table behind.");
    }

    [Fact]
    public void TheCatalogSeederIsIdempotent()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        new MigrationRunner(factory).Migrate(directory.Combine("backups"));

        var first = CatalogSeeder.Apply(factory);
        var second = CatalogSeeder.Apply(factory);

        Assert.Equal(first, second);
        Assert.Equal(CompanyGuard.Domain.Permissions.All.Count, first);

        using var connection = factory.Open();
        Assert.Equal(
            CompanyGuard.Domain.Permissions.All.Count,
            ScalarInt(connection, "SELECT COUNT(*) FROM role_permission WHERE role_id = 'role-administrator';"));
        Assert.Equal(4, ScalarInt(connection, "SELECT COUNT(*) FROM role;"));
    }

    [Fact]
    public void ForeignKeysAreEnforced()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        new MigrationRunner(factory).Migrate(directory.Combine("backups"));

        using var connection = factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO app_user (id, user_name, display_name, password_hash, role_id, created_at_utc, updated_at_utc)
            VALUES ('u1', 'marie', 'Marie', 'hash', 'no-such-role', '2026-12-12T00:00:00Z', '2026-12-12T00:00:00Z');
            """;

        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void TheAuditLogRefusesUpdatesAndDeletes()
    {
        using var directory = new TempDirectory();
        var factory = new SqliteConnectionFactory(directory.Combine("companyguard.db"));
        new MigrationRunner(factory).Migrate(directory.Combine("backups"));

        using var connection = factory.Open();
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText =
                """
                INSERT INTO audit_event (id, occurred_at_utc, action, outcome)
                VALUES ('a1', '2026-12-12T00:00:00Z', 'backup.run', 'success');
                """;
            insert.ExecuteNonQuery();
        }

        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE audit_event SET outcome = 'failure' WHERE id = 'a1';";
        Assert.Throws<SqliteException>(() => update.ExecuteNonQuery());

        using var delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM audit_event WHERE id = 'a1';";
        Assert.Throws<SqliteException>(() => delete.ExecuteNonQuery());
    }

    private static int ScalarInt(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static bool TableExists(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return command.ExecuteScalar() is not null;
    }
}
