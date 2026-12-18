using System.Collections.Concurrent;
using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Security;

/// <summary>QR koddaki tek kullanımlık eşleştirme kodları. Program kapanınca hepsi geçersiz olur.</summary>
public class PairingService(TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, (DeviceRole Role, DateTimeOffset ExpiresAt)> _codes = new();

    public (string Code, DateTimeOffset ExpiresAt) Create(DeviceRole role)
    {
        var now = time.GetUtcNow();
        foreach (var expired in _codes.Where(c => c.Value.ExpiresAt <= now)) _codes.TryRemove(expired.Key, out _);

        var code = Secrets.NewToken();
        var expiresAt = now + Lifetime;
        _codes[code] = (role, expiresAt);
        return (code, expiresAt);
    }

    public DeviceRole? Redeem(string? code) =>
        code is not null && _codes.TryRemove(code, out var entry) && entry.ExpiresAt > time.GetUtcNow() ? entry.Role : null;
}
