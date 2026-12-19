using System.Globalization;
using System.Net;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Ipc;
using CompanyGuard.Service.Logging;
using CompanyGuard.Service.Security;
using CompanyGuard.Service.Setup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CompanyGuard.Service.Hosting;

/// <summary>Everything a started service owns, so a test can start and stop it cleanly.</summary>
public sealed class ServiceRuntime : IAsyncDisposable
{
    private readonly PrivateCertificateAuthority _certificateAuthority;
    private readonly NamedPipeNotificationServer? _pipeServer;

    internal ServiceRuntime(
        WebApplication application,
        StartupState state,
        PrivateCertificateAuthority certificateAuthority,
        NamedPipeNotificationServer? pipeServer)
    {
        Application = application;
        State = state;
        _certificateAuthority = certificateAuthority;
        _pipeServer = pipeServer;
    }

    public WebApplication Application { get; }

    public StartupState State { get; }

    public string ServerPinSha256 => _certificateAuthority.ServerPinSha256;

    public async ValueTask DisposeAsync()
    {
        if (_pipeServer is not null)
        {
            await _pipeServer.DisposeAsync().ConfigureAwait(false);
        }

        await Application.DisposeAsync().ConfigureAwait(false);
        _certificateAuthority.Dispose();
    }
}

/// <summary>
/// Runs the startup sequence in the fixed order of the plan: directories, database and
/// migrations, data key, certificates, then the HTTP host. Any failure throws before Kestrel
/// binds a port, so clients never reach a half-started service.
/// </summary>
public static class ServiceHostFactory
{
    public static async Task<ServiceRuntime> BuildAsync(ServiceHostOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        // 1. Directories.
        try
        {
            options.Paths.EnsureCreated();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ServiceStartupException("création des dossiers", exception);
        }

        // 2. Database, migrations and catalog.
        var factory = new SqliteConnectionFactory(options.Paths.DatabaseFile);
        int schemaVersion;
        try
        {
            var runner = new MigrationRunner(factory);
            var result = runner.Migrate(options.Paths.BackupDirectory);
            schemaVersion = result.ToVersion;
            Console.WriteLine($"Migrations: {result.FromVersion} -> {result.ToVersion} ({result.Applied.Count} appliquée(s), sauvegarde: {result.BackupPath ?? "aucune"}).");
            CatalogSeeder.Apply(factory);
            var employeeStore = new EmployeeStore(factory);
        }
        catch (SchemaNewerThanApplicationException exception)
        {
            throw new ServiceStartupException("version de base de données", exception);
        }
        catch (Exception exception) when (exception is not ServiceStartupException)
        {
            throw new ServiceStartupException("migration de la base de données", exception);
        }

        // 3. Data encryption key.
        var keyStore = new DataEncryptionKeyStore(options.Paths, options.Protector);
        byte[] dataKey;
        try
        {
            var (dk, created) = keyStore.LoadOrCreate();
            dataKey = dk;
            Console.WriteLine(created ? "Clé de données créée." : "Clé de données chargée.");
        }
        catch (Exception exception)
        {
            throw new ServiceStartupException("clé de chiffrement des données", exception);
        }

        // 4. Private CA and server certificate.
        PrivateCertificateAuthority certificateAuthority;
        try
        {
            certificateAuthority = PrivateCertificateAuthority.LoadOrCreate(
                options.Paths, options.Protector, options.DnsNames, options.IpAddresses);
            if (!certificateAuthority.Validate())
            {
                certificateAuthority.Dispose();
                throw new InvalidOperationException("La chaîne de certification locale n'est pas valide.");
            }
        }
        catch (Exception exception)
        {
            throw new ServiceStartupException("autorité de certification locale", exception);
        }

        // 5. First-run setup state. The one-time token is created only when none exists.
        var tokenStore = new FirstRunTokenStore(options.Paths);
        tokenStore.EnsureCreated();
        var recoveryKits = new RecoveryKitService(keyStore, Environment.MachineName);
        var rootCertificatePath = certificateAuthority.ExportRootPublicCertificate(
            Path.Combine(options.Paths.ConfigDirectory, "local-ca.cer"));

        var state = new StartupState(StartupState.AssemblyVersion, schemaVersion)
        {
            DataRoot = options.Paths.Root,
            DatabaseReady = true,
            DataKeyReady = true,
            CertificateReady = true,
            NotificationPipeRequired = options.EnableNotificationPipe,
        };

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = options.Args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        if (OperatingSystem.IsWindows())
        {
            builder.Host.UseWindowsService(service => service.ServiceName = "CompanyGuardService");
        }

        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.AddProvider(new FileLoggerProvider(options.Paths.LogDirectory, LogLevel.Information));
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);
        builder.Logging.AddFilter("System", LogLevel.Warning);

