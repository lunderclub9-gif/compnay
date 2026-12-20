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

public sealed class PairingEndpointTests
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task PairingRedeemWithValidCodeCreatesDeviceRegistration()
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
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        // Create a pairing key.
        using var keyReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Pairing.Create))
        { Content = JsonContent.Create(new PairingKeyCreateRequest(null, 5)) };
        keyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var keyResp = await fixture.Client.SendAsync(keyReq);
        keyResp.EnsureSuccessStatusCode();
        var key = await keyResp.Content.ReadFromJsonAsync<PairingKeyCreateResponse>();
        Assert.NotNull(key);
        Assert.False(string.IsNullOrWhiteSpace(key!.Code));

        // Redeem with the code (simulating a device).
        using var redeemReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Pairing.Redeem))
        { Content = JsonContent.Create(new PairingRedeemRequest(key.Code, "Android Test Device", "android", "pubkey-test")) };
        using var redeemResp = await fixture.Client.SendAsync(redeemReq);
        redeemResp.EnsureSuccessStatusCode();
        var redeem = await redeemResp.Content.ReadFromJsonAsync<PairingRedeemResponse>();
        Assert.NotNull(redeem);
        Assert.False(string.IsNullOrWhiteSpace(redeem!.DeviceId));
        Assert.False(string.IsNullOrWhiteSpace(redeem.AccessToken));

        // Device must now appear in the admin's device list.
        using var listReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Devices.List));
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var listResp = await fixture.Client.SendAsync(listReq);
        listResp.EnsureSuccessStatusCode();
        var devices = await listResp.Content.ReadFromJsonAsync<List<DeviceSummary>>();
        Assert.Contains(devices!, d => d.Id == redeem.DeviceId && d.Platform == "android" && !d.IsRevoked);
    }

    [Fact]
    public async Task PairingRedeemWithInvalidCodeReturns400()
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

        using var redeemReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Pairing.Redeem))
        { Content = JsonContent.Create(new PairingRedeemRequest("INVALID-CODE", "dev", "android", "pk")) };
        using var redeemResp = await fixture.Client.SendAsync(redeemReq);
        Assert.Equal(HttpStatusCode.BadRequest, redeemResp.StatusCode);
    }

    [Fact]
    public async Task PairingRedeemWithUsedCodeReturns400()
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

        using var keyReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Pairing.Create))
        { Content = JsonContent.Create(new PairingKeyCreateRequest(null, 5)) };
        keyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var keyResp = await fixture.Client.SendAsync(keyReq);
        var key = await keyResp.Content.ReadFromJsonAsync<PairingKeyCreateResponse>();

        // First redeem succeeds.
        using (var r1 = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Pairing.Redeem),
            new PairingRedeemRequest(key!.Code, "dev1", "android", "pk1")))
        {
            r1.EnsureSuccessStatusCode();
        }

        // Second redeem with the same code must be rejected.
        using var r2 = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Pairing.Redeem),
            new PairingRedeemRequest(key.Code, "dev2", "android", "pk2"));
        Assert.Equal(HttpStatusCode.BadRequest, r2.StatusCode);
    }

    [Fact]
    public async Task PairingKeyCreateUnauthenticatedReturns401()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);

        using var keyReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Pairing.Create))
        { Content = JsonContent.Create(new PairingKeyCreateRequest(null, 5)) };
        using var keyResp = await fixture.Client.SendAsync(keyReq);
        Assert.Equal(HttpStatusCode.Unauthorized, keyResp.StatusCode);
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
