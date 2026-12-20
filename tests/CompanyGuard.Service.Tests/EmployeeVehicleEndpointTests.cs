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

public sealed class EmployeeVehicleEndpointTests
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

    [Fact]
    public async Task EmployeeCrudRoundTrip()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            // Create
            using var createReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Employees.Create))
            { Content = JsonContent.Create(new EmployeeCreateRequest("Alice", "Martin", "alice@example.com", "Dev", "IT")) };
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var createResp = await fixture.Client.SendAsync(createReq);
            createResp.EnsureSuccessStatusCode();
            var created = await createResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.NotNull(created);
            Assert.Equal("Alice", created!.FirstName);
            Assert.True(created.IsActive);

            // Get
            using var getReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Employees.Get(created.Id)));
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var getResp = await fixture.Client.SendAsync(getReq);
            getResp.EnsureSuccessStatusCode();
            var fetched = await getResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.Equal(created.Id, fetched!.Id);

            // Update
            using var updateReq = new HttpRequestMessage(HttpMethod.Put, fixture.Url(ApiRoutes.Employees.Update(created.Id)))
            { Content = JsonContent.Create(new EmployeeUpdateRequest("Alice", "Martin", "alice2@example.com", "Lead", "IT", true)) };
            updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var updateResp = await fixture.Client.SendAsync(updateReq);
            updateResp.EnsureSuccessStatusCode();
            var updated = await updateResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.Equal("alice2@example.com", updated!.Email);
            Assert.Equal("Lead", updated.JobTitle);

            // Deactivate
            using var deactReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Employees.Deactivate(created.Id)));
            deactReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var deactResp = await fixture.Client.SendAsync(deactReq);
            deactResp.EnsureSuccessStatusCode();
            var deactivated = await deactResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.False(deactivated!.IsActive);

            // Reactivate
            using var reactReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Employees.Reactivate(created.Id)));
            reactReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var reactResp = await fixture.Client.SendAsync(reactReq);
            reactResp.EnsureSuccessStatusCode();
            var reactivated = await reactResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.True(reactivated!.IsActive);

            // Search
            using var searchReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Employees.Search() + "?q=Alice"));
            searchReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var searchResp = await fixture.Client.SendAsync(searchReq);
            searchResp.EnsureSuccessStatusCode();
            var searchResults = await searchResp.Content.ReadFromJsonAsync<List<EmployeeDto>>();
            Assert.Contains(searchResults!, e => e.Id == created.Id);

            // List
            using var listReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Employees.List));
            listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var listResp = await fixture.Client.SendAsync(listReq);
            listResp.EnsureSuccessStatusCode();
            var list = await listResp.Content.ReadFromJsonAsync<List<EmployeeDto>>();
            Assert.Contains(list!, e => e.Id == created.Id);

            // Delete
            using var deleteReq = new HttpRequestMessage(HttpMethod.Delete, fixture.Url(ApiRoutes.Employees.Delete(created.Id)));
            deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var deleteResp = await fixture.Client.SendAsync(deleteReq);
            Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

            // Deleted employee no longer appears in list.
            using var listAfterReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Employees.List));
            listAfterReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var listAfterResp = await fixture.Client.SendAsync(listAfterReq);
            listAfterResp.EnsureSuccessStatusCode();
            var listAfter = await listAfterResp.Content.ReadFromJsonAsync<List<EmployeeDto>>();
            Assert.DoesNotContain(listAfter!, e => e.Id == created.Id);
        }
    }

    [Fact]
    public async Task VehicleCrudAndMaintenanceRoundTrip()
    {
        var (fixture, login) = await StartAsync();
        await using (fixture)
        {
            // Create vehicle
            using var createReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Vehicles.Create))
            { Content = JsonContent.Create(new VehicleCreateRequest("Truck", "desc", "truck", "ABC-123", null, null, null, 1000, "ID1", null)) };
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var createResp = await fixture.Client.SendAsync(createReq);
            createResp.EnsureSuccessStatusCode();
            var created = await createResp.Content.ReadFromJsonAsync<VehicleDto>();
            Assert.NotNull(created);
            Assert.Equal("Truck", created!.Name);

            // Get
            using var getReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Vehicles.Get(created.Id)));
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var getResp = await fixture.Client.SendAsync(getReq);
            getResp.EnsureSuccessStatusCode();

            // Update
            using var updateReq = new HttpRequestMessage(HttpMethod.Put, fixture.Url(ApiRoutes.Vehicles.Update(created.Id)))
            { Content = JsonContent.Create(new VehicleUpdateRequest("Truck2", "desc2", "truck", "ABC-123", null, null, null, 2000, "ID1", null, "active")) };
            updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var updateResp = await fixture.Client.SendAsync(updateReq);
            updateResp.EnsureSuccessStatusCode();
            var updated = await updateResp.Content.ReadFromJsonAsync<VehicleDto>();
            Assert.Equal("Truck2", updated!.Name);
            Assert.Equal(2000, updated.Mileage);

            // List
            using var listReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Vehicles.List));
            listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var listResp = await fixture.Client.SendAsync(listReq);
            listResp.EnsureSuccessStatusCode();
            var list = await listResp.Content.ReadFromJsonAsync<List<VehicleDto>>();
            Assert.Contains(list!, v => v.Id == created.Id);

            // Add maintenance
            using var maintReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Vehicles.Maintenance(created.Id)))
            { Content = JsonContent.Create(new MaintenanceCreateRequest(DateTimeOffset.UtcNow, "Oil change", null, null)) };
            maintReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var maintResp = await fixture.Client.SendAsync(maintReq);
            maintResp.EnsureSuccessStatusCode();
            var maint = await maintResp.Content.ReadFromJsonAsync<MaintenanceDto>();
            Assert.NotNull(maint);

            // List maintenance
            using var maintListReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Vehicles.Maintenance(created.Id)));
            maintListReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var maintListResp = await fixture.Client.SendAsync(maintListReq);
            maintListResp.EnsureSuccessStatusCode();
            var maintList = await maintListResp.Content.ReadFromJsonAsync<List<MaintenanceDto>>();
            Assert.Single(maintList!);

            // Delete
            using var deleteReq = new HttpRequestMessage(HttpMethod.Delete, fixture.Url(ApiRoutes.Vehicles.Delete(created.Id)));
            deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            using var deleteResp = await fixture.Client.SendAsync(deleteReq);
            Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);
        }
    }

    [Fact]
    public async Task EmployeeUnauthenticatedReturns401()
    {
        var (fixture, _) = await StartAsync();
        await using (fixture)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Employees.List));
            using var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }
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
