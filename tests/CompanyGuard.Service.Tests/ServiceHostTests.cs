using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Security;
using CompanyGuard.TestSupport;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class ServiceHostTests
{
    [Fact]
    public async Task TheServiceStartsAndAnswersHealthWithARealCertificate()
    {
        using var directory = new TempDirectory();
        var options = BuildOptions(directory);

        await using var runtime = await ServiceHostFactory.BuildAsync(options);

        Assert.True(runtime.State.Ready);
        Assert.Equal(MigrationCatalog.LatestVersion, runtime.State.SchemaVersion);

        var address = SingleAddress(runtime);
        using var client = CreatePinnedClient(runtime.ServerPinSha256);
        using var response = await client.GetAsync(new Uri(address + "/api/v1/health"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var health = await response.Content.ReadFromJsonAsync<HealthResponse>(CancellationToken.None);
        Assert.NotNull(health);
        Assert.Equal("ok", health.Status);
        Assert.True(health.DatabaseReady);
        Assert.True(health.CertificateReady);
        Assert.True(health.DataKeyReady);
        Assert.Equal(MigrationCatalog.LatestVersion, health.SchemaVersion);
    }

    [Fact]
    public async Task TheHealthEndpointRefusesACertificateThatIsNotPinned()
    {
        using var directory = new TempDirectory();
        await using var runtime = await ServiceHostFactory.BuildAsync(BuildOptions(directory));

        using var client = CreatePinnedClient(new string('0', 64));

        // The handshake fails before any HTTP status exists: the pin is the gate.
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(new Uri(SingleAddress(runtime) + "/api/v1/health"), CancellationToken.None));
    }

    [Fact]
    public async Task TheServiceRefusesToStartOnANewerSchema()
    {
        using var directory = new TempDirectory();
        var options = BuildOptions(directory);
        options.Paths.EnsureCreated();

        var factory = new SqliteConnectionFactory(options.Paths.DatabaseFile);
        new MigrationRunner(factory).Migrate(options.Paths.BackupDirectory);
        using (var connection = factory.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version = 99;";
            command.ExecuteNonQuery();
        }

        var exception = await Assert.ThrowsAsync<ServiceStartupException>(() => ServiceHostFactory.BuildAsync(options));
        Assert.Equal("version de base de données", exception.Step);
        Assert.IsType<SchemaNewerThanApplicationException>(exception.InnerException);
    }

    [Fact]
    public async Task TheDataKeySurvivesARestart()
    {
        using var directory = new TempDirectory();
        string firstPin;
        await using (var first = await ServiceHostFactory.BuildAsync(BuildOptions(directory)))
        {
            firstPin = first.ServerPinSha256;
        }

        await using var second = await ServiceHostFactory.BuildAsync(BuildOptions(directory));

        Assert.Equal(firstPin, second.ServerPinSha256);
        Assert.True(File.Exists(Path.Combine(second.State.DataRoot!, "secrets", "dek.v1.bin")));
    }

    [Fact]
    public async Task StartupFailsClosedWhenTheDataDirectoryCannotBeUsed()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        var options = new ServiceHostOptions
        {
            Paths = paths,
            Protector = FileKeyProtector.Create(directory.Combine("secrets")),
            LoopbackPort = 0,
            EnableNotificationPipe = true,
            NotificationPipeName = "companyguard.test." + Guid.NewGuid().ToString("N"),
            DnsNames = ["localhost"],
            IpAddresses = [IPAddress.Loopback],
        };

        File.WriteAllText(directory.Combine("root"), "not a directory");

        var exception = await Assert.ThrowsAsync<ServiceStartupException>(() => ServiceHostFactory.BuildAsync(options));
        Assert.Equal("création des dossiers", exception.Step);
    }

    private static ServiceHostOptions BuildOptions(TempDirectory directory)
    {
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        return new ServiceHostOptions
        {
            Paths = paths,
            Protector = FileKeyProtector.Create(paths.SecretDirectory),
            LoopbackPort = 0,
            EnableNotificationPipe = true,
            NotificationPipeName = "companyguard.test." + Guid.NewGuid().ToString("N"),
            DnsNames = ["localhost"],
            IpAddresses = [IPAddress.Loopback],
            // The pipe is fail-closed on Windows: a real host must name the user it serves.
            NotificationPipeUserSid = CurrentUserSid(),
            ServiceAccount = OperatingSystem.IsWindows() ? AclHardener.CurrentAccountName() : null,
        };
    }

    private static string? CurrentUserSid() =>
        OperatingSystem.IsWindows()
            ? System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value
            : null;

    private static string SingleAddress(ServiceRuntime runtime)
    {
        var feature = runtime.Application.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>();
        Assert.NotNull(feature);
        var address = Assert.Single(feature.Addresses);
        return address;
    }

    private static HttpClient CreatePinnedClient(string expectedPin)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null
                && string.Equals(
                    Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())),
                    expectedPin,
                    StringComparison.Ordinal),
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
    }
}
