using System.IO;
using Xunit;

namespace CompanyGuard.Service.Tests;

/// <summary>
/// Guards against the Windows 8.1 / VersionNT 603 detection regression: the installer and the
/// shipped executables must never rely on VersionNT for operating system detection, and every
/// executable manifest must declare Windows 10/11 support so the OS reports the real build.
/// </summary>
public sealed class WindowsCompatibilityDetectionTests
{
    private const string Windows1011SupportedOsGuid = "{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}";

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CompanyGuard.slnx")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    [Fact]
    public void PackageWxsDoesNotUseVersionNTForOperatingSystemDetection()
    {
        var path = Path.Combine(RepoRoot(), "src", "CompanyGuard.Installer", "Package.wxs");
        var contents = File.ReadAllText(path);

        // VersionNT is by design 603 on Windows 10 and Windows 11; using it for OS gating is wrong.
        Assert.DoesNotContain("VersionNT", contents);
    }

    [Fact]
    public void PackageWxsUsesWindowsBuildForOperatingSystemDetection()
    {
        var path = Path.Combine(RepoRoot(), "src", "CompanyGuard.Installer", "Package.wxs");
        var contents = File.ReadAllText(path);

        // WindowsBuild is the property that carries the real OS build number.
        Assert.Contains("WindowsBuild", contents);
    }

    [Theory]
    [InlineData("src/CompanyGuard.Desktop/app.manifest")]
    [InlineData("src/CompanyGuard.Notifier/app.manifest")]
    [InlineData("src/CompanyGuard.Service/app.manifest")]
    [InlineData("src/CompanyGuard.Updater/app.manifest")]
    [InlineData("src/CompanyGuard.Installer/CompanyGuard.Setup.manifest")]
    public void EveryExecutableManifestDeclaresWindows10And11Support(string relativePath)
    {
        var path = Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
        var contents = File.ReadAllText(path);

        Assert.Contains(Windows1011SupportedOsGuid, contents);
    }

    [Theory]
    [InlineData("src/CompanyGuard.Service/CompanyGuard.Service.csproj")]
    [InlineData("src/CompanyGuard.Updater/CompanyGuard.Updater.csproj")]
    public void ExecutablesReferenceTheirApplicationManifest(string relativePath)
    {
        var path = Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
        var contents = File.ReadAllText(path);

        Assert.Contains("<ApplicationManifest>app.manifest</ApplicationManifest>", contents);
    }

    [Fact]
    public void BurnBundleBuildScriptNeverPostProcessesTheBundleWithMtExe()
    {
        var path = Path.Combine(RepoRoot(), "src", "CompanyGuard.Installer", "build.ps1");
        var contents = File.ReadAllText(path);

        // Post-processing the linked Burn bundle with mt.exe rewrites the PE resources and strips
        // the appended MSI container. The build script must not invoke mt.exe on the bundle.
        Assert.DoesNotContain("-FilePath 'mt.exe'", contents);
        Assert.DoesNotContain("-FilePath \"mt.exe\"", contents);
        Assert.DoesNotContain("& mt.exe", contents);

        // The bundle payload is validated by extracting it with wix burn extract.
        Assert.Contains("burn", contents);
        Assert.Contains("extract", contents);
    }
}
