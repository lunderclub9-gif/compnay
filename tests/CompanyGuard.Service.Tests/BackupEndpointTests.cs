using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IO.Compression;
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

public sealed class BackupEndpointTests
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task BackupRunVerifyRestoreRoundTrip()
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

        // Run encrypted backup.
        using var runReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Run))
        { Content = JsonContent.Create(new BackupRunRequest("secret-pass", "local", "daily")) };
        runReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var runResp = await fixture.Client.SendAsync(runReq);
        runResp.EnsureSuccessStatusCode();
        var run = await runResp.Content.ReadFromJsonAsync<BackupRunResponse>();
        Assert.NotNull(run);
        Assert.True(run!.Encrypted);

        // Verify.
        using var verifyReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Verify))
        { Content = JsonContent.Create(new BackupVerifyRequest(run.Id, "secret-pass")) };
        verifyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var verifyResp = await fixture.Client.SendAsync(verifyReq);
        verifyResp.EnsureSuccessStatusCode();
        var verify = await verifyResp.Content.ReadFromJsonAsync<BackupVerifyResponse>();
        Assert.True(verify!.IntegrityOk);
        Assert.True(verify.DecryptionOk);

        // Restore to staging.
        using var restoreReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Restore))
        { Content = JsonContent.Create(new BackupRestoreRequest(run.Id, "secret-pass", null)) };
        restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var restoreResp = await fixture.Client.SendAsync(restoreReq);
        restoreResp.EnsureSuccessStatusCode();
        var restore = await restoreResp.Content.ReadFromJsonAsync<BackupRestoreResponse>();
        Assert.True(restore!.Restored);
        Assert.True(Directory.Exists(restore.TargetDirectory));
    }

    [Fact]
    public async Task BackupListReturnsCreatedBackup()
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

        using var runReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Run))
        { Content = JsonContent.Create(new BackupRunRequest(null, "local", "daily")) };
        runReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var runResp = await fixture.Client.SendAsync(runReq);
        runResp.EnsureSuccessStatusCode();

        using var listReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Backup.List));
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var listResp = await fixture.Client.SendAsync(listReq);
        listResp.EnsureSuccessStatusCode();
        var list = await listResp.Content.ReadFromJsonAsync<List<BackupListItem>>();
        Assert.NotNull(list);
        Assert.Single(list!);
    }

    [Fact]
    public async Task BackupIncludesDocumentAttachments()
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

        // Create a document with an uploaded version (attachment).
        using var docReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Create))
        { Content = JsonContent.Create(new DocumentCreateRequest("Doc attach", "desc", "text/plain", null)) };
        docReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var docResp = await fixture.Client.SendAsync(docReq);
        docResp.EnsureSuccessStatusCode();
        var doc = await docResp.Content.ReadFromJsonAsync<DocumentDto>();

        var payload = System.Text.Encoding.UTF8.GetBytes("attachment content");
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(payload);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        content.Add(fileContent, "file", "attach.txt");
        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Documents.Versions(doc!.Id))) { Content = content };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var uploadResp = await fixture.Client.SendAsync(uploadReq);
        uploadResp.EnsureSuccessStatusCode();

        // Run backup.
        using var runReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Run))
        { Content = JsonContent.Create(new BackupRunRequest(null, "local", "daily")) };
        runReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var runResp = await fixture.Client.SendAsync(runReq);
        runResp.EnsureSuccessStatusCode();
        var run = await runResp.Content.ReadFromJsonAsync<BackupRunResponse>();
        Assert.NotNull(run);

        // Verify the backup zip contains blob files.
        var backupFile = System.IO.Directory.GetFiles(fixture.Paths.BackupDirectory).First(f => f.Contains(run.Id));
        using var zip2 = ZipFile.OpenRead(backupFile);
        Assert.Contains(zip2.Entries, e => e.FullName.StartsWith("blobs/"));
        Assert.Contains(zip2.Entries, e => e.FullName == "companyguard.db");
    }

    [Fact]
    public async Task CorruptedBackupIsRejectedOnVerifyAndRestore()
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

        using var runReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Run))
        { Content = JsonContent.Create(new BackupRunRequest(null, "local", "daily")) };
        runReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var runResp = await fixture.Client.SendAsync(runReq);
        runResp.EnsureSuccessStatusCode();
        var run = await runResp.Content.ReadFromJsonAsync<BackupRunResponse>();

        // Corrupt the backup file bytes.
        var backupFile = System.IO.Directory.GetFiles(fixture.Paths.BackupDirectory).First(f => f.Contains(run!.Id));
        var bytes = System.IO.File.ReadAllBytes(backupFile);
        bytes[bytes.Length / 2] ^= 0xFF;
        System.IO.File.WriteAllBytes(backupFile, bytes);

        // Verify should report integrity failure.
        using var verifyReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Verify))
        { Content = JsonContent.Create(new BackupVerifyRequest(run!.Id, null)) };
        verifyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var verifyResp = await fixture.Client.SendAsync(verifyReq);
        verifyResp.EnsureSuccessStatusCode();
        var verify = await verifyResp.Content.ReadFromJsonAsync<BackupVerifyResponse>();
        Assert.False(verify!.IntegrityOk);

        // Restore should reject (400).
        using var restoreReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Backup.Restore))
        { Content = JsonContent.Create(new BackupRestoreRequest(run.Id, null, null)) };
        restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var restoreResp = await fixture.Client.SendAsync(restoreReq);
        Assert.Equal(HttpStatusCode.BadRequest, restoreResp.StatusCode);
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