        builder.Services.AddSingleton(state);
        builder.Services.AddSingleton(factory);
        builder.Services.AddSingleton(keyStore);

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(IPAddress.Loopback, options.LoopbackPort, listen => listen.UseHttps(certificateAuthority.ServerCertificate));
            if (options.LanPort is int lanPort)
            {
                kestrel.Listen(IPAddress.Any, lanPort, listen => listen.UseHttps(certificateAuthority.ServerCertificate));
            }
        });

        var application = builder.Build();

        NamedPipeNotificationServer? pipeServer = null;
        if (options.EnableNotificationPipe)
        {
            var logger = application.Services.GetRequiredService<ILoggerFactory>().CreateLogger<NamedPipeNotificationServer>();

            // Fail closed: on Windows a pipe without a policy would accept any local account.
            NotificationPipePolicy? pipePolicy = null;
            if (OperatingSystem.IsWindows())
            {
                if (string.IsNullOrWhiteSpace(options.NotificationPipeUserSid))
                {
                    throw new ServiceStartupException(
                        "canal de notification",
                        new InvalidOperationException(
                            "Aucun utilisateur de notification n'est configuré (COMPANYGUARD_NOTIFIER_USER_SID). Le canal refuse toutes les connexions."));
                }

                pipePolicy = NotificationPipePolicy.ForCurrentProcess(options.NotificationPipeUserSid);
            }

            pipeServer = new NamedPipeNotificationServer(
                options.NotificationPipeName,
                _ => Task.FromResult(false),
                logger,
                pipePolicy);
            pipeServer.Start();
            if (!pipeServer.IsRunning)
            {
                await pipeServer.DisposeAsync().ConfigureAwait(false);
                await application.DisposeAsync().ConfigureAwait(false);
                certificateAuthority.Dispose();
                throw new ServiceStartupException("canal de notification", new InvalidOperationException("Le canal nommé n'a pas démarré."));
            }

            state.NotificationPipeReady = true;
        }

        var identityStore = new CompanyGuard.Service.Identity.IdentityStore(factory);
        var accessTokenStore = new CompanyGuard.Service.Identity.AccessTokenStore();

        var employeeStore = new EmployeeStore(factory);
        var vehicleStore = new VehicleStore(factory);

        MapEndpoints(application, state, factory, employeeStore, vehicleStore, identityStore, accessTokenStore);
        SetupEndpoints.Map(application, state, tokenStore, recoveryKits, identityStore);

        CompanyGuard.Service.Records.EmployeeEndpoints.Map(application, employeeStore, identityStore, accessTokenStore);
        CompanyGuard.Service.Records.VehicleEndpoints.Map(application, vehicleStore, identityStore, accessTokenStore);
        CompanyGuard.Service.Records.MaintenanceReminderEndpoints.Map(application, vehicleStore, reminderStore, identityStore, accessTokenStore);
        CompanyGuard.Service.Records.MaintenanceReminderEndpoints.Map(application, vehicleStore, reminderStore, identityStore, accessTokenStore);

        CompanyGuard.Service.Identity.AuthEndpoints.Map(application, identityStore, accessTokenStore);
        CompanyGuard.Service.Identity.PairingEndpoints.Map(application, identityStore, accessTokenStore);
        CompanyGuard.Service.Identity.NotificationEndpoints.Map(application, identityStore, accessTokenStore);
        var reminderStore = new CompanyGuard.Service.Scheduling.ReminderStore(factory);
        CompanyGuard.Service.Scheduling.ReminderEndpoints.Map(application, reminderStore, identityStore, accessTokenStore);

        var recordStore = new CompanyGuard.Service.Records.RecordStore(factory);
        var syncApplier = new CompanyGuard.Service.Sync.SyncEntityApplier(reminderStore, recordStore);
        var nonceStore = new CompanyGuard.Service.Security.FileNonceLedgerStore(Path.Combine(options.Paths.Root, "nonce-ledger"));
        var blobStore = new CompanyGuard.Service.Blobs.BlobStore(options.Paths.BlobDirectory, dataKey, nonceStore);
        CompanyGuard.Service.Records.RecordEndpoints.Map(application, recordStore, blobStore, identityStore, accessTokenStore, keyStore);
        CompanyGuard.Service.Sync.SyncEndpoints.Map(application, factory, identityStore, accessTokenStore, syncApplier);
        CompanyGuard.Service.Backup.BackupEndpoints.Map(application, factory, options.Paths, identityStore, accessTokenStore);

        CryptographicOperationsZero(dataKey);
        state.Detail = $"CA: {rootCertificatePath}";

        await application.StartAsync(cancellationToken).ConfigureAwait(false);
        return new ServiceRuntime(application, state, certificateAuthority, pipeServer);
    }

    private static void MapEndpoints(WebApplication application, StartupState state, SqliteConnectionFactory factory, EmployeeStore employeeStore, VehicleStore vehicleStore, IdentityStore identityStore, AccessTokenStore accessTokenStore)
    {
        application.MapGet("/health", () => Health(state, factory));
        application.MapGet("/api/v1/health", () => Health(state, factory));
    }

    private static IResult Health(StartupState state, SqliteConnectionFactory factory)
    {
        var databaseAnswers = false;
        try
        {
            using var connection = factory.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1;";
            databaseAnswers = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
        }
        catch (SqliteException)
        {
            databaseAnswers = false;
        }

        var response = new HealthResponse(
            Status: databaseAnswers ? state.Status : "degraded",
            Version: state.Version,
            SchemaVersion: state.SchemaVersion,
            DatabaseReady: databaseAnswers,
            CertificateReady: state.CertificateReady,
            DataKeyReady: state.DataKeyReady,
            NotificationPipeReady: state.NotificationPipeReady,
            UptimeSeconds: state.UptimeSeconds,
            Detail: databaseAnswers ? state.Detail : "La base de données ne répond pas.");

        return response.Status == "ok" ? Results.Ok(response) : Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    private static void CryptographicOperationsZero(byte[] value) => System.Security.Cryptography.CryptographicOperations.ZeroMemory(value);
}
