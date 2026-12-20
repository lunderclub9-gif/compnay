using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using CompanyGuard.Service.Configuration;
using CompanyGuard.TestSupport;
using Xunit;

namespace CompanyGuard.Service.Tests;

/// <summary>
/// Guards the installer/service ACL contract: the service preserves the installer-owned root
/// ACL, hardens only its own subdirectories, and uses stable SIDs so localized Windows account
/// and group names (for example French Windows) never break startup.
/// </summary>
public sealed class AclHardenerTests
{
    private const string EveryoneSid = "S-1-1-0";
    private const string AuthenticatedUsersSid = "S-1-5-11";
    private const string UsersSid = "S-1-5-32-545";

    [Fact]
    public void HardenedDirectoriesExcludeTheInstallerOwnedRoot()
    {
        var paths = new GuardPaths(Path.Combine(Path.GetTempPath(), "companyguard-acl-root-check"));

        var hardened = AclHardener.HardenedDirectories(paths);
        var directories = hardened.Select(entry => entry.Directory).ToList();

        Assert.DoesNotContain(paths.Root, directories);
        Assert.Contains(paths.DatabaseDirectory, directories);
        Assert.Contains(paths.ConfigDirectory, directories);
        Assert.Contains(paths.LogDirectory, directories);
        Assert.Contains(paths.BlobDirectory, directories);
        Assert.Contains(paths.BackupDirectory, directories);
        Assert.Contains(paths.SecondaryBackupDirectory, directories);
        Assert.Contains(paths.SecretDirectory, directories);
        Assert.Contains(paths.PkiDirectory, directories);
    }

