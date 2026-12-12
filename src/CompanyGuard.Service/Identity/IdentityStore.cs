using System.Globalization;
using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Security;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Service.Identity;

/// <summary>
/// SQLite-backed identity store for M2: users, devices, sessions, pairing keys and the
/// notification queue. All SQL is parameterised; identifiers are UUIDv7.
/// </summary>
public sealed class IdentityStore
{
    private readonly SqliteConnectionFactory _factory;

    public IdentityStore(SqliteConnectionFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    // ---------- users ----------

    public User? FindUserByUserName(string userName)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_name, display_name, password_hash, role_id, email, is_active,
                   failed_attempt_count, locked_until_utc, created_at_utc, updated_at_utc,
                   deleted_at_utc, revision
            FROM app_user WHERE user_name = $name COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$name", userName);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public User? FindUserById(string id)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_name, display_name, password_hash, role_id, email, is_active,
                   failed_attempt_count, locked_until_utc, created_at_utc, updated_at_utc,
                   deleted_at_utc, revision
            FROM app_user WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public IReadOnlyList<string> PermissionsForRole(string roleId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.code FROM permission p
            JOIN role_permission rp ON rp.permission_id = p.id
            WHERE rp.role_id = $role;
            """;
        command.Parameters.AddWithValue("$role", roleId);
        using var reader = command.ExecuteReader();
        var list = new List<string>();
        while (reader.Read()) list.Add(reader.GetString(0));
        return list;
    }

    public string? RoleName(string roleId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM role WHERE id = $id;";
        command.Parameters.AddWithValue("$id", roleId);
        return command.ExecuteScalar() as string;
    }

    // ---------- users ----------

    public User CreateUser(string userName, string displayName, string passwordHash, string roleId)
    {
        var id = Ids.NewString();
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO app_user (id, user_name, display_name, password_hash, role_id, is_active,
                failed_attempt_count, created_at_utc, updated_at_utc, revision)
            VALUES ($id, $name, $display, $hash, $role, 1, 0, $created, $updated, 1);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$name", userName);
        command.Parameters.AddWithValue("$display", displayName);
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$role", roleId);
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
        return new User
        {
            Id = id,
            UserName = userName,
            DisplayName = displayName,
            PasswordHash = passwordHash,
            RoleId = roleId,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Revision = 1,
        };
    }

    // ---------- devices ----------

    public Device CreateDevice(string userId, string name, string platform, string publicKey)
    {
        var id = Ids.NewString();
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO device (id, user_id, device_name, platform, public_key, paired_at_utc,
                created_at_utc, updated_at_utc, revision)
            VALUES ($id, $user, $name, $platform, $key, $paired, $created, $updated, 1);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$platform", platform);
        command.Parameters.AddWithValue("$key", publicKey);
        command.Parameters.AddWithValue("$paired", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
        return new Device
        {
            Id = id,
            UserId = userId,
            DeviceName = name,
            Platform = platform,
            PublicKey = publicKey,
            PairedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    public Device? FindDevice(string id)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, device_name, platform, public_key, wrapped_dek, paired_at_utc,
                   last_seen_at_utc, revoked_at_utc, revoked_reason, created_at_utc, updated_at_utc,
                   deleted_at_utc, revision, origin_device_id, change_seq
            FROM device WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadDevice(reader) : null;
    }

    public IReadOnlyList<Device> DevicesForUser(string userId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, device_name, platform, public_key, wrapped_dek, paired_at_utc,
                   last_seen_at_utc, revoked_at_utc, revoked_reason, created_at_utc, updated_at_utc,
                   deleted_at_utc, revision, origin_device_id, change_seq
            FROM device WHERE user_id = $user ORDER BY paired_at_utc DESC;
            """;
        command.Parameters.AddWithValue("$user", userId);
        using var reader = command.ExecuteReader();
        var list = new List<Device>();
        while (reader.Read()) list.Add(ReadDevice(reader));
        return list;
    }

    public void RevokeDevice(string deviceId, string reason)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE device SET revoked_at_utc = $now, revoked_reason = $reason, updated_at_utc = $now, revision = revision + 1
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$reason", reason);
        command.Parameters.AddWithValue("$id", deviceId);
        command.ExecuteNonQuery();

        // Record the revocation so every sync call can refuse this device.
        using (var revocation = connection.CreateCommand())
        {
            revocation.CommandText = """
                INSERT INTO device_revocation (id, device_id, revoked_at_utc, reason)
                VALUES ($id, $device, $now, $reason);
                """;
            revocation.Parameters.AddWithValue("$id", Ids.NewString());
            revocation.Parameters.AddWithValue("$device", deviceId);
            revocation.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
            revocation.Parameters.AddWithValue("$reason", reason);
            revocation.ExecuteNonQuery();
        }

        // Revoke all sessions for this device.
        using var revokeSessions = connection.CreateCommand();
        revokeSessions.CommandText = """
            UPDATE device_session SET revoked_at_utc = $now, revoked_reason = $reason, updated_at_utc = $now
            WHERE device_id = $id AND revoked_at_utc IS NULL;
            """;
        revokeSessions.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        revokeSessions.Parameters.AddWithValue("$reason", reason);
        revokeSessions.Parameters.AddWithValue("$id", deviceId);
        revokeSessions.ExecuteNonQuery();
    }

