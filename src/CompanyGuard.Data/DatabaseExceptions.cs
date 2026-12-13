namespace CompanyGuard.Data;

/// <summary>The database schema is newer than this build. Startup must stop (V1.2 §7, T30).</summary>
public sealed class SchemaNewerThanApplicationException(int databaseVersion, int supportedVersion)
    : Exception($"The database schema version {databaseVersion} is newer than the supported version {supportedVersion}. Install the newer application version.")
{
    public int DatabaseVersion { get; } = databaseVersion;
    public int SupportedVersion { get; } = supportedVersion;
}

/// <summary>A migration failed. The transaction was rolled back and the backup is kept.</summary>
public sealed class MigrationFailedException(int version, string name, Exception innerException)
    : Exception($"Migration {version:0000}_{name} failed and was rolled back.", innerException)
{
    public int Version { get; } = version;
    public string MigrationName { get; } = name;
}

/// <summary>An already applied migration file was edited after it ran. Startup must stop.</summary>
public sealed class MigrationChecksumMismatchException(int version, string expected, string actual)
    : Exception($"Migration {version} has a different checksum than the recorded one. Migration files are immutable.")
{
    public int Version { get; } = version;
    public string Expected { get; } = expected;
    public string Actual { get; } = actual;
}