    [Fact]
    public void IcaclsArgumentsUseStableSidsOnly()
    {
        var arguments = AclHardener.BuildIcaclsArguments(@"C:\ProgramData\CompanyGuard\secrets", "F");

        Assert.Contains("*S-1-5-18:(OI)(CI)F", arguments);
        Assert.Contains("*S-1-5-32-544:(OI)(CI)F", arguments);
        Assert.Contains($"*{AclHardener.ServiceAccountSid}:(OI)(CI)F", arguments);
        Assert.Contains("/inheritance:r", arguments);

        // No localized account or group name may ever be passed to icacls.
        Assert.DoesNotContain(arguments, argument => argument.Contains("BUILTIN", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(arguments, argument => argument.Contains("Administrators", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(arguments, argument => argument.Contains("NT SERVICE", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("M")]
    [InlineData("F")]
    public void GrantArgumentsAreLocaleIndependent(string serviceRights)
    {
        var arguments = AclHardener.BuildIcaclsArguments(@"C:\ProgramData\CompanyGuard\db", serviceRights);
        var grantValues = new List<string>();
        for (var index = 0; index < arguments.Count; index++)
        {
            if (arguments[index] == "/grant:r" && index + 1 < arguments.Count)
            {
                grantValues.Add(arguments[index + 1]);
            }
        }

        Assert.Equal(3, grantValues.Count);
        Assert.All(grantValues, value =>
        {
            // Exact form: *SID:(OI)(CI)F or *SID:(OI)(CI)M. No alphabetic account name.
            Assert.Matches(@"^\*S-1-5(-[0-9]+)+:\(OI\)\(CI\)[FM]$", value);
        });
    }

    [Fact]
    public void DescribeCapturesDirectoryExitCodeStreamsAndTimeout()
    {
        var result = new AclOperationResult(
            @"C:\ProgramData\CompanyGuard\db",
            5,
            "processed 1 file",
            "Access is denied.",
            TimedOut: true,
            Succeeded: false);

        var text = result.Describe();

        Assert.Contains("db", text);
        Assert.Contains("exitCode=5", text);
        Assert.Contains("timedOut=True", text);
        Assert.Contains("processed 1 file", text);
        Assert.Contains("Access is denied.", text);
    }

    [WindowsOnlyFact]
    public void HardenPreservesRootAclAndRestrictsServiceSubdirectories()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("CompanyGuard"));
        paths.EnsureCreated();

        ProtectRootLikeInstaller(paths.Root);
        var rootBefore = Sddl(paths.Root);

        var results = new List<AclOperationResult>();
        var hardened = AclHardener.Harden(paths, results.Add);

        Assert.True(hardened, string.Join(Environment.NewLine, results.Select(result => result.Describe())));
        Assert.NotEmpty(results);
        Assert.All(results, result => Assert.True(result.Succeeded, result.Describe()));

        // The installer-owned root must stay byte-for-byte the same.
        Assert.Equal(rootBefore, Sddl(paths.Root));

        foreach (var (subdirectory, rights) in AclHardener.HardenedDirectories(paths))
        {
            var security = new DirectoryInfo(subdirectory).GetAccessControl();
            Assert.True(security.AreAccessRulesProtected, $"ACL is not protected on {subdirectory}.");

            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>()
                .ToList();

            // Unauthorized local users never receive access to company data or private keys.
            Assert.DoesNotContain(rules, rule => Sid(rule) is EveryoneSid or AuthenticatedUsersSid or UsersSid);

            // SYSTEM and Administrators keep recovery access.
            AssertHasRule(rules, AclHardener.LocalSystemSid, FileSystemRights.FullControl);
            AssertHasRule(rules, AclHardener.LocalAdministratorsSid, FileSystemRights.FullControl);

            var expected = rights == "F" ? FileSystemRights.FullControl : FileSystemRights.Modify;
            var serviceRule = AssertHasRule(rules, AclHardener.ServiceAccountSid, expected);
            Assert.True(
                serviceRule.InheritanceFlags.HasFlag(InheritanceFlags.ContainerInherit)
                && serviceRule.InheritanceFlags.HasFlag(InheritanceFlags.ObjectInherit),
                $"Service ACE must inherit to child objects on {subdirectory}.");
        }
    }

    [WindowsOnlyFact]
    public void HardenSkipsMissingSubdirectoriesAndLeavesRootUntouched()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("CompanyGuard"));
        paths.EnsureCreated();
        ProtectRootLikeInstaller(paths.Root);
        var rootBefore = Sddl(paths.Root);

        Directory.Delete(paths.SecretDirectory, recursive: true);

        var results = new List<AclOperationResult>();
        AclHardener.Harden(paths, results.Add);

        // A not-yet-created directory is skipped, and the root ACL is still untouched.
        Assert.DoesNotContain(results, result => result.Directory == paths.SecretDirectory);
        Assert.Equal(rootBefore, Sddl(paths.Root));
    }

    private static void ProtectRootLikeInstaller(string root)
    {
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        Add(security, AclHardener.LocalSystemSid, inherit);
        Add(security, AclHardener.LocalAdministratorsSid, inherit);
        Add(security, AclHardener.ServiceAccountSid, inherit);
        new DirectoryInfo(root).SetAccessControl(security);

        static void Add(DirectorySecurity target, string sid, InheritanceFlags flags) =>
            target.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid),
                FileSystemRights.FullControl,
                flags,
                PropagationFlags.None,
                AccessControlType.Allow));
    }

    private static string Sddl(string path) =>
        new DirectoryInfo(path).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

    private static string Sid(FileSystemAccessRule rule) => rule.IdentityReference.Value;

    private static FileSystemAccessRule AssertHasRule(
        List<FileSystemAccessRule> rules,
        string sid,
        FileSystemRights expectedRights)
    {
        var rule = rules.FirstOrDefault(candidate =>
            Sid(candidate) == sid
            && candidate.AccessControlType == AccessControlType.Allow
            && (candidate.FileSystemRights & expectedRights) == expectedRights);
        Assert.True(rule is not null, $"Missing allow rule for {sid} with {expectedRights}.");
        return rule!;
    }
}
