using System.IO;

namespace CompanyGuard.Desktop.Services;

/// <summary>
/// Where the desktop finds the service. The data root follows the same override as the service,
/// so a development machine can run both without administrator rights.
/// </summary>
public sealed class DesktopEnvironment
{
    public const string DataRootVariable = "COMPANYGUARD_DATA_ROOT";
    public const string ServiceUriVariable = "COMPANYGUARD_SERVICE_URI";

    private DesktopEnvironment(string dataRoot, Uri serviceBaseUri)
    {
        DataRoot = dataRoot;
        ServiceBaseUri = serviceBaseUri;
    }

    public string DataRoot { get; }

    public Uri ServiceBaseUri { get; }

    public string ConfigDirectory => Path.Combine(DataRoot, "config");

    /// <summary>Public root certificate written by the service. It pins the local server.</summary>
    public string RootCertificatePath => Path.Combine(ConfigDirectory, "local-ca.cer");

    /// <summary>One-time setup token, readable by local administrators.</summary>
    public string TokenPath => Path.Combine(ConfigDirectory, "first-run.token.json");

    public static DesktopEnvironment FromEnvironment()
    {
        var overriddenRoot = Environment.GetEnvironmentVariable(DataRootVariable);
        var dataRoot = string.IsNullOrWhiteSpace(overriddenRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CompanyGuard")
            : overriddenRoot;

        var overriddenUri = Environment.GetEnvironmentVariable(ServiceUriVariable);
        var serviceUri = string.IsNullOrWhiteSpace(overriddenUri)
            ? new Uri("https://localhost:7443/", UriKind.Absolute)
            : new Uri(overriddenUri, UriKind.Absolute);

        return new DesktopEnvironment(dataRoot, serviceUri);
    }
}
