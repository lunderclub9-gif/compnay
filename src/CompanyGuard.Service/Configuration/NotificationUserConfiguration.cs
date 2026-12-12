using Microsoft.Win32;

namespace CompanyGuard.Service.Configuration;

/// <summary>
/// Finds the SID of the interactive user who may receive notifications. Without it the service
/// refuses every pipe connection, so the resolution is explicit and testable: the environment
/// variable wins, the machine registry value is the fallback, and a blank value means "not set".
/// </summary>
public static class NotificationUserConfiguration
{
    public const string VariableName = "COMPANYGUARD_NOTIFIER_USER_SID";
    public const string RegistryKeyPath = @"Software\COMPANY GUARD";
    public const string RegistryValueName = "NotifierUserSid";

    /// <summary>
    /// Resolves the notification user. The readers are injectable so the rule can be tested on
    /// any host; the defaults read the real environment and the real machine registry.
    /// </summary>
    public static string? Resolve(Func<string, string?>? readVariable = null, Func<string?>? readRegistry = null)
    {
        var variable = (readVariable ?? Environment.GetEnvironmentVariable)(VariableName);
        if (!string.IsNullOrWhiteSpace(variable))
        {
            return variable.Trim();
        }

        var fallback = readRegistry ?? (OperatingSystem.IsWindows() ? ReadRegistryValue : null);
        if (fallback is null)
        {
            return null;
        }

        var registry = fallback();
        return string.IsNullOrWhiteSpace(registry) ? null : registry.Trim();
    }

    /// <summary>Machine-wide value written by an administrator or by the first-run wizard.</summary>
    public static string? ReadRegistryValue()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(RegistryKeyPath, writable: false);
            return key?.GetValue(RegistryValueName) as string;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
