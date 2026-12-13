using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CompanyGuard.Contracts;

namespace CompanyGuard.OfflineSync;

/// <summary>Transport used to list and upload document versions. The desktop app and the tests use the same implementation.</summary>
public interface IPendingUploadClient
{
    Task<IReadOnlyList<DocumentVersionDto>?> ListVersionsAsync(string documentId, CancellationToken cancellationToken = default);

    Task<DocumentVersionDto?> UploadAsync(
        string documentId,
        string fileName,
        string? mimeType,
        Stream content,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Sends document versions that were saved locally while the service was unreachable.
///
/// An item is removed only after the server accepted it, or after its SHA-256 is found among the
/// server versions. That second check makes a retry after an unclear outcome safe: it cannot
/// create a second copy of the same file. A failure keeps the item for the next drain.
/// </summary>
public sealed class PendingUploadDrainer
{
    private readonly IPendingUploadClient _client;
    private readonly PendingUploadStore _store;

    public PendingUploadDrainer(IPendingUploadClient client, PendingUploadStore store)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<PendingUploadDrainResult> DrainAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PendingUploadItem> items;
        try
        {
            items = await _store.ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new PendingUploadDrainResult(0, 0, 0, 0, "Téléversements en attente illisibles.");
        }

        var uploaded = 0;
        var alreadyPresent = 0;
        var failed = 0;
        foreach (var item in items)
        {
            var outcome = await DrainOneAsync(item, cancellationToken).ConfigureAwait(false);
            switch (outcome)
            {
                case UploadOutcome.Uploaded: uploaded++; break;
                case UploadOutcome.AlreadyPresent: alreadyPresent++; break;
                case UploadOutcome.Failed: failed++; break;
            }
        }

        var remaining = await CountRemainingAsync(cancellationToken).ConfigureAwait(false);
        string? message = failed > 0
            ? $"Téléversement en attente : {remaining} fichier(s) seront renvoyés quand le serveur répondra."
            : null;
        return new PendingUploadDrainResult(uploaded, alreadyPresent, failed, remaining, message);
    }

    private async Task<UploadOutcome> DrainOneAsync(PendingUploadItem item, CancellationToken cancellationToken)
    {
        try
        {
            var versions = await _client.ListVersionsAsync(item.DocumentId, cancellationToken).ConfigureAwait(false);
            if (versions is null) return UploadOutcome.Failed;

            if (versions.Any(v => string.Equals(v.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)))
            {
                // The upload reached the server before the response was lost.
                await _store.RemoveAsync(item.Id, cancellationToken).ConfigureAwait(false);
                return UploadOutcome.AlreadyPresent;
            }

            if (!File.Exists(item.StoredPath)) return UploadOutcome.Failed;

            await using var stream = new FileStream(item.StoredPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
            var version = await _client.UploadAsync(item.DocumentId, item.FileName, item.MimeType, stream, cancellationToken).ConfigureAwait(false);
            if (version is null) return UploadOutcome.Failed;

            await _store.RemoveAsync(item.Id, cancellationToken).ConfigureAwait(false);
            return UploadOutcome.Uploaded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return UploadOutcome.Failed;
        }
    }

    private async Task<int> CountRemainingAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await _store.ListAsync(cancellationToken).ConfigureAwait(false)).Count;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return 0;
        }
    }

    private enum UploadOutcome
    {
        Uploaded,
        AlreadyPresent,
        Failed,
    }
}

public sealed record PendingUploadDrainResult(
    int Uploaded,
    int AlreadyPresent,
    int Failed,
    int Remaining,
    string? Message);

/// <summary>HTTP transport for the pending uploads. Shared by the desktop app and the integration tests.</summary>
public sealed class HttpPendingUploadClient : IPendingUploadClient
{
    private readonly HttpClient _http;
    private readonly Func<string?> _accessToken;
    private readonly Func<CancellationToken, Task<bool>>? _refresh;

    public HttpPendingUploadClient(
        HttpClient http,
        Func<string?> accessToken,
        Func<CancellationToken, Task<bool>>? refresh = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _accessToken = accessToken ?? throw new ArgumentNullException(nameof(accessToken));
        _refresh = refresh;
    }

    public async Task<IReadOnlyList<DocumentVersionDto>?> ListVersionsAsync(string documentId, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Documents.Versions(documentId)),
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<List<DocumentVersionDto>>(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DocumentVersionDto?> UploadAsync(
        string documentId,
        string fileName,
        string? mimeType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(() =>
        {
            var form = new MultipartFormDataContent();
            var file = new StreamContent(content);
            if (!string.IsNullOrWhiteSpace(mimeType)) file.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            form.Add(file, "file", fileName);
            return new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Documents.Versions(documentId)) { Content = form };
        }, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<DocumentVersionDto>(cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> build, CancellationToken cancellationToken)
    {
        var response = await SendOnceAsync(build, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Unauthorized || _refresh is null) return response;
        response.Dispose();
        if (!await _refresh(cancellationToken).ConfigureAwait(false)) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        return await SendOnceAsync(build, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(Func<HttpRequestMessage> build, CancellationToken cancellationToken)
    {
        using var request = build();
        var token = _accessToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
