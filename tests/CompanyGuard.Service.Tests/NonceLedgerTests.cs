using System.Security.Cryptography;
using CompanyGuard.Service.Security;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.Service.Tests;

/// <summary>
/// The nonce lifecycle of ADR-005: one generation, one key, one durable counter.
/// </summary>
public sealed class NonceLedgerTests
{
    private static readonly Guid Generation = Guid.CreateVersion7();

    [Fact]
    public void ANonceIsFourZeroBytesThenTheCounter()
    {
        var ledger = new BlobNonceLedger(new InMemoryNonceLedgerStore());
        var allocator = ledger.OpenGeneration(Generation, keyVersion: 1, RandomNumberGenerator.GetBytes(16));

        var first = allocator.Next();
        var second = allocator.Next();

        Assert.Equal(12, first.Length);
        Assert.Equal([0, 0, 0, 0], first[..4]);
        Assert.Equal(0UL, System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(first.AsSpan(4)));
        Assert.Equal(1UL, System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(second.AsSpan(4)));
    }

    [Fact]
    public void NoncesStayUniqueInsideOneGeneration()
    {
        var ledger = new BlobNonceLedger(new InMemoryNonceLedgerStore());
        var allocator = ledger.OpenGeneration(Generation, keyVersion: 1, RandomNumberGenerator.GetBytes(16));
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < 200_000; index++)
        {
            Assert.True(seen.Add(Convert.ToHexString(allocator.Next())));
        }
    }

    [Fact]
    public void TwoGenerationsGetDifferentKeysAndDifferentSalts()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        var first = BlobKeyDerivation.Create(dataKey, Generation, keyVersion: 1);
        var second = BlobKeyDerivation.Create(dataKey, Guid.CreateVersion7(), keyVersion: 1);

        Assert.NotEqual(Convert.ToHexString(first.Key), Convert.ToHexString(second.Key));
        Assert.NotEqual(Convert.ToHexString(first.Salt), Convert.ToHexString(second.Salt));
    }

    [Fact]
    public void TheCounterSurvivesARestartWithoutReuse()
    {
        using var directory = new TempDirectory();
        var store = new FileNonceLedgerStore(directory.Combine("nonces"));
        var salt = RandomNumberGenerator.GetBytes(16);

        var used = new HashSet<string>(StringComparer.Ordinal);
        var firstRun = new BlobNonceLedger(store).OpenGeneration(Generation, keyVersion: 1, salt);
        for (var index = 0; index < 1500; index++)
        {
            used.Add(Convert.ToHexString(firstRun.Next()));
        }

        // New process, same ledger file.
        var resumedStore = new FileNonceLedgerStore(directory.Combine("nonces"));
        var secondRun = new BlobNonceLedger(resumedStore).OpenGeneration(Generation, keyVersion: 1, salt);
        for (var index = 0; index < 1500; index++)
        {
            Assert.True(used.Add(Convert.ToHexString(secondRun.Next())), "A nonce was reused after a restart.");
        }
    }

    [Fact]
    public void ThePersistedCounterNeverGoesBackwards()
    {
        var store = new InMemoryNonceLedgerStore();
        var salt = RandomNumberGenerator.GetBytes(16);
        var allocator = new BlobNonceLedger(store).OpenGeneration(Generation, keyVersion: 1, salt);

        for (var index = 0; index < 10; index++)
        {
            allocator.Next();
        }

        var persisted = store.Read(Generation, 1)!;
        var resumed = new BlobNonceLedger(store).OpenGeneration(Generation, keyVersion: 1, salt);

        Assert.True(persisted.NextCounter > 0);
        Assert.True(resumed.NextCounter >= persisted.NextCounter);
        Assert.True(resumed.NextCounter > 9);
    }

    [Fact]
    public void ReusingAGenerationWithAnotherSaltIsRefused()
    {
        var ledger = new BlobNonceLedger(new InMemoryNonceLedgerStore());
        ledger.OpenGeneration(Generation, keyVersion: 1, RandomNumberGenerator.GetBytes(16));

        Assert.Throws<BlobGenerationReuseException>(
            () => ledger.OpenGeneration(Generation, keyVersion: 1, RandomNumberGenerator.GetBytes(16)));
    }

    [Fact]
    public void AKeyVersionChangeIsANewGeneration()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        var ledger = new BlobNonceLedger(new InMemoryNonceLedgerStore());

        var versionOne = ledger.OpenGeneration(Generation, keyVersion: 1, RandomNumberGenerator.GetBytes(16));
        using var keyOne = BlobKeyDerivation.Create(dataKey, Generation, keyVersion: 1);
        using var keyTwo = BlobKeyDerivation.Create(dataKey, Generation, keyVersion: 2);

        Assert.Equal(0UL, versionOne.NextCounter);
        Assert.NotEqual(Convert.ToHexString(keyOne.Key), Convert.ToHexString(keyTwo.Key));
    }

    [Fact]
    public void ADamagedLedgerFileFailsClosed()
    {
        using var directory = new TempDirectory();
        var store = new FileNonceLedgerStore(directory.Combine("nonces"));
        var salt = RandomNumberGenerator.GetBytes(16);
        new BlobNonceLedger(store).OpenGeneration(Generation, keyVersion: 1, salt).Next();

        File.WriteAllText(store.PathFor(Generation, 1), "{ not json");

        Assert.Throws<NonceLedgerException>(() => store.Read(Generation, 1));
    }

    [Fact]
    public void TheCounterFailsClosedAtExhaustion()
    {
        var store = new InMemoryNonceLedgerStore();
        store.Write(new BlobGenerationState(Generation, 1, Convert.ToHexStringLower(new byte[16]), ulong.MaxValue, DateTimeOffset.UtcNow));
        var allocator = new BlobNonceLedger(store).OpenGeneration(Generation, 1, new byte[16]);

        Assert.Throws<NonceExhaustedException>(() => allocator.Next());
    }

    [Fact]
    public void AChunkMovedToAnotherBlobOrCounterFailsAuthentication()
    {
        var dataKey = RandomNumberGenerator.GetBytes(32);
        using var context = BlobKeyDerivation.Create(dataKey, Generation, keyVersion: 1);
        var allocator = new BlobNonceLedger(new InMemoryNonceLedgerStore())
            .OpenGeneration(Generation, keyVersion: 1, context.Salt);
        var counter = allocator.NextCounter;
        var nonce = allocator.Next();

        var plaintext = "Contrat de maintenance 2027"u8.ToArray();
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        var aad = BlobKeyDerivation.BuildAssociatedData(Generation, 1, context.Salt, counter);

        using (var aes = new AesGcm(context.Key, 16))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, aad);
        }

        var otherAad = BlobKeyDerivation.BuildAssociatedData(Guid.CreateVersion7(), 1, context.Salt, counter);
        var movedToOtherCounter = BlobKeyDerivation.BuildAssociatedData(Generation, 1, context.Salt, counter + 1);
        var decrypted = new byte[plaintext.Length];

        using (var decryptor = new AesGcm(context.Key, 16))
        {
            Assert.ThrowsAny<CryptographicException>(() => decryptor.Decrypt(nonce, ciphertext, tag, new byte[plaintext.Length], otherAad));
        }

        using (var decryptor = new AesGcm(context.Key, 16))
        {
            Assert.ThrowsAny<CryptographicException>(() => decryptor.Decrypt(nonce, ciphertext, tag, new byte[plaintext.Length], movedToOtherCounter));
        }

        using (var decryptor = new AesGcm(context.Key, 16))
        {
            decryptor.Decrypt(nonce, ciphertext, tag, decrypted, aad);
        }

        Assert.Equal(plaintext, decrypted);
    }
}
