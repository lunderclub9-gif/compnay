using CompanyGuard.Updater;

// COMPANY GUARD updater. Run elevated, only during an update.
//
//   CompanyGuard.Updater.exe --staged <dir> --target <dir> --backup <dir> --manifest <file>
//
// Exit codes: 0 applied, 10 manifest invalid, 11 staged files do not match, 12 swap refused.
// The service must be stopped before the swap; the installer performs that step.

var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var index = 0; index < args.Length - 1; index++)
{
    if (args[index].StartsWith("--", StringComparison.Ordinal))
    {
        arguments[args[index][2..]] = args[index + 1];
    }
}

if (!arguments.TryGetValue("staged", out var staged) ||
    !arguments.TryGetValue("target", out var target) ||
    !arguments.TryGetValue("backup", out var backup) ||
    !arguments.TryGetValue("manifest", out var manifestPath))
{
    await Console.Error.WriteLineAsync("COMPANY GUARD: arguments attendus --staged --target --backup --manifest.");
    return 12;
}

UpdateManifest manifest;
try
{
    manifest = UpdateManifest.Read(manifestPath);
}
catch (Exception exception) when (exception is IOException or InvalidDataException or System.Text.Json.JsonException)
{
    await Console.Error.WriteLineAsync($"COMPANY GUARD: manifeste refusé. {exception.Message}");
    return 10;
}

var problems = manifest.Validate(staged);
if (problems.Count > 0)
{
    foreach (var problem in problems)
    {
        await Console.Error.WriteLineAsync($"COMPANY GUARD: {problem}");
    }

    return 11;
}

var result = StagedSwap.Apply(staged, target, backup);
if (!result.Applied)
{
    await Console.Error.WriteLineAsync($"COMPANY GUARD: mise à jour annulée. {result.Error} Restauration de {result.FilesRolledBack} fichier(s).");
    return 12;
}

await Console.Out.WriteLineAsync($"COMPANY GUARD: {result.FilesReplaced} fichier(s) remplacés depuis la version {manifest.ProductVersion}.");
return 0;
