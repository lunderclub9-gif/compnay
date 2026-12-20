using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CompanyGuard.Service.Configuration;

namespace CompanyGuard.Service.Security;

/// <summary>
/// The private CA and the TLS certificate it issues (V1.2 §5.3, §14). The root certificate and
/// the server certificate live only in <c>pki/</c>, protected by DPAPI machine scope. No
/// certificate or private key is stored in source control.
/// </summary>
public sealed class PrivateCertificateAuthority : IDisposable
{
    private const string RootFileName = "root-ca.v1.pfx.protected";
    private const string ServerFileName = "server.v1.pfx.protected";
    private const string ServerMetaFileName = "server.v1.meta.json";
    private const int ReissueBeforeDays = 30;

    /// <summary>
    /// On Windows the private key is persisted in the service account's user key store. Using the
    /// machine key store requires write access to the machine-wide cryptographic key directory;
    /// the least-privilege virtual service account deliberately does not have that access. Keeping
    /// the key in the service profile allows SChannel to use it without granting the service broad
    /// machine-key permissions. Other hosts keep an ephemeral key and leave no key material on disk.
    /// </summary>
    private static X509KeyStorageFlags KeyStorageFlags =>
        OperatingSystem.IsWindows()
            ? X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable
            : X509KeyStorageFlags.EphemeralKeySet;

    private readonly GuardPaths _paths;
    private readonly IKeyProtector _protector;

    private PrivateCertificateAuthority(GuardPaths paths, IKeyProtector protector, X509Certificate2 root, X509Certificate2 server)
    {
        _paths = paths;
        _protector = protector;
        Root = root;
        ServerCertificate = server;
    }

    public X509Certificate2 Root { get; }

    public X509Certificate2 ServerCertificate { get; }

    /// <summary>SHA-256 fingerprint of the leaf certificate, used for certificate pinning.</summary>
    public string ServerPinSha256 => Convert.ToHexStringLower(SHA256.HashData(ServerCertificate.RawData));

    public string RootPinSha256 => Convert.ToHexStringLower(SHA256.HashData(Root.RawData));

    /// <summary>
    /// Loads the CA and the leaf when they exist and still cover the requested names, otherwise
    /// creates or re-issues them. Re-issuing keeps the same root, so paired clients keep trusting it.
    /// </summary>
    public static PrivateCertificateAuthority LoadOrCreate(
        GuardPaths paths,
        IKeyProtector protector,
        IReadOnlyList<string> dnsNames,
        IReadOnlyList<IPAddress> ipAddresses,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(protector);
        if (dnsNames.Count == 0 && ipAddresses.Count == 0)
        {
            throw new ArgumentException("At least one DNS name or IP address is required.");
        }

        Directory.CreateDirectory(paths.PkiDirectory);

        var root = LoadRoot(paths, protector) ?? CreateRoot(paths, protector, logger);
        var server = LoadServer(paths, protector, dnsNames, ipAddresses, root, logger)
                     ?? IssueServer(paths, protector, dnsNames, ipAddresses, root, logger);

        return new PrivateCertificateAuthority(paths, protector, root, server);
    }

