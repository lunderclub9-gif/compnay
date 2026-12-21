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
    public void SourceNeverContainsLocalizedAccountOrGroupNames()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CompanyGuard.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var source = File.ReadAllText(Path.Combine(
            directory!.FullName, "src", "CompanyGuard.Service", "Configuration", "AclHardener.cs"));

        // The English Administrators name fails with error 1332 on French Windows. The source
        // must contain no localized account or group name; it uses S-1-5-32-544 instead.
        Assert.DoesNotContain("BUILTIN\\", source);
        Assert.Contains("S-1-5-32-544", source);
    }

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
        Assert.Equal(
            "S-1-5-80-2885596171-112276044-3251639568-3277530701-2095853045",
            AclHardener.ServiceAccountSid);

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
    public void DescribeCapturesCommandDirectoryExitCodeStreamsAndTimeout()
    {
        var result = new AclOperationResult(
            @"C:\ProgramData\CompanyGuard\db",
            "icacls C:\\ProgramData\\CompanyGuard\\db /inheritance:r",
            5,
            "processed 1 file",
            "Access is denied.",
            TimedOut: true,
            Succeeded: false);

        var text = result.Describe();

        Assert.Contains("db", text);
        Assert.Contains("icacls", text);
        Assert.Contains("/inheritance:r", text);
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

        // On a host without the service installed, the virtual service SID has no account
        // mapping, so this isolated check grants the current user's resolvable SID instead. The
        // production caller always uses AclHardener.ServiceAccountSid, and the Windows installer
        // smoke test exercises the real NT SERVICE\CompanyGuardService identity.
        var testServiceSid = CurrentUserSid();
        ProtectRootLikeInstaller(paths.Root, testServiceSid);
        var rootBefore = Sddl(paths.Root);

        var results = new List<AclOperationResult>();
        var hardened = AclHardener.Harden(paths, results.Add, testServiceSid);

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
            var serviceRule = AssertHasRule(rules, testServiceSid, expected);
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
        var testServiceSid = CurrentUserSid();
        ProtectRootLikeInstaller(paths.Root, testServiceSid);
        var rootBefore = Sddl(paths.Root);

        Directory.Delete(paths.SecretDirectory, recursive: true);

        var results = new List<AclOperationResult>();
        AclHardener.Harden(paths, results.Add, testServiceSid);

        // A not-yet-created directory is skipped, and the root ACL is still untouched.
        Assert.DoesNotContain(results, result => result.Directory == paths.SecretDirectory);
        Assert.Equal(rootBefore, Sddl(paths.Root));
    }

    [WindowsOnlyFact]
    public void HardenRepairsRootAclThatStillGrantsUsersModifyWithoutTouchingData()
    {
        using var directory = new TempDirectory();
        var paths = new GuardPaths(directory.Combine("CompanyGuard"));
        paths.EnsureCreated();
        var testServiceSid = CurrentUserSid();

        // Simulate a legacy root ACL where ordinary Users kept Modify access.
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var legacy = new DirectorySecurity();
        legacy.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        AddRule(legacy, AclHardener.LocalSystemSid, FileSystemRights.FullControl, inherit);
        AddRule(legacy, AclHardener.LocalAdministratorsSid, FileSystemRights.FullControl, inherit);
        AddRule(legacy, testServiceSid, FileSystemRights.FullControl, inherit);
        AddRule(legacy, UsersSid, FileSystemRights.Modify, inherit);
        new DirectoryInfo(paths.Root).SetAccessControl(legacy);

        var companyData = Path.Combine(paths.DatabaseDirectory, "company-data.marker");
        File.WriteAllText(companyData, "keep this company data");

        var results = new List<AclOperationResult>();
        var hardened = AclHardener.Harden(paths, results.Add, testServiceSid);

        Assert.True(hardened, string.Join(Environment.NewLine, results.Select(result => result.Describe())));

        var rootSecurity = new DirectoryInfo(paths.Root).GetAccessControl();
        Assert.True(rootSecurity.AreAccessRulesProtected, "Root ACL must become protected.");
        var rootRules = rootSecurity.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToList();
        Assert.DoesNotContain(rootRules, rule => Sid(rule) is UsersSid or EveryoneSid or AuthenticatedUsersSid);
        AssertHasRule(rootRules, AclHardener.LocalSystemSid, FileSystemRights.FullControl);
        AssertHasRule(rootRules, AclHardener.LocalAdministratorsSid, FileSystemRights.FullControl);
        AssertHasRule(rootRules, testServiceSid, FileSystemRights.FullControl);

        // Company data is never deleted or overwritten by the ACL repair.
        Assert.Equal("keep this company data", File.ReadAllText(companyData));
    }

    private static void ProtectRootLikeInstaller(string root, string serviceSid)
    {
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        AddRule(security, AclHardener.LocalSystemSid, FileSystemRights.FullControl, inherit);
        AddRule(security, AclHardener.LocalAdministratorsSid, FileSystemRights.FullControl, inherit);
        AddRule(security, serviceSid, FileSystemRights.FullControl, inherit);
        new DirectoryInfo(root).SetAccessControl(security);
    }

    private static void AddRule(
        DirectorySecurity target,
        string sid,
        FileSystemRights rights,
        InheritanceFlags flags) =>
        target.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(sid),
            rights,
            flags,
            PropagationFlags.None,
            AccessControlType.Allow));

    private static string CurrentUserSid() =>
        WindowsIdentity.GetCurrent().User?.Value
        ?? throw new InvalidOperationException("The Windows test host has no current user SID.");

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
