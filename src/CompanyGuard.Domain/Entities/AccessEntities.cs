namespace CompanyGuard.Domain;

/// <summary>A system role. Roles are data, not code (V1.2 §4).</summary>
public sealed class Role
{
    public required string Id { get; init; }

    /// <summary>Stable machine name: <c>administrator</c>, <c>manager</c>, <c>staff</c>, <c>read_only</c>.</summary>
    public required string Name { get; init; }

    /// <summary>French label shown in the interface.</summary>
    public required string DisplayNameFr { get; init; }

    /// <summary>System roles cannot be deleted.</summary>
    public bool IsSystem { get; init; }

    public required IReadOnlyList<string> Permissions { get; init; }
}

/// <summary>A permission code recorded in the <c>permission</c> table.</summary>
public sealed class Permission
{
    public required string Id { get; init; }
    public required string Code { get; init; }
    public required string DescriptionFr { get; init; }
}

/// <summary>A user account. The password is stored only as an Argon2id hash.</summary>
public sealed class User
{
    public required string Id { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>Argon2id encoded hash. Never a plaintext password, never a reversible value.</summary>
    public required string PasswordHash { get; init; }

    public required string RoleId { get; init; }
    public string? Email { get; init; }
    public bool IsActive { get; init; } = true;
    public int FailedAttemptCount { get; init; }
    public DateTimeOffset? LockedUntilUtc { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public DateTimeOffset? DeletedAtUtc { get; init; }
    public long Revision { get; init; } = 1;
}

/// <summary>
/// A one-time reset code. V1.2 §9: 12 words issued at first run, stored as a hash,
/// usable offline, single use.
/// </summary>
public sealed class RecoveryCode
{
    public required string Id { get; init; }
    public required string UserId { get; init; }

    /// <summary>Argon2id hash of the normalised words. The words themselves are never stored.</summary>
    public required string CodeHash { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? UsedAtUtc { get; init; }
    public DateTimeOffset? RevokedAtUtc { get; init; }
}
