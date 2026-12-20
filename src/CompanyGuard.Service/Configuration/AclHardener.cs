using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;

namespace CompanyGuard.Service.Configuration;

/// <summary>
/// Captures the full result of one ACL operation for startup diagnostics.
/// </summary>
public sealed record AclOperationResult(
    string Directory,
    string CommandLine,
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut,
    bool Succeeded)
{
    /// <summary>
    /// One-line diagnostic that names the directory, the exact command, the exit code, the
    /// timeout state and both captured streams. It never contains secrets.
    /// </summary>
    public string Describe()
    {
        var exitCode = ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "(none)";
        return $"ACL operation for \"{Directory}\": command=\"{Compact(CommandLine)}\"; exitCode={exitCode}; " +
               $"timedOut={TimedOut}; stdout=\"{Compact(StandardOutput)}\"; stderr=\"{Compact(StandardError)}\"";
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
/// preserves that ACL when it is correct. It repairs the root only when the ACL is not compliant,
/// for example when ordinary <c>BUILTIN\Users</c> kept access from an older installation. The
/// repair reuses the same three principals, so company data is never moved or deleted.
/// <para>
/// The service hardens the subdirectories it creates at runtime. Grants use stable Windows SIDs,
/// never localized names such as <c>BUILTIN\Administrators</c>, which fail with error 1332 on
/// French Windows. The result is the same on French, English or any other Windows installation.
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
    /// The data root is handled separately by <see cref="EnsureRootAcl"/>.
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
    public static IReadOnlyList<string> BuildIcaclsArguments(
        string directory,
        string serviceRights,
        string serviceSid = ServiceAccountSid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceRights);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceSid);

        return new[]
        {
            directory,
            "/inheritance:r",
            "/grant:r", $"*{LocalSystemSid}:(OI)(CI)F",
            "/grant:r", $"*{LocalAdministratorsSid}:(OI)(CI)F",
            "/grant:r", $"*{serviceSid}:(OI)(CI){serviceRights}",
        };
    }

    /// <summary>
    /// Checks the installer-owned data root, repairs it when it is not compliant, and applies
    /// inheritance removal and least-privilege grants to the service-created subdirectories.
    /// Returns <c>false</c> when the host cannot apply ACLs or any ACL operation fails.
    /// </summary>
    /// <param name="paths">The data paths.</param>
    /// <param name="onResult">
    /// Optional callback that receives every ACL result, so callers can log the exact command,
    /// directory, exit code, standard output, standard error and timeout state.
    /// </param>
    /// <param name="serviceSid">
    /// The virtual service account SID to grant. Production always uses
    /// <see cref="ServiceAccountSid"/>; the parameter lets an isolated test supply a SID that
    /// exists on the machine when the service is not installed.
    /// </param>
    public static bool Harden(
        GuardPaths paths,
        Action<AclOperationResult>? onResult = null,
        string serviceSid = ServiceAccountSid)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceSid);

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
                "(root ACL check)",
                null,
                string.Empty,
                "The installer-owned data root does not exist.",
                false,
                false));
            return false;
        }

        var rootResult = EnsureRootAcl(paths.Root, serviceSid);
        onResult?.Invoke(rootResult);
        if (!rootResult.Succeeded)
        {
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

            var result = RunIcacls(directory, rights, serviceSid, timeout);
            onResult?.Invoke(result);
            allSucceeded &= result.Succeeded;
        }

        return allSucceeded;
    }

    /// <summary>
    /// Keeps the protected root ACL established by the installer when it is already correct.
    /// Otherwise replaces it with a protected ACL that grants full control to SYSTEM, local
    /// Administrators and the virtual service SID only. This removes legacy <c>BUILTIN\Users</c>
    /// access without touching any file inside the root.
    /// </summary>
    public static AclOperationResult EnsureRootAcl(string root, string serviceSid = ServiceAccountSid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceSid);

        const string command = "DirectorySecurity: protected ACL with SYSTEM, Administrators and the service SID (full control)";
        try
        {
            var info = new DirectoryInfo(root);
            var current = info.GetAccessControl(AccessControlSections.Access);
            if (IsRootAclCompliant(current, serviceSid))
            {
                return new AclOperationResult(
                    root, "no change: installer root ACL is already compliant", 0, "compliant", string.Empty, false, true);
            }

            var repaired = new DirectorySecurity();
            repaired.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            const FileSystemRights full = FileSystemRights.FullControl;
            const InheritanceFlags flags = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            repaired.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(LocalSystemSid), full, flags, PropagationFlags.None, AccessControlType.Allow));
            repaired.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(LocalAdministratorsSid), full, flags, PropagationFlags.None, AccessControlType.Allow));
            repaired.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(serviceSid), full, flags, PropagationFlags.None, AccessControlType.Allow));
            info.SetAccessControl(repaired);

            var after = info.GetAccessControl(AccessControlSections.Access);
            if (!IsRootAclCompliant(after, serviceSid))
            {
                return new AclOperationResult(
                    root, command, null, string.Empty,
                    "Root ACL does not match the required policy after repair.", false, false);
            }

            return new AclOperationResult(root, command, 0, "repaired protected root ACL", string.Empty, false, true);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or PrivilegeNotHeldException or IOException or SecurityException)
        {
            return new AclOperationResult(root, command, null, string.Empty, exception.Message, false, false);
        }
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

    private static bool IsRootAclCompliant(DirectorySecurity security, string serviceSid)
    {
        if (!security.AreAccessRulesProtected)
        {
            return false;
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            LocalSystemSid,
            LocalAdministratorsSid,
            serviceSid,
        };
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>())
        {
            if (rule.AccessControlType != AccessControlType.Allow)
            {
                return false;
            }

            var sid = rule.IdentityReference.Value;
            if (!allowed.Contains(sid) || !seen.Add(sid))
            {
                return false;
            }

            if ((rule.FileSystemRights & FileSystemRights.FullControl) != FileSystemRights.FullControl)
            {
                return false;
            }

            if (!rule.InheritanceFlags.HasFlag(InheritanceFlags.ContainerInherit)
                || !rule.InheritanceFlags.HasFlag(InheritanceFlags.ObjectInherit)
                || rule.PropagationFlags != PropagationFlags.None)
            {
                return false;
            }
        }

        return seen.Count == allowed.Count;
    }

    private static AclOperationResult RunIcacls(
        string directory,
        string serviceRights,
        string serviceSid,
        TimeSpan timeout)
    {
        var arguments = BuildIcaclsArguments(directory, serviceRights, serviceSid);
        var commandLine = FormatCommandLine(arguments);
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

        Process? process = null;
        try
        {
            process = Process.Start(startInfo);
            if (process is null)
            {
                return new AclOperationResult(
                    directory, commandLine, null, string.Empty, "icacls could not be started.", false, false);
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
                    commandLine,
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
                commandLine,
                process.ExitCode,
                stdout,
                stderr,
                false,
                process.ExitCode == 0);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return new AclOperationResult(directory, commandLine, null, string.Empty, exception.Message, false, false);
        }
        finally
        {
            process?.Dispose();
        }
    }

    private static string FormatCommandLine(IReadOnlyList<string> arguments)
    {
        var parts = new List<string>(arguments.Count + 1) { "icacls" };
        foreach (var argument in arguments)
        {
            parts.Add(argument.Contains(' ') ? $"\"{argument}\"" : argument);
        }

        return string.Join(" ", parts);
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
