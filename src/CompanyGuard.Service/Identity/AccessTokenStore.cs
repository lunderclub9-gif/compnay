using System.Collections.Concurrent;
using System.Security.Cryptography;
using CompanyGuard.Domain;

namespace CompanyGuard.Service.Identity;

/// <summary>
/// In-memory access-token store. Access tokens are short-lived (15 minutes) and never persisted,
/// matching V1.2 §8. A restart invalidates them; the refresh token re-issues one.
/// </summary>
public sealed class AccessTokenStore
{
    private sealed record Entry(string UserId, string DeviceId, DateTimeOffset ExpiresAtUtc);

    private readonly ConcurrentDictionary<string, Entry> _tokens = new(StringComparer.Ordinal);

    public string Issue(string userId, string deviceId, TimeSpan lifetime)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _tokens[token] = new Entry(userId, deviceId, DateTimeOffset.UtcNow.Add(lifetime));
        return token;
    }

    public (string UserId, string DeviceId)? Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        if (!_tokens.TryGetValue(token, out var entry)) return null;
        if (DateTimeOffset.UtcNow >= entry.ExpiresAtUtc)
        {
            _tokens.TryRemove(token, out _);
            return null;
        }
        return (entry.UserId, entry.DeviceId);
    }

    public void Revoke(string token) => _tokens.TryRemove(token, out _);

    public void RevokeForDevice(string deviceId)
    {
        foreach (var pair in _tokens)
        {
            if (pair.Value.DeviceId == deviceId) _tokens.TryRemove(pair.Key, out _);
        }
    }
}
