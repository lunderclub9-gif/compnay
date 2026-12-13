namespace CompanyGuard.Updater;

/// <summary>Result of one staged swap.</summary>
public sealed record SwapResult(bool Applied, int FilesReplaced, int FilesRolledBack, string? Error);

/// <summary>
/// Replaces the installed binaries from a verified staging directory, keeping a copy of every
/// replaced file so a failure returns the installation to its previous state. Data directories
/// are never part of a swap.
/// </summary>
public static class StagedSwap
{
    public static SwapResult Apply(string stagedDirectory, string targetDirectory, string backupDirectory, Action<string>? onFileCopied = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupDirectory);

        var staged = Path.GetFullPath(stagedDirectory);
        var target = Path.GetFullPath(targetDirectory);
        var backup = Path.GetFullPath(backupDirectory);

        if (!Directory.Exists(staged))
        {
            return new SwapResult(false, 0, 0, "Le dossier de mise à jour est introuvable.");
        }

        if (string.Equals(staged, target, StringComparison.Ordinal))
        {
            return new SwapResult(false, 0, 0, "Le dossier de mise à jour ne peut pas être le dossier d'installation.");
        }

        Directory.CreateDirectory(backup);
        var replaced = new List<(string Target, string? Backup)>(capacity: 64);

        try
        {
            var files = Directory.GetFiles(staged, "*", SearchOption.AllDirectories)
                .OrderBy(file => Path.GetRelativePath(staged, file), StringComparer.Ordinal)
                .ToArray();
            foreach (var file in files)
            {
                var relative = Path.GetRelativePath(staged, file);
                var destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

                string? saved = null;
                if (File.Exists(destination))
                {
                    saved = Path.Combine(backup, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Copy(destination, saved, overwrite: true);
                }

                File.Copy(file, destination, overwrite: true);
                replaced.Add((destination, saved));
                onFileCopied?.Invoke(relative);
            }

            return new SwapResult(true, replaced.Count, 0, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var rolledBack = 0;
            for (var index = replaced.Count - 1; index >= 0; index--)
            {
                var (destination, saved) = replaced[index];
                try
                {
                    if (saved is not null && File.Exists(saved))
                    {
                        File.Copy(saved, destination, overwrite: true);
                    }
                    else if (File.Exists(destination))
                    {
                        File.Delete(destination);
                    }

                    rolledBack++;
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            return new SwapResult(false, 0, rolledBack, exception.Message);
        }
    }

    /// <summary>
    /// Removes the staging and backup directories after a successful start of the new version.
    /// </summary>
    public static void Cleanup(string stagedDirectory, string backupDirectory)
    {
        foreach (var directory in new[] { stagedDirectory, backupDirectory })
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
