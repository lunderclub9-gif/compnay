namespace CompanyGuard.Service.Hosting;

/// <summary>
/// What actually started. The health endpoint reads this and never reports a healthy component
/// that did not start. Startup is fail-closed: if a step throws, the process stops and this object
/// is not served at all.
/// </summary>
public sealed class StartupState
{
    public StartupState(string version, int schemaVersion)
    {
        Version = version;
        SchemaVersion = schemaVersion;
        StartedAtUtc = DateTimeOffset.UtcNow;
    }

    public string Version { get; }

    public int SchemaVersion { get; }

    public DateTimeOffset StartedAtUtc { get; }

    public string? DataRoot { get; init; }

    public bool DatabaseReady { get; set; }

    public bool CertificateReady { get; set; }

    public bool DataKeyReady { get; set; }

    public bool NotificationPipeReady { get; set; }

    /// <summary>Whether local notifier IPC is configured and required for this installation.</summary>
    public bool NotificationPipeRequired { get; set; } = true;

    public string? Detail { get; set; }

    public bool Ready => DatabaseReady && CertificateReady && DataKeyReady && (!NotificationPipeRequired || NotificationPipeReady);

    public string Status => Ready ? "ok" : "degraded";

    public long UptimeSeconds => (long)(DateTimeOffset.UtcNow - StartedAtUtc).TotalSeconds;

    public static string AssemblyVersion =>
        typeof(StartupState).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
}
