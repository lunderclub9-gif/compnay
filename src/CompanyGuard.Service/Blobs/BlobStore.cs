using System.Security.Cryptography;
using System.Text;
using CompanyGuard.Service.Security;

namespace CompanyGuard.Service.Blobs;

/// <summary>Result of writing a blob generation.</summary>
public sealed record BlobWriteResult(Guid BlobId, int KeyVersion, long SizeBytes, string Sha256Hex, byte[] Salt);

/// <summary>
/// Content-addressed encrypted blob store. Each blob generation uses one HKDF-derived key,
/// a 16-byte salt and a durable 96-bit nonce counter. Chunks are 64 KB and are streamed to
/// disk so a 200 MB upload does not load the whole file into memory.
/// </summary>
public sealed class BlobStore
{
    private static readonly byte[] Magic = "CGBLOB1"u8.ToArray();
    public const int ChunkSize = 64 * 1024;

    private readonly string _root;
    private readonly byte[] _dek;
    private readonly INonceLedgerStore _ledgerStore;

    public BlobStore(string root, byte[] dek, INonceLedgerStore ledgerStore)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(dek);
        if (dek.Length != 32) throw new ArgumentException("DEK must be 32 bytes.", nameof(dek));
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
        _dek = dek.ToArray();
        _ledgerStore = ledgerStore ?? throw new ArgumentNullException(nameof(ledgerStore));
    }

    public string PathFor(Guid blobId, int keyVersion) =>
        Path.Combine(_root, $"{blobId:D}.v{keyVersion}.blob");

    /// <summary>Encrypts <paramref name="input"/> into a new blob generation and returns its metadata.</summary>
    public async Task<BlobWriteResult> WriteAsync(Stream input, Guid blobId, int keyVersion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (blobId == Guid.Empty) throw new ArgumentException("blob id required", nameof(blobId));

        var salt = RandomNumberGenerator.GetBytes(BlobKeyDerivation.SaltBytes);
        var ctx = BlobKeyDerivation.Create(_dek, blobId, keyVersion, salt);
        var ledger = new BlobNonceLedger(_ledgerStore);
        var allocator = ledger.OpenGeneration(blobId, keyVersion, salt);

        var sha = SHA256.Create();
        long size = 0;
        var path = PathFor(blobId, keyVersion);
        Directory.CreateDirectory(_root);

        await using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
        {
            // Header.
            await output.WriteAsync(Magic, ct);
            await WriteInt32(output, keyVersion, ct);
            await output.WriteAsync(blobId.ToByteArray(), ct);
            await output.WriteAsync(salt, ct);
            await WriteInt32(output, ChunkSize, ct);

            var buffer = new byte[ChunkSize];
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var read = await ReadFullAsync(input, buffer, ct);
                if (read == 0) break;

                var nonce = allocator.Next();
                var counter = allocator.NextCounter - 1; // the one just used
                var aad = BlobKeyDerivation.BuildAssociatedData(blobId, keyVersion, salt, counter);
                var ciphertext = new byte[read + 16];
                using (var gcm = new AesGcm(ctx.Key, 16))
                {
                    gcm.Encrypt(nonce, buffer.AsSpan(0, read), ciphertext.AsSpan(0, read), ciphertext.AsSpan(read, 16), aad);
                }

                await WriteInt32(output, read, ct);
                await output.WriteAsync(nonce, ct);
                await output.WriteAsync(ciphertext, ct);

                sha.TransformBlock(buffer, 0, read, null, 0);
                size += read;
            }
            // End marker.
            await WriteInt32(output, 0, ct);
            await output.FlushAsync(ct);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var hash = Convert.ToHexStringLower(sha.Hash!);
        ctx.Dispose();
        return new BlobWriteResult(blobId, keyVersion, size, hash, salt);
    }

    /// <summary>Decrypts a blob generation into <paramref name="output"/>.</summary>
    public async Task<long> ReadAsync(Guid blobId, int keyVersion, Stream output, CancellationToken ct = default)
    {
        var path = PathFor(blobId, keyVersion);
        if (!File.Exists(path)) throw new FileNotFoundException("Blob introuvable.", path);

        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous);
        var magic = new byte[Magic.Length];
        await ReadExactAsync(input, magic, ct);
        if (!magic.AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Format de blob inconnu.");

        var keyVersionRead = await ReadInt32(input, ct);
        if (keyVersionRead != keyVersion) throw new InvalidDataException("Version de clé inattendue.");
        var blobBytes = new byte[16];
        await ReadExactAsync(input, blobBytes, ct);
        var blobIdRead = new Guid(blobBytes);
        if (blobIdRead != blobId) throw new InvalidDataException("Identifiant de blob inattendu.");
        var salt = new byte[BlobKeyDerivation.SaltBytes];
        await ReadExactAsync(input, salt, ct);
        var chunkSize = await ReadInt32(input, ct);

        var ctx = BlobKeyDerivation.Create(_dek, blobId, keyVersion, salt);
        long total = 0;
        ulong counter = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var len = await ReadInt32(input, ct);
            if (len == 0) break;
            if (len < 0 || len > chunkSize) throw new InvalidDataException("Taille de fragment invalide.");
            var nonce = new byte[12];
            await ReadExactAsync(input, nonce, ct);
            var ciphertext = new byte[len + 16];
            await ReadExactAsync(input, ciphertext, ct);

            var aad = BlobKeyDerivation.BuildAssociatedData(blobId, keyVersion, salt, counter);
            var plaintext = new byte[len];
            using (var gcm = new AesGcm(ctx.Key, 16))
            {
                gcm.Decrypt(nonce, ciphertext.AsSpan(0, len), ciphertext.AsSpan(len, 16), plaintext, aad);
            }
            await output.WriteAsync(plaintext, ct);
            total += len;
            counter++;
        }
        ctx.Dispose();
        return total;
    }

    /// <summary>Deletes a blob generation file.</summary>
    public void Delete(Guid blobId, int keyVersion)
    {
        var path = PathFor(blobId, keyVersion);
        if (File.Exists(path)) File.Delete(path);
    }

    private static async Task<int> ReadFullAsync(Stream input, byte[] buffer, CancellationToken ct)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            var r = await input.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct);
            if (r == 0) break;
            total += r;
        }
        return total;
    }

    private static async Task WriteInt32(Stream s, int v, CancellationToken ct)
    {
        var b = BitConverter.GetBytes(v);
        if (BitConverter.IsLittleEndian) { }
        await s.WriteAsync(b, ct);
    }

    private static async Task<int> ReadInt32(Stream s, CancellationToken ct)
    {
        var b = new byte[4];
        await ReadExactAsync(s, b, ct);
        return BitConverter.ToInt32(b);
    }

    private static async Task ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        int total = 0;
        while (total < buf.Length)
        {
            var r = await s.ReadAsync(buf.AsMemory(total, buf.Length - total), ct);
            if (r == 0) throw new EndOfStreamException();
            total += r;
        }
    }
}