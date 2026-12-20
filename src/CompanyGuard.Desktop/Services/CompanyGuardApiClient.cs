using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CompanyGuard.Contracts;
using CompanyGuard.OfflineSync;

namespace CompanyGuard.Desktop.Services;

public sealed class CompanyGuardApiClient : IDisposable, ISyncPushClient
{
    private readonly HttpClient _http;
    private string? _token;
    private string? _refreshToken;

    public CompanyGuardApiClient(HttpClient http)
    {
        _http = http;
    }

    public void SetToken(string? token) => _token = token;

    public void SetRefreshToken(string? token) => _refreshToken = token;

    public string? Token => _token;

    public string? RefreshToken => _refreshToken;

    /// <summary>Device identifier issued at login, sent with every sync call.</summary>
    public string? DeviceId { get; private set; }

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
        if (login is not null)
        {
            _token = login.AccessToken;
            _refreshToken = login.RefreshToken;
            DeviceId = login.DeviceId;
        }
        return login;
    }

    public async Task<RefreshResponse?> RefreshAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_refreshToken)) return null;
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Auth.Refresh)
        {
            Content = JsonContent.Create(new RefreshRequest(_refreshToken)),
        };
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        var refresh = await resp.Content.ReadFromJsonAsync<RefreshResponse>(ct);
        if (refresh is not null)
        {
            _token = refresh.AccessToken;
            _refreshToken = refresh.RefreshToken;
        }
        return refresh;
    }

    public async Task<bool> LogoutAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_refreshToken))
        {
            _token = null;
            _refreshToken = null;
            return true;
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Auth.Logout)
        {
            Content = JsonContent.Create(new LogoutRequest(_refreshToken)),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        _token = null;
        _refreshToken = null;
        return resp.IsSuccessStatusCode;
    }

    /// <summary>
    /// Pulls server changes since the given sequence. A 401 triggers one refresh and one retry;
    /// a failed refresh returns null so the caller can ask the user to sign in again.
    /// </summary>
    public async Task<SyncPullResponse?> PullSyncAsync(long since, CancellationToken ct = default)
    {
        var url = ApiRoutes.Sync.Pull + "?since=" + since.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(DeviceId)) url += "&deviceId=" + Uri.EscapeDataString(DeviceId);

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            resp.Dispose();
            if (await RefreshAsync(ct) is null) return null;
            using var retry = new HttpRequestMessage(HttpMethod.Get, url);
            AddAuth(retry);
            resp = await _http.SendAsync(retry, ct);
        }
        if (!resp.IsSuccessStatusCode) { resp.Dispose(); return null; }
        using (resp)
        {
            return await resp.Content.ReadFromJsonAsync<SyncPullResponse>(ct);
        }
    }

    /// <summary>Pushes local operations. Idempotency keys make a retry safe after a timeout.</summary>
    public async Task<SyncPushResponse?> PushSyncAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken ct = default)
    {
        var url = ApiRoutes.Sync.Push;
        if (!string.IsNullOrWhiteSpace(DeviceId)) url += "?deviceId=" + Uri.EscapeDataString(DeviceId);

        async Task<HttpResponseMessage> SendAsync()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new SyncPushRequest(operations)) };
            AddAuth(req);
            return await _http.SendAsync(req, ct);
        }

        var resp = await SendAsync();
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            resp.Dispose();
            if (await RefreshAsync(ct) is null) return null;
            resp = await SendAsync();
        }
        if (!resp.IsSuccessStatusCode) { resp.Dispose(); return null; }
        using (resp)
        {
            return await resp.Content.ReadFromJsonAsync<SyncPushResponse>(ct);
        }
    }

    /// <summary>Push channel used by the durable offline outbox.</summary>
    public Task<SyncPushResponse?> PushAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken = default)
        => PushSyncAsync(operations, cancellationToken);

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

    public async Task<IReadOnlyList<EmployeeDto>> ListEmployeesAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Employees.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<EmployeeDto>();
        return await resp.Content.ReadFromJsonAsync<List<EmployeeDto>>(ct) ?? new List<EmployeeDto>();
    }

    public async Task<EmployeeDto?> CreateEmployeeAsync(EmployeeCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Employees.Create)
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<EmployeeDto>(ct);
    }

    public async Task<EmployeeDto?> UpdateEmployeeAsync(string id, EmployeeUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Employees.Update(id))
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<EmployeeDto>(ct);
    }

    public async Task<bool> DeactivateEmployeeAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Employees.Deactivate(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> ReactivateEmployeeAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Employees.Reactivate(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteEmployeeAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Employees.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<IReadOnlyList<VehicleDto>> ListVehiclesAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Vehicles.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<VehicleDto>();
        return await resp.Content.ReadFromJsonAsync<List<VehicleDto>>(ct) ?? new List<VehicleDto>();
    }

    public async Task<VehicleDto?> UpdateVehicleAsync(string id, VehicleUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Vehicles.Update(id))
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<VehicleDto>(ct);
    }

    public async Task<bool> DeleteVehicleAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Vehicles.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<IReadOnlyList<MaintenanceDto>> ListVehicleMaintenanceAsync(string vehicleId, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Vehicles.Maintenance(vehicleId));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<MaintenanceDto>();
        return await resp.Content.ReadFromJsonAsync<List<MaintenanceDto>>(ct) ?? new List<MaintenanceDto>();
    }

    public async Task<VehicleDto?> CreateVehicleAsync(VehicleCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Vehicles.Create)
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<VehicleDto>(ct);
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

    public async Task<MeResponse?> MeAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Auth.Me);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<MeResponse>(ct);
    }

    public async Task<IReadOnlyList<ReminderDto>> ListRemindersAsync(DateTimeOffset? from = null, DateTimeOffset? to = null, CancellationToken ct = default)
    {
        var url = ApiRoutes.Reminders.List;
        var qs = new List<string>();
        if (from.HasValue) qs.Add("from=" + Uri.EscapeDataString(from.Value.ToString("O")));
        if (to.HasValue) qs.Add("to=" + Uri.EscapeDataString(to.Value.ToString("O")));
        if (qs.Count > 0) url += "?" + string.Join("&", qs);
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<ReminderDto>();
        return await resp.Content.ReadFromJsonAsync<List<ReminderDto>>(ct) ?? new List<ReminderDto>();
    }

    public async Task<ReminderDto?> CreateReminderAsync(ReminderCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Reminders.Create)
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<ReminderDto?> GetReminderAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Reminders.Get(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<ReminderDto?> UpdateReminderAsync(string id, ReminderUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Reminders.Update(id))
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<bool> DeleteReminderAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Reminders.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<ReminderDto?> CompleteReminderAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Reminders.Complete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<ReminderDto?> SnoozeReminderAsync(string id, SnoozeRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Reminders.Snooze(id))
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<ReminderDto?> PostponeReminderAsync(string id, PostponeRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Reminders.Postpone(id))
        {
            Content = JsonContent.Create(request),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ReminderDto>(ct);
    }

    public async Task<TaskDto?> CreateTaskAsync(TaskCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Tasks.Create) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<TaskDto>(ct);
    }

    public async Task<TaskDto?> GetTaskAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Tasks.Get(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<TaskDto>(ct);
    }

    public async Task<TaskDto?> UpdateTaskAsync(string id, TaskUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Tasks.Update(id)) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<TaskDto>(ct);
    }

    public async Task<bool> DeleteTaskAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Tasks.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<TaskDto?> CompleteTaskAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Tasks.Complete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<TaskDto>(ct);
    }

    public async Task<ContractDto?> CreateContractAsync(ContractCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Contracts.Create) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ContractDto>(ct);
    }

    public async Task<ContractDto?> GetContractAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Contracts.Get(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ContractDto>(ct);
    }

    public async Task<ContractDto?> UpdateContractAsync(string id, ContractUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Contracts.Update(id)) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ContractDto>(ct);
    }

    public async Task<bool> DeleteContractAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Contracts.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<ContractDto?> RenewContractAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Contracts.Renew(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<ContractDto>(ct);
    }

    public async Task<DocumentDto?> CreateDocumentAsync(DocumentCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.Create) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<DocumentDto>(ct);
    }

    public async Task<DocumentDto?> GetDocumentAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Documents.Get(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<DocumentDto>(ct);
    }

    public async Task<DocumentDto?> UpdateDocumentAsync(string id, DocumentUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Documents.Update(id)) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<DocumentDto>(ct);
    }

    public async Task<bool> DeleteDocumentAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Documents.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> TrashDocumentAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.Get(id) + "/trash");
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> PurgeTrashedDocumentsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.List + "/purge");
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> RestoreDocumentAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.Restore(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<DocumentVersionDto?> UploadDocumentVersionAsync(string id, string fileName, string? mimeType, byte[] content, CancellationToken ct = default)
    {
        using var stream = new MemoryStream(content);
        return await UploadDocumentVersionAsync(id, fileName, mimeType, stream, ct);
    }

    public async Task<DocumentVersionDto?> UploadDocumentVersionAsync(string id, string fileName, string? mimeType, Stream content, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(content);
        if (!string.IsNullOrWhiteSpace(mimeType)) fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mimeType);
        form.Add(fileContent, "file", fileName);
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.Versions(id)) { Content = form };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<DocumentVersionDto>(ct);
    }

    public async Task<List<DocumentVersionDto>?> ListDocumentVersionsAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Documents.Versions(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<List<DocumentVersionDto>>(ct);
    }

    public async Task<byte[]?> DownloadDocumentBlobAsync(string id, string? versionId = null, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        if (!await DownloadDocumentBlobToFileAsync(id, ms, versionId, ct)) return null;
        return ms.ToArray();
    }

    public async Task<bool> DownloadDocumentBlobToFileAsync(string id, Stream destination, string? versionId = null, CancellationToken ct = default)
    {
        var url = ApiRoutes.Documents.Blob(id);
        if (!string.IsNullOrWhiteSpace(versionId)) url += "?versionId=" + Uri.EscapeDataString(versionId);
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        AddAuth(req);
        var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode) return false;
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await src.CopyToAsync(destination, ct);
        return true;
    }

    public async Task<IReadOnlyList<AssetDto>> ListAssetsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Assets.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<AssetDto>();
        return await resp.Content.ReadFromJsonAsync<List<AssetDto>>(ct) ?? new List<AssetDto>();
    }

    public async Task<AssetDto?> CreateAssetAsync(AssetCreateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Assets.Create) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<AssetDto>(ct);
    }

    public async Task<AssetDto?> GetAssetAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Assets.Get(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<AssetDto>(ct);
    }

    public async Task<AssetDto?> UpdateAssetAsync(string id, AssetUpdateRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.Assets.Update(id)) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<AssetDto>(ct);
    }

    public async Task<bool> DeleteAssetAsync(string id, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Assets.Delete(id));
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<BackupVerifyResponse?> VerifyBackupAsync(BackupVerifyRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Backup.Verify) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<BackupVerifyResponse>(ct);
    }

    public async Task<BackupRestoreResponse?> RestoreBackupAsync(BackupRestoreRequest request, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Backup.Restore) { Content = JsonContent.Create(request) };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<BackupRestoreResponse>(ct);
    }

    public async Task<BackupPruneResponse?> PruneBackupsAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Backup.Prune);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadFromJsonAsync<BackupPruneResponse>(ct);
    }

    public async Task<IReadOnlyList<DeviceSummary>> ListDevicesAsync(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Devices.List);
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return Array.Empty<DeviceSummary>();
        return await resp.Content.ReadFromJsonAsync<List<DeviceSummary>>(ct) ?? new List<DeviceSummary>();
    }

    public async Task<bool> RevokeDeviceAsync(string id, string reason, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, ApiRoutes.Devices.Revoke(id))
        {
            Content = JsonContent.Create(new DeviceRevokeRequest(reason)),
        };
        AddAuth(req);
        var resp = await _http.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public void Dispose() => _http.Dispose();
}