    // ---------- sessions (refresh tokens) ----------

    public (DeviceSession Session, string RefreshToken) CreateSession(string deviceId, string userId, TimeSpan lifetime)
    {
        var id = Ids.NewString();
        var familyId = Ids.NewString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.Add(lifetime);
        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refresh)));

        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO device_session (id, device_id, user_id, refresh_token_hash, family_id,
                issued_at_utc, expires_at_utc, created_at_utc, updated_at_utc)
            VALUES ($id, $device, $user, $hash, $family, $issued, $expires, $created, $updated);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$device", deviceId);
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$hash", hash);
        command.Parameters.AddWithValue("$family", familyId);
        command.Parameters.AddWithValue("$issued", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$expires", expires.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();

        var session = new DeviceSession
        {
            Id = id,
            DeviceId = deviceId,
            UserId = userId,
            RefreshTokenHash = hash,
            FamilyId = familyId,
            IssuedAtUtc = now,
            ExpiresAtUtc = expires,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        return (session, refresh);
    }

    /// <summary>Looks up a session by its raw refresh token.</summary>
    public DeviceSession? FindSessionByRefreshToken(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refreshToken)));
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, device_id, user_id, refresh_token_hash, family_id, issued_at_utc, expires_at_utc,
                   rotated_at_utc, revoked_at_utc, revoked_reason, created_at_utc, updated_at_utc
            FROM device_session WHERE refresh_token_hash = $hash;
            """;
        command.Parameters.AddWithValue("$hash", hash);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var session = ReadSession(reader);
        return session;
    }

    /// <summary>
    /// Rotates a refresh token. Returns the new session on success. If the presented token was
    /// already rotated (reuse), revokes the whole family and returns null.
    /// </summary>
    public (DeviceSession? Session, string? RefreshToken, bool ReuseDetected) RotateRefresh(string refreshToken)
    {
        var reuseDetected = false;
        var session = FindSessionByRefreshToken(refreshToken);
        if (session is null) return (null, null, false);

        var now = DateTimeOffset.UtcNow;
                    if (session.IsRevoked || session.IsExpired(now))
            {
                if (session.IsRevoked) reuseDetected = true;
                return (null, null, reuseDetected);
            }

        // If this token was already rotated, it is a reuse.
        if (session.RotatedAtUtc is not null)
        {
            reuseDetected = true;
            RevokeFamily(session.FamilyId, "reuse_detected");
            return (null, null, reuseDetected);
        }

        // Mark rotated.
        using (var connection = _factory.Open())
        {
            using var mark = connection.CreateCommand();
            mark.CommandText = "UPDATE device_session SET rotated_at_utc = $now, updated_at_utc = $now WHERE id = $id;";
            mark.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
            mark.Parameters.AddWithValue("$id", session.Id);
            mark.ExecuteNonQuery();
        }

        var device = FindDevice(session.DeviceId);
        var user = FindUserById(session.UserId);
        if (device is null || user is null || device.IsRevoked) return (null, null, false);

        var (newSession, newRefresh) = CreateSession(device.Id, user.Id, TimeSpan.FromDays(30));
        using (var connection = _factory.Open())
        {
            using var link = connection.CreateCommand();
            link.CommandText = "UPDATE device_session SET family_id = $f WHERE id = $id;";
            link.Parameters.AddWithValue("$f", session.FamilyId);
            link.Parameters.AddWithValue("$id", newSession.Id);
            link.ExecuteNonQuery();
        }
        newSession = new DeviceSession
        {
            Id = newSession.Id,
            DeviceId = newSession.DeviceId,
            UserId = newSession.UserId,
            RefreshTokenHash = newSession.RefreshTokenHash,
            FamilyId = session.FamilyId,
            IssuedAtUtc = newSession.IssuedAtUtc,
            ExpiresAtUtc = newSession.ExpiresAtUtc,
            RotatedAtUtc = newSession.RotatedAtUtc,
            RevokedAtUtc = newSession.RevokedAtUtc,
            RevokedReason = newSession.RevokedReason,
            CreatedAtUtc = newSession.CreatedAtUtc,
            UpdatedAtUtc = newSession.UpdatedAtUtc,
        };
        return (newSession, newRefresh, false);
    }

    public void RevokeFamily(string familyId, string reason)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE device_session SET revoked_at_utc = $now, revoked_reason = $reason, updated_at_utc = $now
            WHERE family_id = $family AND revoked_at_utc IS NULL;
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$reason", reason);
        command.Parameters.AddWithValue("$family", familyId);
        command.ExecuteNonQuery();
    }

    public void RevokeSession(string sessionId, string reason)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE device_session SET revoked_at_utc = $now, revoked_reason = $reason, updated_at_utc = $now
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$reason", reason);
        command.Parameters.AddWithValue("$id", sessionId);
        command.ExecuteNonQuery();
    }

    // ---------- pairing keys ----------

    public (PairingKey Key, string Code) CreatePairingKey(string createdByUserId, string? targetUserId, int lifetimeMinutes)
    {
        var id = Ids.NewString();
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(lifetimeMinutes <= 0 ? 5 : Math.Min(lifetimeMinutes, 5));
        // CG-XXXX-XXXX Crockford Base32 code, 40 bits of entropy.
        var code = PairingCode.Generate();
        var normalized = PairingCode.Normalize(code);
        var codeHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized)));

        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO pairing_key (id, code_hash, target_user_id, created_by_user_id, expires_at_utc,
                attempt_count, created_at_utc)
            VALUES ($id, $hash, $target, $creator, $expires, 0, $created);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$hash", codeHash);
        command.Parameters.AddWithValue("$target", (object?)targetUserId ?? DBNull.Value);
        command.Parameters.AddWithValue("$creator", createdByUserId);
        command.Parameters.AddWithValue("$expires", expires.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();

        var key = new PairingKey
        {
            Id = id,
            CodeHash = codeHash,
            TargetUserId = targetUserId,
            CreatedByUserId = createdByUserId,
            ExpiresAtUtc = expires,
            AttemptCount = 0,
            CreatedAtUtc = now,
        };
        return (key, code);
    }

    /// <summary>Finds a pairing key whose code matches. Returns null on unknown/expired/used.</summary>
    public PairingKey? FindPairingKeyByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = PairingCode.Normalize(code);
        if (!PairingCode.IsValidShape(normalized)) return null;
        var codeHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized)));
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, code_hash, target_user_id, created_by_user_id, expires_at_utc, used_at_utc,
                   used_by_device_id, attempt_count, created_at_utc
            FROM pairing_key WHERE code_hash = $hash;
            """;
        command.Parameters.AddWithValue("$hash", codeHash);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return ReadPairingKey(reader);
    }

    public void IncrementPairingAttempt(string pairingKeyId)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE pairing_key SET attempt_count = attempt_count + 1 WHERE id = $id;";
        command.Parameters.AddWithValue("$id", pairingKeyId);
        command.ExecuteNonQuery();
    }

    public void MarkPairingUsed(string pairingKeyId, string deviceId)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE pairing_key SET used_at_utc = $now, used_by_device_id = $device WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$device", deviceId);
        command.Parameters.AddWithValue("$id", pairingKeyId);
        command.ExecuteNonQuery();
    }

    // ---------- notifications ----------

    public NotificationQueueItem EnqueueNotification(string userId, string? deviceId, string title, string body,
        string? route, string? payloadJson, int priority)
    {
        var id = Ids.NewString();
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO notification_queue (id, user_id, device_id, title, body, route, payload_json,
                priority, state, created_at_utc)
            VALUES ($id, $user, $device, $title, $body, $route, $payload, $priority, 0, $created);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$device", (object?)deviceId ?? DBNull.Value);
        command.Parameters.AddWithValue("$title", title);
        command.Parameters.AddWithValue("$body", body);
        command.Parameters.AddWithValue("$route", (object?)route ?? DBNull.Value);
        command.Parameters.AddWithValue("$payload", (object?)payloadJson ?? DBNull.Value);
        command.Parameters.AddWithValue("$priority", priority);
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();

        return new NotificationQueueItem
        {
            Id = id,
            UserId = userId,
            DeviceId = deviceId,
            Title = title,
            Body = body,
            Route = route,
            PayloadJson = payloadJson,
            Priority = (NotificationPriority)priority,
            State = NotificationState.Pending,
            CreatedAtUtc = now,
        };
    }

    public IReadOnlyList<NotificationQueueItem> ListNotifications(string userId, int? state)
    {
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        var sql = """
            SELECT id, user_id, device_id, title, body, route, payload_json, priority, state,
                   created_at_utc, delivered_at_utc, acknowledged_at_utc, failed_reason
            FROM notification_queue WHERE user_id = $user
            """;
        if (state is not null) sql += " AND state = $state";
        sql += " ORDER BY created_at_utc DESC;";
        command.CommandText = sql;
        command.Parameters.AddWithValue("$user", userId);
        if (state is not null) command.Parameters.AddWithValue("$state", state.Value);
        using var reader = command.ExecuteReader();
        var list = new List<NotificationQueueItem>();
        while (reader.Read()) list.Add(ReadNotification(reader));
        return list;
    }

    public void AcknowledgeNotification(string id, bool delivered, string? error)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var command = connection.CreateCommand();
        if (delivered)
        {
            command.CommandText = """
                UPDATE notification_queue
                SET state = 2, delivered_at_utc = $now, acknowledged_at_utc = $now
                WHERE id = $id;
                """;
        }
        else
        {
            command.CommandText = """
                UPDATE notification_queue
                SET state = 3, failed_reason = $err
                WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$err", (object?)error ?? DBNull.Value);
        }
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    // ---------- helpers ----------

    private static User ReadUser(SqliteDataReader r)
    {
        return new User
        {
            Id = r.GetString(0),
            UserName = r.GetString(1),
            DisplayName = r.GetString(2),
            PasswordHash = r.GetString(3),
            RoleId = r.GetString(4),
            Email = r.IsDBNull(5) ? null : r.GetString(5),
            IsActive = r.GetInt32(6) == 1,
            FailedAttemptCount = r.GetInt32(7),
            LockedUntilUtc = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(11) ? null : DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(12),
        };
    }

    private static Device ReadDevice(SqliteDataReader r)
    {
        return new Device
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            DeviceName = r.GetString(2),
            Platform = r.GetString(3),
            PublicKey = r.GetString(4),
            WrappedDek = r.IsDBNull(5) ? null : r.GetString(5),
            PairedAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            LastSeenAtUtc = r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture),
            RevokedAtUtc = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            RevokedReason = r.IsDBNull(9) ? null : r.GetString(9),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(12) ? null : DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(13),
            OriginDeviceId = r.IsDBNull(14) ? null : r.GetString(14),
            ChangeSeq = r.GetInt64(15),
        };
    }

    private static DeviceSession ReadSession(SqliteDataReader r)
    {
        return new DeviceSession
        {
            Id = r.GetString(0),
            DeviceId = r.GetString(1),
            UserId = r.GetString(2),
            RefreshTokenHash = r.GetString(3),
            FamilyId = r.GetString(4),
            IssuedAtUtc = DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
            ExpiresAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            RotatedAtUtc = r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture),
            RevokedAtUtc = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            RevokedReason = r.IsDBNull(9) ? null : r.GetString(9),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
        };
    }

    private static PairingKey ReadPairingKey(SqliteDataReader r)
    {
        return new PairingKey
        {
            Id = r.GetString(0),
            CodeHash = r.GetString(1),
            TargetUserId = r.IsDBNull(2) ? null : r.GetString(2),
            CreatedByUserId = r.GetString(3),
            ExpiresAtUtc = DateTimeOffset.Parse(r.GetString(4), CultureInfo.InvariantCulture),
            UsedAtUtc = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
            UsedByDeviceId = r.IsDBNull(6) ? null : r.GetString(6),
            AttemptCount = r.GetInt32(7),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
        };
    }

    private static NotificationQueueItem ReadNotification(SqliteDataReader r)
    {
        return new NotificationQueueItem
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            DeviceId = r.IsDBNull(2) ? null : r.GetString(2),
            Title = r.GetString(3),
            Body = r.GetString(4),
            Route = r.IsDBNull(5) ? null : r.GetString(5),
            PayloadJson = r.IsDBNull(6) ? null : r.GetString(6),
            Priority = (NotificationPriority)r.GetInt32(7),
            State = (NotificationState)r.GetInt32(8),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            DeliveredAtUtc = r.IsDBNull(10) ? null : DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            AcknowledgedAtUtc = r.IsDBNull(11) ? null : DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            FailedReason = r.IsDBNull(12) ? null : r.GetString(12),
        };
    }
}

