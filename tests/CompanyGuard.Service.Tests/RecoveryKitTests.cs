using System.Security.Cryptography;
using System.Text;
using CompanyGuard.Contracts;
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

        var kit = fixture.Service.CreateKit(GoodPassphrase);
        var verification = fixture.Service.Verify(kit.Bytes, GoodPassphrase);

        Assert.True(verification.IsValid, verification.FailureReason);
        Assert.Equal(dataKey, verification.DataKey);
        Assert.NotNull(verification.CreatedAtUtc);
        Assert.NotEmpty(verification.KitId);

        CryptographicOperations.ZeroMemory(verification.DataKey!);
    }

    [Fact]
    public void BuildingTheKitWritesNoFile()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();

        var kit = fixture.Service.CreateKit(GoodPassphrase);

        Assert.NotEmpty(kit.Bytes);
        Assert.DoesNotContain(
            Directory.GetFiles(fixture.Directory.Path, "*", SearchOption.AllDirectories),
            path => path.EndsWith(".cgkit.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheKitIsSmallAndContainsNoClearKey()
    {
        using var fixture = new KitFixture();
        var (dataKey, _) = fixture.Store.LoadOrCreate();

        var kit = fixture.Service.CreateKit(GoodPassphrase);

        Assert.True(kit.Bytes.Length < 4096, "The kit must stay a small file that fits on paper or a USB key.");
        Assert.True(kit.Bytes.Length <= RecoveryKitLimits.MaxKitBytes);
        Assert.Equal(-1, kit.Bytes.AsSpan().IndexOf(dataKey));
    }

    [Fact]
    public void AWrongPassphraseIsRefused()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var kit = fixture.Service.CreateKit(GoodPassphrase);

        var verification = fixture.Service.Verify(kit.Bytes, "Chêne-Vert-84-Tilleul-Bleu");

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
        Assert.Contains("phrase de passe", verification.FailureReason!);
    }

    [Fact]
    public void ATamperedKitIsRefused()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var kit = fixture.Service.CreateKit(GoodPassphrase);

        var text = Encoding.UTF8.GetString(kit.Bytes);
        var marker = "\"ciphertextBase64\": \"";
        var start = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = text.IndexOf('"', start);
        var ciphertext = text[start..end].ToCharArray();
        ciphertext[0] = ciphertext[0] == 'A' ? 'B' : 'A';
        var tampered = Encoding.UTF8.GetBytes(text[..start] + new string(ciphertext) + text[end..]);

        var verification = fixture.Service.Verify(tampered, GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
    }

    [Fact]
    public void ATamperedMetadataIsRefused()
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();
        var kit = fixture.Service.CreateKit(GoodPassphrase);

        // The kit id is authenticated as associated data: changing it must break decryption.
        var text = Encoding.UTF8.GetString(kit.Bytes);
        var start = text.IndexOf("\"kitId\": \"", StringComparison.Ordinal) + "\"kitId\": \"".Length;
        var end = text.IndexOf('"', start);
        var changed = text[..start] + (text[start] == '0' ? '1' : '0') + text[(start + 1)..];

        var verification = fixture.Service.Verify(Encoding.UTF8.GetBytes(changed), GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
    }

    [Fact]
    public void AKitFromAnotherFileIsRejected()
    {
        using var fixture = new KitFixture();

        var verification = fixture.Service.Verify(Encoding.UTF8.GetBytes("{\"hello\":\"world\"}"), GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Null(verification.DataKey);
        Assert.Contains("n'est pas lisible", verification.FailureReason!);
    }

    [Fact]
    public void AnEmptyKitIsReportedAsEmpty()
    {
        using var fixture = new KitFixture();

        var verification = fixture.Service.Verify(ReadOnlySpan<byte>.Empty, GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Contains("vide", verification.FailureReason!);
    }

    [Fact]
    public void AnOversizedKitIsRefusedBeforeParsing()
    {
        using var fixture = new KitFixture();
        var oversized = new byte[RecoveryKitLimits.MaxKitBytes + 1];

        var verification = fixture.Service.Verify(oversized, GoodPassphrase);

        Assert.False(verification.IsValid);
        Assert.Contains("volumineux", verification.FailureReason!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("court")]
    public void AShortPassphraseIsRefusedAtExport(string passphrase)
    {
        using var fixture = new KitFixture();
        fixture.Store.LoadOrCreate();

        Assert.Throws<ArgumentException>(() => fixture.Service.CreateKit(passphrase));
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
