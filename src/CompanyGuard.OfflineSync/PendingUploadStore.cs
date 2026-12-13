using System.Security.Cryptography;
using System.Text.Json;

namespace CompanyGuard.OfflineSync;

/// <summary>One document version upload that waits for the server to be reachable.</summary>
public sealed record PendingUploadItem(
    string Id,
    string DocumentId,
    string FileName,
    string? MimeType,
    long SizeBytes,
    string Sha256,
    string StoredPath,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Durable local store for document uploads made while the service is unreachable.
///
/// The file bytes are copied into a private folder next to the outbox, with a JSON manifest per
/// item. A manifest is written atomically after the copy, so an interrupted enqueue leaves no
/// half item. The SHA-256 lets the replay skip an upload that already reached the server.
/// </summary>
public sealed class PendingUploadStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _directory;

    public PendingUploadStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Répertoire des téléversements en attente obligatoire.", nameof(directory));
        _directory = Path.GetFullPath(directory);
    }

    public string Directory => _directory;

    /// <summary>Default location used by the desktop application.</summary>
    public static string DefaultDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = AppContext.BaseDirectory;
            return Path.Combine(root, "COMPANY GUARD", "pending-uploads");
        }
    }

    public async Task<PendingUploadItem> AddAsync(
        string documentId,
        string sourceFilePath,
        string? mimeType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(documentId)) throw new ArgumentException("Identifiant du document obligatoire.", nameof(documentId));
        if (string.IsNullOrWhiteSpace(sourceFilePath)) throw new ArgumentException("Chemin du fichier obligatoire.", nameof(sourceFilePath));
        if (!File.Exists(sourceFilePath)) throw new FileNotFoundException("Fichier à téléverser introuvable.", sourceFilePath);

        System.IO.Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid().ToString("N");
        var fileName = Path.GetFileName(sourceFilePath);
        if (string.IsNullOrWhiteSpace(fileName)) fileName = "fichier";
        var storedPath = Path.Combine(_directory, id + Path.GetExtension(fileName));

        await using (var input = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous))
        await using (var output = new FileStream(storedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        string sha256;
        long size;
        await using (var stream = new FileStream(storedPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous))
        {
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            sha256 = Convert.ToHexString(hash).ToLowerInvariant();
            size = stream.Length;
        }

        var item = new PendingUploadItem(
            id,
            documentId,
            fileName,
            mimeType,
            size,
            sha256,
            storedPath,
            DateTimeOffset.UtcNow);
        await WriteManifestAsync(item, cancellationToken).ConfigureAwait(false);
        return item;
    }

    public async Task<IReadOnlyList<PendingUploadItem>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!System.IO.Directory.Exists(_directory)) return Array.Empty<PendingUploadItem>();

        var items = new List<PendingUploadItem>();
        foreach (var manifest in System.IO.Directory.EnumerateFiles(_directory, "*.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var stream = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
                var item = await JsonSerializer.DeserializeAsync<PendingUploadItem>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (item is not null && File.Exists(item.StoredPath)) items.Add(item);
            }
            catch (JsonException)
            {
                // A damaged manifest must not stop the drain or hide the other items.
            }
            catch (IOException)
            {
                // A file that is being written by another process is retried on the next run.
            }
        }
        return items.OrderBy(item => item.CreatedAtUtc).ToList();
    }

    /// <summary>Removes the manifest first, then the stored bytes.</summary>
    public Task RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id)) return Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
        var manifest = Path.Combine(_directory, id + ".json");
        if (File.Exists(manifest))
        {
            try
            {
                using var stream = File.OpenRead(manifest);
                var item = JsonSerializer.Deserialize<PendingUploadItem>(stream, JsonOptions);
                if (item is not null) DeleteStoredFile(item.StoredPath);
            }
            catch (JsonException)
            {
                // Fall through and delete the manifest.
            }
            File.Delete(manifest);
        }
        return Task.CompletedTask;
    }

    private async Task WriteManifestAsync(PendingUploadItem item, CancellationToken cancellationToken)
    {
        var manifest = Path.Combine(_directory, item.Id + ".json");
        var temporary = manifest + ".tmp";
        await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await JsonSerializer.SerializeAsync(stream, item, JsonOptions, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        File.Move(temporary, manifest, overwrite: true);
    }

    private void DeleteStoredFile(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!full.StartsWith(_directory + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return;
            if (File.Exists(full)) File.Delete(full);
        }
        catch (IOException)
        {
            // A locked file is retried on the next drain; the manifest is already gone.
        }
    }
}
