using System.Diagnostics;
using System.Security.Principal;

namespace CompanyGuard.Service.Configuration;

/// <summary>
/// Restricts the data directories to the service account and local administrators (V1.2 §5.3).
/// Uses <c>icacls</c> with fixed arguments so the operation is reviewable and needs no extra package.
/// </summary>
public static class AclHardener
{
    /// <summary>
    /// Applies inheritance removal, then grants full control to the service account and to
    /// local administrators only. Returns <c>false</c> when the host cannot apply ACLs.
    /// </summary>
    public static bool Harden(GuardPaths paths, string serviceAccount)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceAccount);

        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        foreach (var directory in new[] { paths.Root, paths.DatabaseDirectory, paths.SecretDirectory, paths.PkiDirectory, paths.BackupDirectory })
        {
            if (!RunIcacls(directory, serviceAccount))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The account the service runs as, for example <c>NT AUTHORITY\LocalService</c>.</summary>
    public static string CurrentAccountName()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Environment.UserName;
        }

        using var identity = WindowsIdentity.GetCurrent();
        return identity.Name;
    }

    private static bool RunIcacls(string directory, string serviceAccount)
    {
        var arguments = new List<string> { directory, "/inheritance:r", "/grant:r", $"{serviceAccount}:(OI)(CI)F", "/grant:r", "BUILTIN\\Administrators:(OI)(CI)F" };
        var startInfo = new ProcessStartInfo("icacls")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            process.WaitForExit(TimeSpan.FromSeconds(30));
            return process.HasExited && process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
