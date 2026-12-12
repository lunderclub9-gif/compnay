using System.Security.Cryptography;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Security;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class DataEncryptionKeyStoreTests
{
    [Fact]
    public void TheKeyIsCreatedOnceAndLoadedAgain()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var protector = FileKeyProtector.Create(paths.SecretDirectory);
        var store = new DataEncryptionKeyStore(paths, protector);

        var (first, created) = store.LoadOrCreate();
        Assert.True(created);

        var (second, createdAgain) = store.LoadOrCreate();
        Assert.False(createdAgain);
        Assert.Equal(first, second);
        Assert.Equal(32, first.Length);
    }

    [Fact]
    public void TheKeyFileIsNotWrittenInClearText()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var store = new DataEncryptionKeyStore(paths, FileKeyProtector.Create(paths.SecretDirectory));

        var (key, _) = store.LoadOrCreate();
        var file = File.ReadAllBytes(store.FilePath);

        Assert.False(file.AsSpan().IndexOf(key) >= 0, "The raw key must never appear in the key file.");
    }

    [Fact]
    public void StoringASecondKeyIsRefused()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var store = new DataEncryptionKeyStore(paths, FileKeyProtector.Create(paths.SecretDirectory));
        store.LoadOrCreate();

        Assert.ThrowsAny<IOException>(() => store.Store(RandomNumberGenerator.GetBytes(32)));
    }

    [Fact]
    public void AKeyProtectedWithAnotherSchemeFailsClosed()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var store = new DataEncryptionKeyStore(paths, FileKeyProtector.Create(paths.SecretDirectory));
        store.LoadOrCreate();

        var raw = File.ReadAllBytes(store.FilePath);
        var schemeStart = "CGDEK1".Length;
        var schemeLength = raw[schemeStart];
        raw[schemeStart + 1] = (byte)'x'; // break the recorded scheme name
        _ = schemeLength;
        File.WriteAllBytes(store.FilePath, raw);

        Assert.Throws<KeyUnprotectException>(() => store.Load());
    }

    [Fact(Skip = "Windows only: DPAPI machine scope is not available on the verification host.")]
    public void DpapiProtectsAndOpensOnTheSameMachine()
    {
        var protector = new DpapiKeyProtector();
        var value = RandomNumberGenerator.GetBytes(32);

        var protectedValue = protector.Protect(value);

        Assert.NotEqual(value, protectedValue);
        Assert.Equal(value, protector.Unprotect(protectedValue));
    }
}

public sealed class Argon2PasswordHasherTests
{
    [Fact]
    public void AHashVerifiesOnlyItsOwnSecret()
    {
        var hash = Argon2PasswordHasher.Hash("Marie-2026!Securite");

        Assert.StartsWith("$argon2id$v=19$m=32768,t=3,p=2$", hash, StringComparison.Ordinal);
        Assert.True(Argon2PasswordHasher.Verify("Marie-2026!Securite", hash));
        Assert.False(Argon2PasswordHasher.Verify("marie-2026!securite", hash));
        Assert.False(Argon2PasswordHasher.Verify("Marie-2026!Securite", "not-a-hash"));
    }

    [Fact]
    public void TwoHashesOfTheSameSecretDiffer()
    {
        var first = Argon2PasswordHasher.Hash("same secret value");
        var second = Argon2PasswordHasher.Hash("same secret value");

        Assert.NotEqual(first, second);
        Assert.True(Argon2PasswordHasher.Verify("same secret value", first));
        Assert.True(Argon2PasswordHasher.Verify("same secret value", second));
    }
}

public sealed class BlobKeyDerivationTests
{
    [Fact]
    public void EveryBlobGenerationGetsItsOwnKey()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        var keys = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < 500; index++)
        {
            using var context = BlobKeyDerivation.Create(dataKey, Guid.CreateVersion7(), keyVersion: 1);
            Assert.Equal(32, context.Key.Length);
            Assert.Equal(16, context.Salt.Length);
            Assert.True(keys.Add(Convert.ToHexString(context.Key)), "Two blob generations must never share a key.");
        }

        Assert.Equal(500, keys.Count);
    }

    [Fact]
    public void TheSameBlobWithANewSaltGetsANewKey()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        var blobId = Guid.CreateVersion7();

        using var first = BlobKeyDerivation.Create(dataKey, blobId, keyVersion: 1);
        using var second = BlobKeyDerivation.Create(dataKey, blobId, keyVersion: 1);

        Assert.NotEqual(Convert.ToHexString(first.Key), Convert.ToHexString(second.Key));
    }

    [Fact]
    public void NoncesNeverRepeatWithinOneKey()
    {
        var allocator = new GcmNonceAllocator();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < 1_000_000; index++)
        {
            var nonce = allocator.Next();
            Assert.Equal(12, nonce.Length);
            Assert.True(seen.Add(Convert.ToHexString(nonce)), "A nonce repeated inside one blob generation.");
        }

        Assert.Equal(1_000_000UL, allocator.Allocated);
    }

    [Fact]
    public void TheCounterFailsClosedInsteadOfWrapping()
    {
        var allocator = new GcmNonceAllocator(GcmNonceAllocator.MaximumCounter);

        Assert.Throws<NonceExhaustedException>(() => allocator.Next());
    }

    [Fact]
    public void ABlobActuallyEncryptsAndDecryptsWithTheDerivedKey()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        using var context = BlobKeyDerivation.Create(dataKey, Guid.CreateVersion7(), keyVersion: 1);
        var nonce = new GcmNonceAllocator().Next();
        var plaintext = "Contrat de maintenance 2027"u8.ToArray();
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];

        using (var aes = new AesGcm(context.Key, 16))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, context.Salt);
        }

        var decrypted = new byte[plaintext.Length];
        using (var aes = new AesGcm(context.Key, 16))
        {
            aes.Decrypt(nonce, ciphertext, tag, decrypted, context.Salt);
        }

        Assert.Equal(plaintext, decrypted);
    }
}
