using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;

namespace CompanyGuard.Service.Configuration;

/// <summary>
/// Captures the full result of one <c>icacls</c> invocation for startup diagnostics.
/// </summary>
public sealed record AclOperationResult(
    string Directory,
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut,
    bool Succeeded)
{
    /// <summary>
    /// One-line diagnostic that names the directory, the exit code, the timeout state and both
    /// captured streams. It never contains secrets.
    /// </summary>
    public string Describe()
    {
        var exitCode = ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "(none)";
        return $"icacls \"{Directory}\": exitCode={exitCode}; timedOut={TimedOut}; " +
               $"stdout=\"{Compact(StandardOutput)}\"; stderr=\"{Compact(StandardError)}\"";
    }

    private static string Compact(string value) =>
        value.Replace("\r", " ").Replace("\n", " ").Trim();
}

/// <summary>
/// Hardens the runtime data directories (V1.2 §5.3) with fixed, locale-independent arguments.
/// </summary>
/// <remarks>
/// The installer owns the data root (<c>C:\ProgramData\CompanyGuard</c>) and protects it with an
/// explicit ACL that grants SYSTEM, local Administrators and the virtual service SID. The service
/// must never rewrite that root ACL: doing so fights the installer, and a localized group name such
/// as <c>BUILTIN\Administrators</c> does not resolve on every Windows language.
/// <para>
/// The service only hardens the subdirectories it creates at runtime. Grants use stable Windows
/// SIDs, so the result is the same on French, English or any other Windows installation.
/// </para>
/// </remarks>
public static class AclHardener
{
    /// <summary>NT SERVICE\CompanyGuardService. Stable well-known SID of the virtual service account.</summary>
    public const string ServiceAccountSid = "S-1-5-80-2885596171-112276044-3251639568-3277530701-2095853045";

    /// <summary>BUILTIN\Administrators. Stable SID, independent of the Windows display language.</summary>
    public const string LocalAdministratorsSid = "S-1-5-32-544";

    /// <summary>NT AUTHORITY\SYSTEM. Stable SID.</summary>
    public const string LocalSystemSid = "S-1-5-18";

    /// <summary>
    /// The service-created subdirectories to harden and the access right the service account needs.
    /// The data root is deliberately absent: it stays exactly as the installer created it.
    /// Protected key material (secrets, pki) gets full control; other directories get modify.
    /// </summary>
    public static IReadOnlyList<(string Directory, string Rights)> HardenedDirectories(GuardPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return new (string Directory, string Rights)[]
        {
            (paths.DatabaseDirectory, "M"),
            (paths.ConfigDirectory, "M"),
            (paths.LogDirectory, "M"),
            (paths.BlobDirectory, "M"),
            (paths.BackupDirectory, "M"),
            (paths.SecondaryBackupDirectory, "M"),
            (paths.SecretDirectory, "F"),
            (paths.PkiDirectory, "F"),
        };
    }

    /// <summary>
    /// Builds the fixed <c>icacls</c> argument list for one directory. Grants use <c>*SID</c>
    /// syntax so no localized account or group name is ever parsed.
    /// </summary>
    public static IReadOnlyList<string> BuildIcaclsArguments(string directory, string serviceRights)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceRights);

        return new[]
        {
            directory,
            "/inheritance:r",
            "/grant:r", $"*{LocalSystemSid}:(OI)(CI)F",
            "/grant:r", $"*{LocalAdministratorsSid}:(OI)(CI)F",
            "/grant:r", $"*{ServiceAccountSid}:(OI)(CI){serviceRights}",
        };
    }

    /// <summary>
    /// Applies inheritance removal and least-privilege grants to the service-created
    /// subdirectories only. The installer-owned root ACL is preserved untouched.
    /// Returns <c>false</c> when the host cannot apply ACLs or any directory hardening fails.
    /// </summary>
    /// <param name="paths">The data paths.</param>
    /// <param name="onResult">
    /// Optional callback that receives every <c>icacls</c> result, so callers can log the exact
    /// directory, exit code, standard output, standard error and timeout state.
    /// </param>
    public static bool Harden(GuardPaths paths, Action<AclOperationResult>? onResult = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        // The root must already exist and be usable: the installer created it and granted the
        // service account full access. A missing root means the service cannot use its data.
        if (!Directory.Exists(paths.Root))
        {
            onResult?.Invoke(new AclOperationResult(
                paths.Root,
                null,
                string.Empty,
                "The installer-owned data root does not exist.",
                false,
                false));
            return false;
        }

        var timeout = TimeSpan.FromSeconds(30);
        var allSucceeded = true;

        foreach (var (directory, rights) in HardenedDirectories(paths))
        {
            if (!Directory.Exists(directory))
            {
                // The directory will be created later under the root, whose ACL already grants
                // the service account access, so there is nothing to harden yet.
                continue;
            }

            var result = RunIcacls(directory, rights, timeout);
            onResult?.Invoke(result);
            allSucceeded &= result.Succeeded;
        }

        return allSucceeded;
    }

    /// <summary>The current process identity, for example <c>NT SERVICE\CompanyGuardService</c>.</summary>
    public static string CurrentAccountName()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Environment.UserName;
        }

        using var identity = WindowsIdentity.GetCurrent();
        return identity.Name;
    }

    private static AclOperationResult RunIcacls(string directory, string serviceRights, TimeSpan timeout)
    {
        var startInfo = new ProcessStartInfo("icacls")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in BuildIcaclsArguments(directory, serviceRights))
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process = null;
        try
        {
            process = Process.Start(startInfo);
            if (process is null)
            {
                return new AclOperationResult(
                    directory, null, string.Empty, "icacls could not be started.", false, false);
            }

            // Drain both pipes concurrently. Reading only after WaitForExit can deadlock when a
            // child process fills the pipe buffer and blocks waiting for the parent to read.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                KillProcessTree(process);
                return new AclOperationResult(
                    directory,
                    null,
                    ReadAvailable(stdoutTask),
                    ReadAvailable(stderrTask),
                    true,
                    false);
            }

            var stdout = ReadAvailable(stdoutTask);
            var stderr = ReadAvailable(stderrTask);
            return new AclOperationResult(
                directory,
                process.ExitCode,
                stdout,
                stderr,
                false,
                process.ExitCode == 0);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return new AclOperationResult(directory, null, string.Empty, exception.Message, false, false);
        }
        finally
        {
            process?.Dispose();
        }
    }

    private static void KillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process already exited or cannot be terminated. The timeout result is still reported.
        }
    }

    private static string ReadAvailable(Task<string> task)
    {
        try
        {
            return task.Wait(TimeSpan.FromSeconds(5)) ? task.GetAwaiter().GetResult() : string.Empty;
        }
        catch (AggregateException)
        {
            return string.Empty;
        }
    }
}
