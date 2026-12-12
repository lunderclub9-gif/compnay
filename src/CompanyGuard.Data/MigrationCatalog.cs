using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace CompanyGuard.Data;

/// <summary>One forward-only numbered SQL migration.</summary>
public sealed class Migration
{
    public Migration(int version, string name, string sql)
    {
        Version = version;
        Name = name;
        Sql = sql;
        Checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
    }

    public int Version { get; }
    public string Name { get; }
    public string Sql { get; }

    /// <summary>SHA-256 of the SQL text. Migration files are immutable; a change is a new file.</summary>
    public string Checksum { get; }

    public override string ToString() => $"{Version:0000}_{Name}";
}

/// <summary>
/// Loads the embedded migration files, ordered by version. The resource name must be
/// <c>Migrations.NNNN_name.sql</c>.
/// </summary>
public static class MigrationCatalog
{
    private static readonly Lazy<IReadOnlyList<Migration>> LazyMigrations = new(Load, isThreadSafe: true);

    public static IReadOnlyList<Migration> All => LazyMigrations.Value;

    /// <summary>The schema version this build writes.</summary>
    public static int LatestVersion => All.Count == 0 ? 0 : All[^1].Version;

    private static IReadOnlyList<Migration> Load()
    {
        var assembly = typeof(MigrationCatalog).Assembly;
        var migrations = new List<Migration>();

        foreach (var resource in assembly.GetManifestResourceNames())
        {
            const string prefix = "CompanyGuard.Data.Migrations.";
            if (!resource.StartsWith(prefix, StringComparison.Ordinal) || !resource.EndsWith(".sql", StringComparison.Ordinal))
            {
                continue;
            }

            var file = resource[prefix.Length..^4];
            var separator = file.IndexOf('_', StringComparison.Ordinal);
            if (separator <= 0 || !int.TryParse(file[..separator], out var version))
            {
                throw new InvalidOperationException($"Migration resource '{resource}' must be named NNNN_name.sql.");
            }

            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Migration resource '{resource}' cannot be opened.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            migrations.Add(new Migration(version, file[(separator + 1)..], reader.ReadToEnd()));
        }

        migrations.Sort((left, right) => left.Version.CompareTo(right.Version));

        for (var index = 0; index < migrations.Count; index++)
        {
            if (migrations[index].Version != index + 1)
            {
                throw new InvalidOperationException(
                    $"Migration versions must be contiguous from 1. Found {migrations[index]} at position {index + 1}.");
            }
        }

        return migrations;
    }
}
