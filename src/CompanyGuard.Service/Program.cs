using System.Globalization;
using System.Net;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Security;

// COMPANY GUARD Windows service entry point.
// Startup is fail-closed: every step is attempted in order, and any failure stops the process
// with a non-zero exit code instead of serving a half-working API.

const string EnvironmentVariable = "COMPANYGUARD_ENVIRONMENT";

using var singleInstance = new Mutex(initiallyOwned: true, @"Global\CompanyGuard.Service", out var createdNew);
if (!createdNew)
{
    await Console.Error.WriteLineAsync("COMPANY GUARD: une instance du service est déjà en cours d'exécution.");
    return 2;
}

var paths = GuardPaths.FromEnvironment();
var isDevelopment = string.Equals(
    Environment.GetEnvironmentVariable(EnvironmentVariable),
    "Development",
    StringComparison.OrdinalIgnoreCase);

try
{
    paths.EnsureCreated();
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    await Console.Error.WriteLineAsync($"COMPANY GUARD: le dossier de données est inaccessible. {exception.Message}");
    WriteStartupFailure(paths, "Le dossier de données est inaccessible.", exception);
    return 3;
}

IKeyProtector protector;
if (OperatingSystem.IsWindows() && !isDevelopment)
{
    protector = new DpapiKeyProtector();
}
else if (isDevelopment && !FileKeyProtector.IsRefusedInProduction())
{
    protector = FileKeyProtector.Create(paths.SecretDirectory);
}
else
{
    // A development-only protector must never guard real company data.
    await Console.Error.WriteLineAsync(
        "COMPANY GUARD: aucun protecteur de clé de production n'est disponible sur cet hôte. " +
        "Définissez COMPANYGUARD_ENVIRONMENT=Development et COMPANYGUARD_ALLOW_FILE_KEY_PROTECTOR=1 pour un poste de développement.");
    return 4;
}

if (OperatingSystem.IsWindows())
{
    var aclResults = new List<AclOperationResult>();
    var hardened = AclHardener.Harden(paths, aclResults.Add);
    if (!hardened)
    {
        var failedAcls = string.Join(
            Environment.NewLine,
            aclResults.Where(result => !result.Succeeded).Select(result => result.Describe()));
        await Console.Error.WriteLineAsync(
            "COMPANY GUARD: les permissions des dossiers de données n'ont pas pu être appliquées." +
            Environment.NewLine + failedAcls);
        WriteStartupFailure(
            paths,
            "Les permissions des dossiers de données n'ont pas pu être appliquées.",
            details: failedAcls);
        return 5;
    }
}

var loopbackPort = int.TryParse(
    Environment.GetEnvironmentVariable("COMPANYGUARD_LOOPBACK_PORT"),
    NumberStyles.Integer,
    CultureInfo.InvariantCulture,
    out var configuredPort) ? configuredPort : 7443;

// The interactive user that may receive notifications. Without it the pipe refuses everything.
var notificationUserSid = NotificationUserConfiguration.Resolve();

var options = new ServiceHostOptions
{
    Paths = paths,
    Protector = protector,
    LoopbackPort = loopbackPort,
    DnsNames = ["localhost", Environment.MachineName.ToLowerInvariant()],
    IpAddresses = [IPAddress.Loopback],
    NotificationPipeUserSid = notificationUserSid,
    NotificationPipeName = notificationUserSid is null ? "companyguard.notify.m1" : $"companyguard.notify.{notificationUserSid}",
    EnableNotificationPipe = notificationUserSid is not null,
    ServiceAccount = OperatingSystem.IsWindows() ? AclHardener.CurrentAccountName() : null,
};

try
{
    await using var runtime = await ServiceHostFactory.BuildAsync(options);
    // ServiceHostFactory.BuildAsync already starts the host. Wait for shutdown instead of
    // calling RunAsync, which would attempt to start the same host a second time.
    await runtime.Application.WaitForShutdownAsync();
    return 0;
}
catch (ServiceStartupException exception)
{
    await Console.Error.WriteLineAsync(
        $"COMPANY GUARD: démarrage refusé à l'étape « {exception.Step} ». {exception.InnerException?.Message}");
    WriteStartupFailure(paths, $"Démarrage refusé à l'étape « {exception.Step} ».", exception);
    return 1;
}
catch (Exception exception)
{
    await Console.Error.WriteLineAsync($"COMPANY GUARD: erreur fatale. {exception.Message}");
    WriteStartupFailure(paths, "Erreur fatale au démarrage.", exception);
    return 1;
}


static void WriteStartupFailure(GuardPaths paths, string message, Exception? exception = null, string? details = null)
{
    try
    {
        Directory.CreateDirectory(paths.LogDirectory);
        var logPath = Path.Combine(paths.LogDirectory, "service-startup.log");
        var detail = details ?? exception?.ToString() ?? message;
        File.AppendAllText(logPath, $"[{DateTimeOffset.UtcNow:O}] {message}{Environment.NewLine}{detail}{Environment.NewLine}{Environment.NewLine}");
    }
    catch
    {
        // Diagnostics must never hide the original startup failure.
    }
}
