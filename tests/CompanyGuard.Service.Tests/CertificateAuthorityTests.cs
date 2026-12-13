using System.Net;
using System.Security.Cryptography.X509Certificates;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Security;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class CertificateAuthorityTests
{
    [Fact]
    public void TheLocalChainIsValidAndPinsTheLoopbackName()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var protector = FileKeyProtector.Create(paths.SecretDirectory);

        using var authority = PrivateCertificateAuthority.LoadOrCreate(paths, protector, ["localhost"], [IPAddress.Loopback]);

        Assert.True(authority.Validate());
        Assert.True(authority.Root.HasPrivateKey);
        Assert.True(authority.ServerCertificate.HasPrivateKey);
        Assert.True(authority.ServerCertificate.NotAfter > DateTime.UtcNow.AddDays(300));
        Assert.Equal(64, authority.ServerPinSha256.Length);

        var names = authority.ServerCertificate.Extensions
            .OfType<X509SubjectAlternativeNameExtension>()
            .SelectMany(extension => extension.EnumerateDnsNames().Select(name => (object)name)
                .Concat(extension.EnumerateIPAddresses().Select(address => (object)address)))
            .ToList();

        Assert.Contains("localhost", names);
        Assert.Contains(IPAddress.Loopback, names);
    }

    [Fact]
    public void ReloadingKeepsTheSameCertificate()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var protector = FileKeyProtector.Create(paths.SecretDirectory);

        string rootPin;
        string serverPin;
        using (var first = PrivateCertificateAuthority.LoadOrCreate(paths, protector, ["localhost"], [IPAddress.Loopback]))
        {
            rootPin = first.RootPinSha256;
            serverPin = first.ServerPinSha256;
        }

        using var second = PrivateCertificateAuthority.LoadOrCreate(paths, protector, ["localhost"], [IPAddress.Loopback]);

        Assert.Equal(rootPin, second.RootPinSha256);
        Assert.Equal(serverPin, second.ServerPinSha256);
    }

    [Fact]
    public void ANewNameReissuesTheLeafButKeepsTheRoot()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var protector = FileKeyProtector.Create(paths.SecretDirectory);

        string rootPin;
        string firstPin;
        using (var first = PrivateCertificateAuthority.LoadOrCreate(paths, protector, ["localhost"], [IPAddress.Loopback]))
        {
            rootPin = first.RootPinSha256;
            firstPin = first.ServerPinSha256;
        }

        using var second = PrivateCertificateAuthority.LoadOrCreate(
            paths, protector, ["localhost", "serveur-comptoir"], [IPAddress.Loopback]);

        Assert.Equal(rootPin, second.RootPinSha256);
        Assert.NotEqual(firstPin, second.ServerPinSha256);
        Assert.True(second.Validate());
    }

    [Fact]
    public void AForeignCertificateDoesNotChainToThisRoot()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("root"));
        paths.EnsureCreated();
        var protector = FileKeyProtector.Create(paths.SecretDirectory);

        using var authority = PrivateCertificateAuthority.LoadOrCreate(paths, protector, ["localhost"], [IPAddress.Loopback]);
        using var foreign = CreateSelfSigned();

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(authority.Root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        Assert.False(chain.Build(foreign));
    }

    private static X509Certificate2 CreateSelfSigned()
    {
        using var key = System.Security.Cryptography.ECDsa.Create();
        var request = new CertificateRequest("CN=Intrus", key, System.Security.Cryptography.HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }
}
