namespace CompanyGuard.Service.Configuration;

/// <summary>
/// The five fixed storage paths of V1.2 §5.3. This type adds no path and moves no key.
/// The root is <c>C:\ProgramData\CompanyGuard</c> in production. Tests and the development
/// host override it with <see cref="DataRootVariable"/>.
/// </summary>
public sealed class GuardPaths
{
    public const string DataRootVariable = "COMPANYGUARD_DATA_ROOT";

    public GuardPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    /// <summary>Production root, or the override from the environment.</summary>
    public static GuardPaths FromEnvironment()
    {
        var overridden = Environment.GetEnvironmentVariable(DataRootVariable);
        return new GuardPaths(string.IsNullOrWhiteSpace(overridden)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CompanyGuard")
            : overridden);
    }

    public string Root { get; }

    public string DatabaseDirectory => Path.Combine(Root, "db");

    public string DatabaseFile => Path.Combine(DatabaseDirectory, "companyguard.db");

    public string BlobDirectory => Path.Combine(Root, "blobs");

    public string PkiDirectory => Path.Combine(Root, "pki");

    public string BackupDirectory => Path.Combine(Root, "backups");

    public string SecondaryBackupDirectory => Path.Combine(Root, "backups-secondary");

    public string ConfigDirectory => Path.Combine(Root, "config");

    public string SecretDirectory => Path.Combine(Root, "secrets");

    public string LogDirectory => Path.Combine(Root, "logs");

    /// <summary>Creates every directory with the most restrictive permissions the host allows.</summary>
    public void EnsureCreated()
    {
        foreach (var path in new[]
                 {
                     Root, DatabaseDirectory, BlobDirectory, PkiDirectory,
                     BackupDirectory, SecondaryBackupDirectory, ConfigDirectory, SecretDirectory, LogDirectory,
                 })
        {
            Directory.CreateDirectory(path);
            RestrictPermissions(path);
        }
    }

    private static void RestrictPermissions(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Windows ACLs are applied by AclHardener once the service account is known.
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (IOException)
        {
            // Read-only or unusual mount. Startup continues; the deployment test reports it.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
