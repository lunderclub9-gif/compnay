using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CompanyGuard.Contracts;

namespace CompanyGuard.Desktop.Services;

public sealed class CompanyGuardApiClient : IDisposable
{
    private readonly HttpClient _http;
    private string? _token;

    public CompanyGuardApiClient(HttpClient http)
    {
        _http = http;
    }

    public void SetToken(string? token) => _token = token;

    public string? Token => _token;

    private void AddAuth(HttpRequestMessage req)
    {
        if (!string.IsNullOrWhiteSpace(_token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
    }

    public async Task<LoginResponse?> LoginAsync(string userName, string password, CancellationToken ct = default)
    {
        var resp = await _http.PostAsJsonAsync(ApiRoutes.Auth.Login, new LoginRequest(userName, password), ct);
        if (!resp.IsSuccessStatusCode) return null;
        var login = await resp.Content.ReadFromJsonAsync<LoginResponse>(ct);
        if (login is not null) _token = login.AccessToken;
        return login;
    }

    public async Task<IReadOnlyList<ContractDto>> ListContractsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Contracts.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<ContractDto>();
        return await resp.Content.ReadFromJsonAsync<List<ContractDto>>(ct) ?? new List<ContractDto>();
    }

    public async Task<IReadOnlyList<TaskDto>> ListTasksAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Tasks.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<TaskDto>();
        return await resp.Content.ReadFromJsonAsync<List<TaskDto>>(ct) ?? new List<TaskDto>();
    }

    public async Task<IReadOnlyList<DocumentDto>> ListDocumentsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Documents.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<DocumentDto>();
        return await resp.Content.ReadFromJsonAsync<List<DocumentDto>>(ct) ?? new List<DocumentDto>();
    }

    public async Task<IReadOnlyList<DocumentDto>> ListTrashedDocumentsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Documents.List.Replace("/documents", "/documents/trash"));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<DocumentDto>();
        return await resp.Content.ReadFromJsonAsync<List<DocumentDto>>(ct) ?? new List<DocumentDto>();
    }

    public async Task<IReadOnlyList<AssetDto>> ListAssetsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Assets.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<AssetDto>();
        return await resp.Content.ReadFromJsonAsync<List<AssetDto>>(ct) ?? new List<AssetDto>();
    }

    public async Task<object?> SearchAsync(string q, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Search.Query + "?q=" + Uri.EscapeDataString(q));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<object>(ct);
    }

    public async Task<IReadOnlyList<BackupListItem>> ListBackupsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Backup.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<BackupListItem>();
        return await resp.Content.ReadFromJsonAsync<List<BackupListItem>>(ct) ?? new List<BackupListItem>();
    }

    public async Task<BackupRunResponse?> RunBackupAsync(string? passphrase, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Backup.Run)
        {
            Content = JsonContent.Create(new BackupRunRequest(passphrase, "local", "daily")),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<BackupRunResponse>(ct);
    }

    public void Dispose() => _http.Dispose();
}