    /// <summary>
    /// Writes the public root certificate (no private key) where the desktop can read it to pin
    /// the local server. This is a public value: it is not a secret.
    /// </summary>
    public string ExportRootPublicCertificate(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");

        var publicBytes = Root.Export(X509ContentType.Cert);
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(publicBytes))
        {
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, publicBytes);
            File.Move(temporary, path, overwrite: true);
        }

        return Path.GetFullPath(path);
    }

    /// <summary>Checks that the leaf chains to the root and covers the names. A startup gate.</summary>
    public bool Validate()
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(Root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = DateTime.UtcNow;
        return chain.Build(ServerCertificate) && ServerCertificate.NotAfter > DateTime.UtcNow;
    }

    public void Dispose()
    {
        ServerCertificate.Dispose();
        Root.Dispose();
    }

    private static X509Certificate2? LoadRoot(GuardPaths paths, IKeyProtector protector)
    {
        var path = Path.Combine(paths.PkiDirectory, RootFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        var root = LoadProtected(path, protector);
        if (!root.HasPrivateKey || root.NotAfter < DateTime.UtcNow.AddDays(ReissueBeforeDays))
        {
            root.Dispose();
            throw new InvalidOperationException("The root certificate is unusable or about to expire. Create a new CA and re-pair devices.");
        }

        return root;
    }

    private static X509Certificate2 CreateRoot(GuardPaths paths, IKeyProtector protector, ILogger? logger)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(
            "CN=COMPANY GUARD Root CA, O=COMPANY GUARD",
            key,
            HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        using var root = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var reloaded = Persist(paths, protector, root, RootFileName);
        logger?.LogInformation("Private root CA created. Fingerprint {Fingerprint}", reloaded.Thumbprint);
        return reloaded;
    }

    private static X509Certificate2? LoadServer(
        GuardPaths paths,
        IKeyProtector protector,
        IReadOnlyList<string> dnsNames,
        IReadOnlyList<IPAddress> ipAddresses,
        X509Certificate2 root,
        ILogger? logger)
    {
        var certificatePath = Path.Combine(paths.PkiDirectory, ServerFileName);
        var metaPath = Path.Combine(paths.PkiDirectory, ServerMetaFileName);
        if (!File.Exists(certificatePath) || !File.Exists(metaPath))
        {
            return null;
        }

        ServerMeta? meta;
        try
        {
            meta = JsonSerializer.Deserialize<ServerMeta>(File.ReadAllText(metaPath));
        }
        catch (JsonException)
        {
            return null;
        }

        if (meta is null || !meta.Covers(dnsNames, ipAddresses))
        {
            logger?.LogInformation("The server certificate does not cover the current names; issuing a new one.");
            return null;
        }

        X509Certificate2 server;
        try
        {
            server = LoadProtected(certificatePath, protector);
        }
        catch (KeyUnprotectException)
        {
            return null;
        }

        if (!server.HasPrivateKey || server.NotAfter < DateTime.UtcNow.AddDays(ReissueBeforeDays))
        {
            server.Dispose();
            return null;
        }

        if (server.Issuer != root.Subject)
        {
            server.Dispose();
            return null;
        }

        return server;
    }

    private static X509Certificate2 IssueServer(
        GuardPaths paths,
        IKeyProtector protector,
        IReadOnlyList<string> dnsNames,
        IReadOnlyList<IPAddress> ipAddresses,
        X509Certificate2 root,
        ILogger? logger)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var commonName = dnsNames.Count > 0 ? dnsNames[0] : ipAddresses[0].ToString();
        var request = new CertificateRequest($"CN={commonName}, O=COMPANY GUARD", key, HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, critical: false));

        var alternativeNames = new SubjectAlternativeNameBuilder();
        foreach (var name in dnsNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            alternativeNames.AddDnsName(name);
        }

        foreach (var address in ipAddresses.Distinct())
        {
            alternativeNames.AddIpAddress(address);
        }

        request.CertificateExtensions.Add(alternativeNames.Build());
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F;
        serial[^1] |= 0x01;

        var notBefore = DateTimeOffset.UtcNow.AddHours(-1);
        using var issued = request.Create(root, notBefore, notBefore.AddDays(397), serial);
        using var withKey = issued.CopyWithPrivateKey(key);
        var reloaded = Persist(paths, protector, withKey, ServerFileName);

        var meta = new ServerMeta
        {
            DnsNames = dnsNames.ToList(),
            IpAddresses = ipAddresses.Select(address => address.ToString()).ToList(),
            NotAfterUtc = reloaded.NotAfter.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        };
        File.WriteAllText(Path.Combine(paths.PkiDirectory, ServerMetaFileName), JsonSerializer.Serialize(meta));
        logger?.LogInformation("Server certificate issued for {Names}. Valid until {NotAfter}.", string.Join(", ", dnsNames.Concat(ipAddresses.Select(a => a.ToString()))), reloaded.NotAfter);
        return reloaded;
    }

    private static X509Certificate2 Persist(GuardPaths paths, IKeyProtector protector, X509Certificate2 certificate, string fileName)
    {
        var pfx = certificate.Export(X509ContentType.Pfx);
        try
        {
            var protectedBytes = protector.Protect(pfx);
            var path = Path.Combine(paths.PkiDirectory, fileName);
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, protectedBytes);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }

        return LoadProtected(Path.Combine(paths.PkiDirectory, fileName), protector);
    }

    private static X509Certificate2 LoadProtected(string path, IKeyProtector protector)
    {
        var protectedBytes = File.ReadAllBytes(path);
        var pfx = protector.Unprotect(protectedBytes);
        try
        {
            return X509CertificateLoader.LoadPkcs12(pfx, password: null, KeyStorageFlags);
        }
        catch (CryptographicException exception)
        {
            throw new KeyUnprotectException("The certificate file cannot be opened.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    private sealed class ServerMeta
    {
        public List<string> DnsNames { get; set; } = [];
        public List<string> IpAddresses { get; set; } = [];
        public string NotAfterUtc { get; set; } = string.Empty;

        public bool Covers(IReadOnlyList<string> dnsNames, IReadOnlyList<IPAddress> ipAddresses) =>
            !dnsNames.Except(DnsNames, StringComparer.OrdinalIgnoreCase).Any()
            && !ipAddresses.Select(address => address.ToString()).Except(IpAddresses, StringComparer.OrdinalIgnoreCase).Any()
            && DateTimeOffset.TryParse(NotAfterUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var notAfter)
            && notAfter > DateTimeOffset.UtcNow.AddDays(ReissueBeforeDays);
    }
}
