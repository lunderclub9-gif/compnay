using CompanyGuard.OfflineSync;
using Xunit;

namespace CompanyGuard.OfflineSync.Tests;

public sealed class PendingUploadStoreTests : IDisposable
{
    private readonly string _root;
    private readonly string _source;

    public PendingUploadStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cg-upload-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _source = Path.Combine(_root, "facture.pdf");
        File.WriteAllBytes(_source, new byte[] { 1, 2, 3, 4, 5 });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private PendingUploadStore NewStore() => new(Path.Combine(_root, "pending"));

    [Fact]
    public async Task Add_CopiesTheFileAndComputesTheHash()
    {
        var store = NewStore();
        var item = await store.AddAsync("doc-1", _source, "application/pdf");

        Assert.True(File.Exists(item.StoredPath));
        Assert.Equal(5, item.SizeBytes);
        Assert.Equal(64, item.Sha256.Length);
        Assert.Equal("application/pdf", item.MimeType);
        Assert.Equal("facture.pdf", item.FileName);
        Assert.True(File.Exists(_source));
    }

    [Fact]
    public async Task List_ReturnsAddedItemsOldestFirst()
    {
        var store = NewStore();
        var first = await store.AddAsync("doc-1", _source, null);
        var second = await store.AddAsync("doc-2", _source, null);

        var items = await store.ListAsync();

        Assert.Equal(new[] { first.Id, second.Id }, items.Select(i => i.Id));
    }

    [Fact]
    public async Task Remove_DeletesTheManifestAndTheStoredBytes()
    {
        var store = NewStore();
        var item = await store.AddAsync("doc-1", _source, null);

        await store.RemoveAsync(item.Id);

        Assert.Empty(await store.ListAsync());
        Assert.False(File.Exists(item.StoredPath));
    }

    [Fact]
    public async Task List_SkipsADamagedManifest()
    {
        var store = NewStore();
        var item = await store.AddAsync("doc-1", _source, null);
        await File.WriteAllTextAsync(Path.Combine(store.Directory, "broken.json"), "{not json");

        var items = await store.ListAsync();

        Assert.Single(items);
        Assert.Equal(item.Id, items[0].Id);
    }

    [Fact]
    public async Task Add_RejectsAMissingFile()
    {
        var store = NewStore();
        await Assert.ThrowsAsync<FileNotFoundException>(() => store.AddAsync("doc-1", Path.Combine(_root, "absent.pdf"), null));
    }
}
