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

    [Fact]
    public async Task PushIdempotencyReturnsSameSeqOnDuplicate()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;

        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        var op = new SyncPushOperation("task", "t1", "create", "{\"title\":\"x\"}", 0, "idem-1");
        using var push1 = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var r1 = await fixture.Client.SendAsync(push1);
        r1.EnsureSuccessStatusCode();
        var res1 = await r1.Content.ReadFromJsonAsync<SyncPushResponse>();
        var seq1 = res1!.Results[0].ChangeSeq;

        // Duplicate with same idempotency key.
        var op2 = new SyncPushOperation("task", "t1", "create", "{\"title\":\"x\"}", 0, "idem-1");
        using var push2 = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op2 })) };
        push2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var r2 = await fixture.Client.SendAsync(push2);
        r2.EnsureSuccessStatusCode();
        var res2 = await r2.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.Equal(seq1, res2!.Results[0].ChangeSeq);
        Assert.True(res2.Results[0].Accepted);
    }

    [Fact]
    public async Task PullReturnsPushedChanges()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;

        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        var op = new SyncPushOperation("task", "t2", "create", "{\"title\":\"y\"}", 0, "idem-2");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var pr = await fixture.Client.SendAsync(push);
        pr.EnsureSuccessStatusCode();

        using var pullReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull) + "?since=0");
        pullReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pullResp = await fixture.Client.SendAsync(pullReq);
        pullResp.EnsureSuccessStatusCode();
        var pull = await pullResp.Content.ReadFromJsonAsync<SyncPullResponse>();
        Assert.NotNull(pull);
        Assert.True(pull!.Changes.Count >= 1);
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
