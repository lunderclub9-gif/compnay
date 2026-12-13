using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using CompanyGuard.Contracts;

namespace CompanyGuard.OfflineSync;

/// <summary>
/// Production push channel for the durable outbox. The desktop application uses this class, so an
/// integration test that drives it exercises the same transport as the shipped client.
/// A 401 triggers one refresh and one retry; a failed refresh returns null, which keeps the queue.
/// </summary>
public sealed class HttpSyncPushClient : ISyncPushClient
{
    private readonly HttpClient _http;
    private readonly Func<string?> _accessToken;
    private readonly Func<string?> _deviceId;
    private readonly Func<CancellationToken, Task<bool>>? _refresh;

    public HttpSyncPushClient(
        HttpClient http,
        Func<string?> accessToken,
        Func<string?> deviceId,
        Func<CancellationToken, Task<bool>>? refresh = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _accessToken = accessToken ?? throw new ArgumentNullException(nameof(accessToken));
        _deviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _refresh = refresh;
    }

    public async Task<SyncPushResponse?> PushAsync(IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken = default)
    {
        var url = ApiRoutes.Sync.Push;
        var deviceId = _deviceId();
        if (!string.IsNullOrWhiteSpace(deviceId)) url += "?deviceId=" + Uri.EscapeDataString(deviceId);

        using var response = await SendAsync(url, operations, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<SyncPushResponse>(cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(string url, IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken)
    {
        var response = await SendOnceAsync(url, operations, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Unauthorized || _refresh is null) return response;
        response.Dispose();
        if (!await _refresh(cancellationToken).ConfigureAwait(false)) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        return await SendOnceAsync(url, operations, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(string url, IReadOnlyList<SyncPushOperation> operations, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new SyncPushRequest(operations)),
        };
        var token = _accessToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }
        return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
