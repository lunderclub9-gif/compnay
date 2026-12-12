using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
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

public sealed class RecordEndpointTests
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task ContractTaskAndDocumentRoundTrip()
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

        // Contract.
        using var contractReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Contracts.Create))
        { Content = JsonContent.Create(new ContractCreateRequest("REF-1", "Contrat test", "A & B", null, null, null, null)) };
        contractReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var contractResp = await fixture.Client.SendAsync(contractReq);
        contractResp.EnsureSuccessStatusCode();
        var contract = await contractResp.Content.ReadFromJsonAsync<ContractDto>();
        Assert.Equal("REF-1", contract!.Reference);

        // Task.
        using var taskReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Tasks.Create))
        { Content = JsonContent.Create(new TaskCreateRequest("Tâche test", "desc", null, null, 1)) };
        taskReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var taskResp = await fixture.Client.SendAsync(taskReq);
        taskResp.EnsureSuccessStatusCode();
        var task = await taskResp.Content.ReadFromJsonAsync<TaskDto>();
        Assert.Equal("todo", task!.Status);

        // Document + version upload.
        using var docReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Create))
        { Content = JsonContent.Create(new DocumentCreateRequest("Doc test", "desc", "text/plain", null)) };
        docReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var docResp = await fixture.Client.SendAsync(docReq);
        docResp.EnsureSuccessStatusCode();
        var doc = await docResp.Content.ReadFromJsonAsync<DocumentDto>();
        Assert.NotNull(doc);

        var payload = Encoding.UTF8.GetBytes("contenu secret");
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(payload);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        content.Add(fileContent, "file", "test.txt");

        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Versions(doc!.Id)))
        { Content = content };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var uploadResp = await fixture.Client.SendAsync(uploadReq);
        uploadResp.EnsureSuccessStatusCode();
        var version = await uploadResp.Content.ReadFromJsonAsync<DocumentVersionDto>();
        Assert.Equal(payload.Length, version!.SizeBytes);

        // Download.
        using var downloadReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Documents.Blob(doc.Id)));
        downloadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var downloadResp = await fixture.Client.SendAsync(downloadReq);
        downloadResp.EnsureSuccessStatusCode();
        var downloaded = await downloadResp.Content.ReadAsByteArrayAsync();
        Assert.Equal(payload, downloaded);
    }

    [Fact]
    public async Task DocumentTrashAndRestoreRoundTrip()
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

        using var docReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Create))
        { Content = JsonContent.Create(new DocumentCreateRequest("Doc corbeille", "desc", "text/plain", null)) };
        docReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var docResp = await fixture.Client.SendAsync(docReq);
        docResp.EnsureSuccessStatusCode();
        var doc = await docResp.Content.ReadFromJsonAsync<DocumentDto>();
        Assert.NotNull(doc);

        using var trashReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Get(doc!.Id) + "/trash"));
        trashReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var trashResp = await fixture.Client.SendAsync(trashReq);
        trashResp.EnsureSuccessStatusCode();

        using var listTrashReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Documents.List.Replace("/documents", "/documents/trash")));
        listTrashReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var listTrashResp = await fixture.Client.SendAsync(listTrashReq);
        listTrashResp.EnsureSuccessStatusCode();
        var trashed = await listTrashResp.Content.ReadFromJsonAsync<List<DocumentDto>>();
        Assert.Contains(trashed!, d => d.Id == doc.Id);

        using var restoreReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Restore(doc.Id)));
        restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var restoreResp = await fixture.Client.SendAsync(restoreReq);
        restoreResp.EnsureSuccessStatusCode();

        using var listDocsReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Documents.List));
        listDocsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var listDocsResp = await fixture.Client.SendAsync(listDocsReq);
        listDocsResp.EnsureSuccessStatusCode();
        var docs = await listDocsResp.Content.ReadFromJsonAsync<List<DocumentDto>>();
        Assert.Contains(docs!, d => d.Id == doc.Id);
    }

    [Fact]
    public async Task RestoreDocumentRejectsNonTrashedAndUnauthenticated()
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

        // Create a document (not trashed).
        using var docReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Create))
        { Content = JsonContent.Create(new DocumentCreateRequest("Doc actif", "desc", "text/plain", null)) };
        docReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var docResp = await fixture.Client.SendAsync(docReq);
        docResp.EnsureSuccessStatusCode();
        var doc = await docResp.Content.ReadFromJsonAsync<DocumentDto>();
        Assert.NotNull(doc);

        // Restore on a non-trashed document must fail (404).
        using var restoreReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Restore(doc!.Id)));
        restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var restoreResp = await fixture.Client.SendAsync(restoreReq);
        Assert.Equal(HttpStatusCode.NotFound, restoreResp.StatusCode);

        // Restore without authentication must fail (401).
        using var unauthReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Restore(doc.Id)));
        using var unauthResp = await fixture.Client.SendAsync(unauthReq);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);
    }

    private sealed class ServiceFixture : IAsyncDisposable
    {
        private readonly ServiceRuntime _runtime;
        private ServiceFixture(ServiceRuntime runtime) => _runtime = runtime;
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
                Paths = paths,
                Protector = protector,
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