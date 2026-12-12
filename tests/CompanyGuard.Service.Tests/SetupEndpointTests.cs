using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CompanyGuard.Contracts;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Security;
using CompanyGuard.Service.Setup;
using CompanyGuard.TestSupport;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class SetupEndpointTests
{
    private const string Passphrase = "Chêne-Vert-84-Tilleul-Rouge";

    [Fact]
    public async Task SetupStartsPendingAndTheTokenIsRequired()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);

        var status = await fixture.GetAsync<SetupStatusResponse>(SetupRoutes.Status);
        Assert.True(status.SetupPending);
        Assert.False(status.RecoveryKitVerified);

        using var anonymous = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.ExportKit))
        {
            Content = JsonContent.Create(new RecoveryKitExportRequest(Passphrase, directory.Combine("kit.json"))),
        };
        using var refused = await fixture.Client.SendAsync(anonymous, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Null(fixture.TokenStore.Read().ConsumedAtUtc);
    }

    [Fact]
    public async Task TheKitIsExportedAndVerifiedAndTheSetupCloses()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var kitPath = directory.Combine("kit-cg.json");
        var token = fixture.TokenStore.Read().Token;

        var export = await fixture.PostAsync<RecoveryKitExportResponse>(
            SetupRoutes.ExportKit,
            new RecoveryKitExportRequest(Passphrase, kitPath),
            token);

        Assert.True(export.Exported, export.Error);
        Assert.True(File.Exists(kitPath));

        var verify = await fixture.PostAsync<RecoveryKitVerifyResponse>(
            SetupRoutes.VerifyKit,
            new RecoveryKitVerifyRequest(kitPath, Passphrase),
            token);

        Assert.True(verify.Valid, verify.Error);
        Assert.NotNull(verify.KitId);
        Assert.NotNull(fixture.TokenStore.Read().ConsumedAtUtc);

        var status = await fixture.GetAsync<SetupStatusResponse>(SetupRoutes.Status);
        Assert.False(status.SetupPending);
        Assert.True(status.RecoveryKitVerified);

        using var replayRequest = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.ExportKit))
        {
            Content = JsonContent.Create(new RecoveryKitExportRequest(Passphrase, kitPath)),
        };
        replayRequest.Headers.Add(SetupHeaders.FirstRunToken, token);
        using var replay = await fixture.Client.SendAsync(replayRequest, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, replay.StatusCode);
    }

    [Fact]
    public async Task AWrongPassphraseDoesNotCloseTheSetup()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var kitPath = directory.Combine("kit-cg.json");
        var token = fixture.TokenStore.Read().Token;

        await fixture.PostAsync<RecoveryKitExportResponse>(SetupRoutes.ExportKit, new RecoveryKitExportRequest(Passphrase, kitPath), token);
        var verify = await fixture.PostAsync<RecoveryKitVerifyResponse>(
            SetupRoutes.VerifyKit,
            new RecoveryKitVerifyRequest(kitPath, "Chêne-Vert-84-Tilleul-Bleu"),
            token);

        Assert.False(verify.Valid);
        Assert.Null(fixture.TokenStore.Read().ConsumedAtUtc);
    }

    [Fact]
    public async Task TheKitAnswerNeverCarriesTheDataKey()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var kitPath = directory.Combine("kit-cg.json");
        var token = fixture.TokenStore.Read().Token;

        await fixture.PostAsync<RecoveryKitExportResponse>(SetupRoutes.ExportKit, new RecoveryKitExportRequest(Passphrase, kitPath), token);

        using var request = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.VerifyKit))
        {
            Content = JsonContent.Create(new RecoveryKitVerifyRequest(kitPath, Passphrase)),
        };
        request.Headers.Add(SetupHeaders.FirstRunToken, token);
        var body = await (await fixture.Client.SendAsync(request, CancellationToken.None)).Content.ReadAsStringAsync(CancellationToken.None);

        var dataKey = new DataEncryptionKeyStore(fixture.Paths, fixture.Protector).Load();
        try
        {
            Assert.DoesNotContain(Convert.ToBase64String(dataKey), body, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToHexStringLower(dataKey), body, StringComparison.Ordinal);
            Assert.DoesNotContain("dataKey", body, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    [Fact]
    public async Task AMissingDestinationFolderIsRejected()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;

        var export = await fixture.PostAsync<RecoveryKitExportResponse>(
            SetupRoutes.ExportKit,
            new RecoveryKitExportRequest(Passphrase, directory.Combine("dossier-inexistant", "kit.json")),
            token);

        Assert.False(export.Exported);
        Assert.Contains("n'existe pas", export.Error!);
    }

    [Fact]
    public async Task ThePublicRootCertificateIsPublishedForPinning()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);

        var path = Path.Combine(fixture.Paths.ConfigDirectory, "local-ca.cer");
        Assert.True(File.Exists(path));
        using var certificate = X509CertificateLoader.LoadCertificateFromFile(path);

        Assert.Equal("CN=COMPANY GUARD Root CA, O=COMPANY GUARD", certificate.Subject);
        Assert.False(certificate.HasPrivateKey, "The published root must never include the private key.");
    }

    private sealed class ServiceFixture : IAsyncDisposable
    {
        private readonly ServiceRuntime _runtime;

        private ServiceFixture(ServiceRuntime runtime) => _runtime = runtime;

        public TempDirectory Directory { get; private init; } = null!;

        public GuardPaths Paths { get; private init; } = null!;

        public IKeyProtector Protector { get; private init; } = null!;

        public FirstRunTokenStore TokenStore { get; private init; } = null!;

        public HttpClient Client { get; private init; } = null!;

        public static async Task<ServiceFixture> StartAsync(TempDirectory directory)
        {
            var paths = new GuardPaths(directory.Combine("root"));
            paths.EnsureCreated();
            var protector = FileKeyProtector.Create(paths.SecretDirectory);

            var runtime = await ServiceHostFactory.BuildAsync(new ServiceHostOptions
            {
                Paths = paths,
                Protector = protector,
                LoopbackPort = 0,
                EnableNotificationPipe = false,
                DnsNames = ["localhost"],
                IpAddresses = [IPAddress.Loopback],
            });

            return new ServiceFixture(runtime)
            {
                Directory = directory,
                Paths = paths,
                Protector = protector,
                TokenStore = new FirstRunTokenStore(paths),
                Client = CreateClient(runtime),
            };
        }

        public string Url(string route)
        {
            var addresses = _runtime.Application.Services
                .GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses;
            return addresses.Single() + route;
        }

        public async Task<T> GetAsync<T>(string route)
        {
            using var response = await Client.GetAsync(new Uri(Url(route)), CancellationToken.None);
            response.EnsureSuccessStatusCode();
            var value = await response.Content.ReadFromJsonAsync<T>(CancellationToken.None);
            Assert.NotNull(value);
            return value;
        }

        public async Task<T> PostAsync<T>(string route, object body, string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Url(route)))
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var response = await Client.SendAsync(request, CancellationToken.None);
            response.EnsureSuccessStatusCode();
            var value = await response.Content.ReadFromJsonAsync<T>(CancellationToken.None);
            Assert.NotNull(value);
            return value;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _runtime.DisposeAsync();
        }

        private static HttpClient CreateClient(ServiceRuntime runtime)
        {
            var pin = runtime.ServerPinSha256;
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate is not null
                    && string.Equals(
                        Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())),
                        pin,
                        StringComparison.Ordinal),
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        }
    }
}
