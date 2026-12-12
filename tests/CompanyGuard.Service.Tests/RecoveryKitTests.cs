using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Security;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class RecoveryKitTests
{
    private const string GoodPassphrase = "Chêne-Vert-84-Tilleul-Rouge";

    [Fact]
    public void AnExportedKitVerifiesAndReturnsTheSameKey()
    {
        using var fixture = new KitFixture();
        var (dataKey, _) = fixture.Store.LoadOrCreate();

        var path = fixture.Service.Export(fixture.Directory.Combine("kit-cg.json"), GoodPassphrase);
        var verification = fixture.Service.Verify(path, GoodPassphrase);

        Assert.True(verification.IsValid, verification.FailureReason);
        Assert.Equal(dataKey, verification.DataKey);
        Assert.NotNull(verification.CreatedAtUtc);
        Assert.NotEmpty(verification.KitId);
    }

    [Fact]
    public void TheKitFileIsSmallAndContainsNoClearKey()
    {
        using var fixture = new KitFixture();
        var (dataKey, _) = fixture.Store.LoadOrCreate();

        var path = fixture.Service.Export(fixture.Directory.Combine("kit-cg.json"), GoodPassphrase);
        var bytes = File.ReadAllBytes(path);

        Assert.True(bytes.Length < 4096, "The kit must stay a small file that fits on paper or a USB key.");
        Assert.Equal(-1, bytes.AsSpan().IndexOf(dataKey));
    }

    [Fact]
    public void AWrongPassphraseIsRefused()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var path = fixture.Service.Export(fixture.Directory.Combine("kit-cg.json"), GoodPassphrase);

        var verification = fixture.Service.Verify(path, "Chêne-Vert-84-Tilleul-Bleu");

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
        Assert.Contains("phrase de passe", verification.FailureReason!);
    }

    [Fact]
    public void ATamperedKitIsRefused()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var path = fixture.Service.Export(fixture.Directory.Combine("kit-cg.json"), GoodPassphrase);

        var text = File.ReadAllText(path);
        var marker = "\"ciphertextBase64\": \"";
        var start = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = text.IndexOf('"', start);
        var ciphertext = text[start..end].ToCharArray();
        ciphertext[0] = ciphertext[0] == 'A' ? 'B' : 'A';
        File.WriteAllText(path, text[..start] + new string(ciphertext) + text[end..]);

        var verification = fixture.Service.Verify(path, GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
    }

    [Fact]
    public void AKitFromAnotherFileIsRejected()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var path = fixture.Directory.Combine("not-a-kit.json");
        File.WriteAllText(path, "{\"hello\":\"world\"}");

        var verification = fixture.Service.Verify(path, GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
    }

    [Fact]
    public void AMissingFileIsReportedAsMissing()
    {
        using var fixture = new KitFixture();

        var verification = fixture.Service.Verify(fixture.Directory.Combine("missing.json"), GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Contains("introuvable", verification.FailureReason!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("court")]
    public void AShortPassphraseIsRefusedAtExport(string passphrase)
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();

        Assert.Throws<ArgumentException>(() => fixture.Service.Export(fixture.Directory.Combine("kit.json"), passphrase));
    }

    private sealed class KitFixture : IDisposable
    {
        public KitFixture()
        {
            Directory = new TempDirectory();
            Paths = new GuardPaths(Directory.Combine("root"));
            Paths.EnsureCreated();
            Store = new DataEncryptionKeyStore(Paths, FileKeyProtector.Create(Paths.SecretDirectory));
            Service = new RecoveryKitService(Store, "PC-COMPTOIR");
        }

        public TempDirectory Directory { get; }

        public GuardPaths Paths { get; }

        public DataEncryptionKeyStore Store { get; }

        public RecoveryKitService Service { get; }

        public void Dispose() => Directory.Dispose();
    }
}
