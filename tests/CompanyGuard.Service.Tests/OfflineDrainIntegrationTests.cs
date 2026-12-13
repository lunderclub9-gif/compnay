using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.OfflineSync;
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

/// <summary>
/// Drives the real desktop drain code against the real HTTP endpoints:
/// pending upload replay, and queued writes that survive an unreachable server.
/// </summary>
public sealed class OfflineDrainIntegrationTests
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task PendingUploadDrainCompletesAfterReconnectAndDoesNotDuplicateTheVersion()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        var document = await CreateDocumentAsync(fixture, login, "Rapport hors ligne");

        var source = directory.Combine("rapport.txt");
        await File.WriteAllTextAsync(source, "Contenu produit hors ligne pour COMPANY GUARD.");
        var store = new PendingUploadStore(directory.Combine("pending-uploads"));
        var item = await store.AddAsync(document.Id, source, "text/plain");

        // Exactly the drain the desktop runs after a successful sync.
        var drainer = new PendingUploadDrainer(
            new HttpPendingUploadClient(fixture.Client, () => login.AccessToken),
            store);
        var first = await drainer.DrainAsync();

        Assert.Equal(1, first.Uploaded);
        Assert.Equal(0, first.Failed);
        Assert.Equal(0, first.Remaining);
        var versions = await GetAsync<List<DocumentVersionDto>>(fixture, login, ApiRoutes.Documents.Versions(document.Id));
        var version = Assert.Single(versions);
        Assert.Equal(item.Sha256, version.Sha256);
        Assert.False(File.Exists(item.StoredPath));

        // A replay of the same bytes (server accepted but the response was lost) must be
        // recognised by SHA-256, not uploaded a second time.
        var replay = await store.AddAsync(document.Id, source, "text/plain");
        var second = await drainer.DrainAsync();

        Assert.Equal(0, second.Uploaded);
        Assert.Equal(1, second.AlreadyPresent);
        Assert.Equal(0, second.Remaining);
        var versionsAfterReplay = await GetAsync<List<DocumentVersionDto>>(fixture, login, ApiRoutes.Documents.Versions(document.Id));
        Assert.Single(versionsAfterReplay);
        Assert.False(File.Exists(replay.StoredPath));
        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task QueuedTaskCompleteSurvivesAnUnreachableServerAndReplaysOnReconnect()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        var outboxPath = directory.Combine("sync-outbox.json");
        const string taskId = "0193f0a0-0000-7000-8000-00000000aa01";
        const string createPayload = "{\"title\":\"Tâche hors ligne\",\"priority\":0,\"status\":\"todo\"}";
        const string completePayload = "{\"title\":\"Tâche hors ligne\",\"priority\":0,\"status\":\"done\"}";

        // Offline phase: the service address cannot be reached, the two entries must stay.
        using (var deadHttp = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:1") })
        {
            var offline = new OfflineSyncService(
                new HttpSyncPushClient(deadHttp, () => login.AccessToken, () => login.DeviceId),
                new SyncOutbox(outboxPath));
            await offline.EnqueueAsync("task", taskId, "create", createPayload, 0);
            await offline.EnqueueAsync("task", taskId, "update", completePayload, 1);

            var offlineStatus = await offline.SyncAsync();
            Assert.True(offlineStatus.ServerUnavailable);
            Assert.Equal(2, offlineStatus.Remaining);
        }

        // Reconnect phase: a new process instance reads the same file and pushes through HTTP.
        var online = new OfflineSyncService(
            new HttpSyncPushClient(fixture.Client, () => login.AccessToken, () => login.DeviceId),
            new SyncOutbox(outboxPath));
        var status = await online.SyncAsync();

        Assert.Equal(2, status.Pushed);
        Assert.Equal(0, status.Remaining);
        Assert.Equal(0, status.Conflicts);
        var task = await GetAsync<TaskDto>(fixture, login, ApiRoutes.Tasks.Get(taskId));
        Assert.Equal("done", task.Status);
        Assert.NotNull(task.CompletedAtUtc);
        Assert.Empty(await new SyncOutbox(outboxPath).GetPendingAsync());
    }

    [Fact]
    public async Task QueuedDocumentTrashReplaysOnReconnectWithTheBaseRevision()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        var document = await CreateDocumentAsync(fixture, login, "Document à corbeiller");
        var outboxPath = directory.Combine("sync-outbox.json");

        using (var deadHttp = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:1") })
        {
            var offline = new OfflineSyncService(
                new HttpSyncPushClient(deadHttp, () => login.AccessToken, () => login.DeviceId),
                new SyncOutbox(outboxPath));
            var payload = System.Text.Json.JsonSerializer.Serialize(new
            {
                title = document.Title,
                description = document.Description,
                mimeType = document.MimeType,
                tags = document.Tags,
                trashed = true,
            });
            await offline.EnqueueAsync("document", document.Id, "update", payload, document.Revision);
            var offlineStatus = await offline.SyncAsync();
            Assert.True(offlineStatus.ServerUnavailable);
        }

        var online = new OfflineSyncService(
            new HttpSyncPushClient(fixture.Client, () => login.AccessToken, () => login.DeviceId),
            new SyncOutbox(outboxPath));
        var status = await online.SyncAsync();

        Assert.Equal(1, status.Pushed);
        Assert.Equal(0, status.Remaining);
        var trashed = await GetAsync<DocumentDto>(fixture, login, ApiRoutes.Documents.Get(document.Id));
        Assert.True(trashed.IsTrashed);
        Assert.True(trashed.Revision > document.Revision);
    }

    private static async Task<LoginResponse> CreateAdminAndLoginAsync(ServiceFixture fixture)
    {
        var token = fixture.TokenStore.Read().Token;
        using (var request = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            request.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var response = await fixture.Client.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
        using var loginResponse = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        loginResponse.EnsureSuccessStatusCode();
        return (await loginResponse.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private static async Task<DocumentDto> CreateDocumentAsync(ServiceFixture fixture, LoginResponse login, string title)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Create))
        {
            Content = JsonContent.Create(new DocumentCreateRequest(title, null, "text/plain", null)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await fixture.Client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DocumentDto>())!;
    }

    private static async Task<T> GetAsync<T>(ServiceFixture fixture, LoginResponse login, string route)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, fixture.Url(route));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await fixture.Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    private sealed class ServiceFixture : IAsyncDisposable
    {
        private readonly ServiceRuntime _runtime;
        private ServiceFixture(ServiceRuntime runtime) => _runtime = runtime;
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
                TokenStore = new FirstRunTokenStore(paths),
                Client = CreateClient(runtime),
            };
        }

        public string Url(string route)
        {
            var addresses = _runtime.Application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
            return addresses.Single() + route;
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
                    certificate is not null && string.Equals(Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())), pin, StringComparison.Ordinal),
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            // The desktop client always has a base address; the library drains use relative routes.
            client.BaseAddress = new Uri(runtime.Application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            return client;
        }
    }
}
