using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompanyGuard.Updater;

public sealed class UpdateManifestFile
{
    [JsonPropertyName("path")] public string Path { get; set; } = string.Empty;
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = string.Empty;
    [JsonPropertyName("sizeBytes")] public long SizeBytes { get; set; }
}

/// <summary>A signed update manifest. The signature check is added with the owner's offline key.</summary>
public sealed class UpdateManifest
{
    public const string FormatName = "companyguard-update-manifest";
    public const int FormatVersion = 1;

    [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
    [JsonPropertyName("version")] public int Version { get; set; } = FormatVersion;
    [JsonPropertyName("productVersion")] public string ProductVersion { get; set; } = string.Empty;
    [JsonPropertyName("createdAtUtc")] public string CreatedAtUtc { get; set; } = string.Empty;
    [JsonPropertyName("files")] public List<UpdateManifestFile> Files { get; set; } = [];
    [JsonPropertyName("signature")] public string? Signature { get; set; }

    public static UpdateManifest Read(string path)
    {
        var manifest = JsonSerializer.Deserialize<UpdateManifest>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("Le manifeste de mise à jour est vide.");

        if (!string.Equals(manifest.Format, FormatName, StringComparison.Ordinal) || manifest.Version != FormatVersion)
        {
            throw new InvalidDataException("Ce fichier n'est pas un manifeste de mise à jour de version 1.");
        }

        if (manifest.Files.Count == 0)
        {
            throw new InvalidDataException("Le manifeste ne contient aucun fichier.");
        }

        return manifest;
    }

    /// <summary>
    /// Checks every staged file against its recorded hash and refuses traversal outside the staged
    /// directory. Nothing is installed unless every file matches.
    /// </summary>
    public IReadOnlyList<string> Validate(string stagedDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedDirectory);
        var root = Path.GetFullPath(stagedDirectory);
        var problems = new List<string>();

        foreach (var file in Files)
        {
            var resolved = ResolveInside(root, file.Path);
            if (resolved is null)
            {
                problems.Add($"Chemin refusé hors du dossier de mise à jour : {file.Path}");
                continue;
            }

            if (!File.Exists(resolved))
            {
                problems.Add($"Fichier manquant : {file.Path}");
                continue;
            }

            var info = new FileInfo(resolved);
            if (file.SizeBytes > 0 && info.Length != file.SizeBytes)
            {
                problems.Add($"Taille inattendue : {file.Path}");
                continue;
            }

            using var stream = File.OpenRead(resolved);
            var hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"Empreinte incorrecte : {file.Path}");
            }
        }

        return problems;
    }

    /// <summary>Resolves a manifest path inside the root, or returns <c>null</c> for a traversal attempt.</summary>
    internal static string? ResolveInside(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            return null;
        }

        var candidate = Path.GetFullPath(Path.Combine(root, relativePath));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.Ordinal) ? candidate : null;
    }
}
