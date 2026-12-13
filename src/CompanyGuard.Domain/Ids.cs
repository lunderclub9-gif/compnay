namespace CompanyGuard.Domain;

/// <summary>
/// Identifier factory. Every record uses a UUIDv7 so that identifiers sort by creation time.
/// V1.2 §17 requires UUIDv7 identifiers on every syncable table.
/// </summary>
public static class Ids
{
    /// <summary>Creates a new UUIDv7 identifier.</summary>
    public static Guid New() => Guid.CreateVersion7();

    /// <summary>Creates a new UUIDv7 identifier in its canonical 36-character form (lower case).</summary>
    public static string NewString() => Guid.CreateVersion7().ToString("D");
}
