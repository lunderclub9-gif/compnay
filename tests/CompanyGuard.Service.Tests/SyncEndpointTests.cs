using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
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

public sealed class SyncEndpointTests
{
    private const string Password = "correct-horse-battery-staple";

    private static async Task<(ServiceFixture fixture, LoginResponse login)> StartAsync()
    {
        var directory = new TempDirectory();
        var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;
        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        return (fixture, login!);
    }

    private const string ReminderPayload = "{\"title\":\"Relancer\",\"dueAtUtc\":\"2026-12-20T09:00:00+00:00\",\"priority\":0,\"completed\":false}";

    [Fact]
    public async Task SyncPullUnauthenticatedReturns401()
    {
        var (fixture, _) = await StartAsync();
        await using (fixture)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull + "?since=0&deviceId=dev1"));
            using var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }
    }

    [Fact]
    public async Task SyncPullInitiallyEmpty()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull + "?since=0&deviceId=dev1"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadFromJsonAsync<SyncPullResponse>();
            Assert.NotNull(body);
            Assert.Empty(body!.Changes);
        }
    }

    [Fact]
    public async Task SyncPushCreateAcceptedAndPullReturnsChange()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var op = new SyncPushOperation("reminder", "rem-1", "create", ReminderPayload, 0, Guid.NewGuid().ToString("N"));
            using var pushReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push + "?deviceId=dev1"))
            { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
            pushReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var pushResp = await fixture.Client.SendAsync(pushReq);
            pushResp.EnsureSuccessStatusCode();
            var pushBody = await pushResp.Content.ReadFromJsonAsync<SyncPushResponse>();
            Assert.NotNull(pushBody);
            var result = Assert.Single(pushBody!.Results);
            Assert.True(result.Accepted);
            Assert.NotNull(result.Revision);
            Assert.NotNull(result.ChangeSeq);

            // Pull now returns the created change.
            using var pullReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull + "?since=0&deviceId=dev1"));
            pullReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var pullResp = await fixture.Client.SendAsync(pullReq);
            pullResp.EnsureSuccessStatusCode();
            var pullBody = await pullResp.Content.ReadFromJsonAsync<SyncPullResponse>();
            Assert.Contains(pullBody!.Changes, c => c.EntityType == "reminder" && c.EntityId == "rem-1" && c.Operation == "create");
        }
    }

    [Fact]
    public async Task SyncPushConflictOnStaleBaseRevision()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var key1 = Guid.NewGuid().ToString("N");
            var op1 = new SyncPushOperation("reminder", "rem-2", "create", ReminderPayload, 0, key1);
            using (var r = await Push(fixture, login, op1)) { r.EnsureSuccessStatusCode(); }

            // Second push with stale base revision (0 instead of 1) must conflict.
            var op2 = new SyncPushOperation("reminder", "rem-2", "update", ReminderPayload, 0, Guid.NewGuid().ToString("N"));
            using var pushResp = await Push(fixture, login, op2);
            pushResp.EnsureSuccessStatusCode();
            var body = await pushResp.Content.ReadFromJsonAsync<SyncPushResponse>();
            var result = Assert.Single(body!.Results);
            Assert.False(result.Accepted);
            Assert.Equal("Conflit de révision.", result.Error);
            Assert.NotNull(result.ConflictPayloadJson);
        }
    }

    [Fact]
    public async Task SyncPushIdempotentReplay()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var key = Guid.NewGuid().ToString("N");
            var op = new SyncPushOperation("reminder", "rem-3", "create", ReminderPayload, 0, key);
            using (var r1 = await Push(fixture, login, op)) { r1.EnsureSuccessStatusCode(); }

            // Replay with the same idempotency key is accepted without duplicating.
            using var r2 = await Push(fixture, login, op);
            r2.EnsureSuccessStatusCode();
            var body = await r2.Content.ReadFromJsonAsync<SyncPushResponse>();
            var result = Assert.Single(body!.Results);
            Assert.True(result.Accepted);
        }
    }

    [Fact]
    public async Task SyncPushUnknownEntityTypeRejected()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var op = new SyncPushOperation("frobnicator", "x-1", "create", ReminderPayload, 0, Guid.NewGuid().ToString("N"));
            using var resp = await Push(fixture, login, op);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadFromJsonAsync<SyncPushResponse>();
            var result = Assert.Single(body!.Results);
            Assert.False(result.Accepted);
            Assert.Equal("Type d'entité non pris en charge pour la synchronisation.", result.Error);
        }
    }

    [Fact]
    public async Task SyncPushInvalidOperationRejected()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var op = new SyncPushOperation("reminder", "rem-4", "frob", ReminderPayload, 0, Guid.NewGuid().ToString("N"));
            using var resp = await Push(fixture, login, op);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadFromJsonAsync<SyncPushResponse>();
            var result = Assert.Single(body!.Results);
            Assert.False(result.Accepted);
            Assert.Equal("Opération de synchronisation inconnue.", result.Error);
        }
    }

    [Fact]
    public async Task SyncPushDeleteCreatesTombstoneAndPullReturnsDelete()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            var key1 = Guid.NewGuid().ToString("N");
            var op1 = new SyncPushOperation("reminder", "rem-5", "create", ReminderPayload, 0, key1);
            using (var r = await Push(fixture, login, op1)) { r.EnsureSuccessStatusCode(); }

            var key2 = Guid.NewGuid().ToString("N");
            var op2 = new SyncPushOperation("reminder", "rem-5", "delete", null, 1, key2);
            using (var r = await Push(fixture, login, op2)) { r.EnsureSuccessStatusCode(); }

            using var pullReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull + "?since=0&deviceId=dev1"));
            pullReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var pullResp = await fixture.Client.SendAsync(pullReq);
            pullResp.EnsureSuccessStatusCode();
            var pullBody = await pullResp.Content.ReadFromJsonAsync<SyncPullResponse>();
            Assert.Contains(pullBody!.Changes, c => c.EntityType == "reminder" && c.EntityId == "rem-5" && c.Operation == "delete");
        }
    }

    private static async Task<HttpResponseMessage> Push(ServiceFixture fixture, LoginResponse login, SyncPushOperation op)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push + "?deviceId=dev1"))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return await fixture.Client.SendAsync(req);
    }

    private sealed class ServiceFixture : IAsyncDisposable
    {
        private readonly ServiceRuntime _runtime;
        private ServiceFixture(ServiceRuntime runtime) => _runtime = runtime;
        public GuardPaths Paths { get; private init; } = null!;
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
                Paths = paths,
                TokenStore = new FirstRunTokenStore(paths),
                Client = CreateClient(runtime),
            };
        }
        public string Url(string route)
        {
            var addresses = _runtime.Application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
            return addresses.Single() + route;
        }
        public async ValueTask DisposeAsync() { Client.Dispose(); await _runtime.DisposeAsync(); }
        private static HttpClient CreateClient(ServiceRuntime runtime)
        {
            var pin = runtime.ServerPinSha256;
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate is not null && string.Equals(Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())), pin, StringComparison.Ordinal),
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        }
    }
}
