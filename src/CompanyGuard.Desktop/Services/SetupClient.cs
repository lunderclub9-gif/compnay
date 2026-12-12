using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CompanyGuard.Contracts;

namespace CompanyGuard.Desktop.Services;

/// <summary>
/// Calls the local service over HTTPS. The service certificate must chain to the CA published in
/// the configuration directory, and its subject alternative names must contain the host name.
/// No other certificate is accepted, so a substituted server fails the handshake.
/// </summary>
public sealed class SetupClient : ISetupService, IDisposable
{
    private readonly HttpClient _client;
    private readonly DesktopEnvironment _environment;

    private SetupClient(HttpClient client, DesktopEnvironment environment)
    {
        _client = client;
        _environment = environment;
    }

    public string? ServerFingerprint { get; private set; }

    public static SetupClient Create(DesktopEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        SetupClient? instance = null;
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                instance is not null && instance.ValidateServerCertificate(certificate),
        };

        var client = new HttpClient(handler)
        {
            BaseAddress = environment.ServiceBaseUri,
            Timeout = TimeSpan.FromSeconds(30),
        };

        instance = new SetupClient(client, environment);
        return instance;
    }

    public async Task<SetupStatusResponse> GetStatusAsync(CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(SetupRoutes.Status, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<SetupStatusResponse>(cancellationToken).ConfigureAwait(false)
               ?? throw new InvalidOperationException("Le service a renvoyé une réponse vide.");
    }

    public async Task<RecoveryKitExportResponse> ExportRecoveryKitAsync(string passphrase, string destinationPath, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SetupRoutes.ExportKit)
        {
            Content = JsonContent.Create(new RecoveryKitExportRequest(passphrase, destinationPath)),
        };
        AddToken(request);

        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            return new RecoveryKitExportResponse(false, null, "Le jeton de première installation est absent ou expiré. Relancez l'installation.");
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RecoveryKitExportResponse>(cancellationToken).ConfigureAwait(false)
               ?? new RecoveryKitExportResponse(false, null, "Réponse vide du service.");
    }

    public async Task<RecoveryKitVerifyResponse> VerifyRecoveryKitAsync(string kitPath, string passphrase, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SetupRoutes.VerifyKit)
        {
            Content = JsonContent.Create(new RecoveryKitVerifyRequest(kitPath, passphrase)),
        };
        AddToken(request);

        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            return new RecoveryKitVerifyResponse(false, null, null, "Le jeton de première installation est absent ou expiré. Relancez l'installation.");
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RecoveryKitVerifyResponse>(cancellationToken).ConfigureAwait(false)
               ?? new RecoveryKitVerifyResponse(false, null, null, "Réponse vide du service.");
    }

    public void Dispose() => _client.Dispose();

    private void AddToken(HttpRequestMessage request)
    {
        if (!File.Exists(_environment.TokenPath))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(_environment.TokenPath));
            if (document.RootElement.TryGetProperty("Token", out var token) && !string.IsNullOrEmpty(token.GetString()))
            {
                request.Headers.Add(SetupHeaders.FirstRunToken, token.GetString());
            }
        }
        catch (JsonException)
        {
            // A damaged token file means setup cannot run; the service refuses the call.
        }
    }

    private bool ValidateServerCertificate(X509Certificate2? certificate)
    {
        if (certificate is null || !File.Exists(_environment.RootCertificatePath))
        {
            return false;
        }

        try
        {
            using var root = X509CertificateLoader.LoadCertificateFromFile(_environment.RootCertificatePath);
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(root);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationTime = DateTime.Now;

            if (!chain.Build(certificate) || certificate.NotAfter <= DateTime.Now)
            {
                return false;
            }

            if (!CoversHostName(certificate, _environment.ServiceBaseUri.Host))
            {
                return false;
            }

            ServerFingerprint = Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool CoversHostName(X509Certificate2 certificate, string host)
    {
        var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>()
            .SelectMany(extension => extension.EnumerateDnsNames()
                .Concat(extension.EnumerateIPAddresses().Select(address => address.ToString())))
            .ToList();

        if (names.Any(name => string.Equals(name, host, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return host == "localhost" && names.Contains("localhost");
    }
}
