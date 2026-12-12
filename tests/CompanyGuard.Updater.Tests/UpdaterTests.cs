using System.Security.Cryptography;
using System.Text.Json;
using CompanyGuard.TestSupport;
using CompanyGuard.Updater;
using Xunit;

namespace CompanyGuard.Updater.Tests;

public sealed class UpdaterTests
{
    [Fact]
    public void AValidManifestAcceptsTheStagedFiles()
    {
        using var directory = new TempDirectory();
        var staged = directory.Combine("staged");
        Directory.CreateDirectory(staged);
        File.WriteAllText(Path.Combine(staged, "CompanyGuard.Service.exe"), "binaire");
        var manifest = WriteManifest(directory, staged, ("CompanyGuard.Service.exe", "binaire"));

        var problems = manifest.Validate(staged);

        Assert.Empty(problems);
    }

    [Fact]
    public void AChangedFileIsRejected()
    {
        using var directory = new TempDirectory();
        var staged = directory.Combine("staged");
        Directory.CreateDirectory(staged);
        var manifest = WriteManifest(directory, staged, ("a.dll", "original"));
        File.WriteAllText(Path.Combine(staged, "a.dll"), "modifié");

        var problems = manifest.Validate(staged);

        Assert.Single(problems);
        Assert.Contains("Empreinte", problems[0]);
    }

    [Fact]
    public void APathOutsideTheStagingDirectoryIsRejected()
    {
        CreateStaged(out var directory, out var staged);
        var manifest = WriteManifest(directory, staged, ("a.dll", "x"));
        manifest.Files.Add(new UpdateManifestFile { Path = "../evasion.dll", Sha256 = new string('0', 64) });

        var problems = manifest.Validate(staged);

        Assert.Contains(problems, problem => problem.Contains("Chemin refusé", StringComparison.Ordinal));
        directory.Dispose();
    }

    [Fact]
    public void ASwapReplacesFilesAndKeepsTheOldCopies()
    {
        using var directory = new TempDirectory();
        var staged = directory.Combine("staged");
        var target = directory.Combine("target");
        var backup = directory.Combine("backup");
        Directory.CreateDirectory(staged);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "app.dll"), "v1");
        File.WriteAllText(Path.Combine(staged, "app.dll"), "v2");
        File.WriteAllText(Path.Combine(staged, "new.dll"), "nouveau");

        var result = StagedSwap.Apply(staged, target, backup);

        Assert.True(result.Applied, result.Error);
        Assert.Equal(2, result.FilesReplaced);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.True(File.Exists(Path.Combine(target, "new.dll")));
        Assert.Equal("v1", File.ReadAllText(Path.Combine(backup, "app.dll")));
    }

    [Fact]
    public void AFailedCopyRollsTheInstallationBack()
    {
        using var directory = new TempDirectory();
        var staged = directory.Combine("staged");
        var target = directory.Combine("target");
        var backup = directory.Combine("backup");
        Directory.CreateDirectory(staged);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "app.dll"), "v1");
        File.WriteAllText(Path.Combine(staged, "app.dll"), "v2");
        File.WriteAllText(Path.Combine(staged, "second.dll"), "v2");

        var result = StagedSwap.Apply(staged, target, backup, onFileCopied: name =>
        {
            if (name == "second.dll")
            {
                throw new IOException("disque plein");
            }
        });

        Assert.False(result.Applied);
        Assert.Equal(1, result.FilesRolledBack);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.False(File.Exists(Path.Combine(target, "second.dll")));
    }

    private static void CreateStaged(out TempDirectory directory, out string staged)
    {
        directory = new TempDirectory();
        staged = directory.Combine("staged");
        Directory.CreateDirectory(staged);
        File.WriteAllText(Path.Combine(staged, "a.dll"), "x");
    }

    private static UpdateManifest WriteManifest(TempDirectory directory, string staged, params (string Name, string Content)[] files)
    {
        var manifest = new UpdateManifest { ProductVersion = "1.0.0" };
        foreach (var (name, content) in files)
        {
            var path = Path.Combine(staged, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            var bytes = File.ReadAllBytes(path);
            manifest.Files.Add(new UpdateManifestFile
            {
                Path = name,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                SizeBytes = bytes.Length,
            });
        }

        var manifestPath = directory.Combine("manifest.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest));
        return UpdateManifest.Read(manifestPath);
    }
}
