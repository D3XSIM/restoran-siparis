using System.Collections.Concurrent;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Security;

/// <summary>Admin oturumları ve yanlış şifre bekletmesi. Bellekte tutulur.</summary>
public class AdminSessions(TimeProvider time)
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    private const int FreeAttempts = 5;
    private static readonly TimeSpan MaxLock = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, (int DeviceId, DateTimeOffset LastUsed)> _sessions = new();
    private readonly Lock _attemptLock = new();
    private int _failures;
    private DateTimeOffset _lockedUntil;

    public string Open(int deviceId)
    {
        var token = Secrets.NewToken();
        _sessions[Secrets.HashToken(token)] = (deviceId, time.GetUtcNow());
        return token;
    }

    public bool Touch(string? token, int deviceId)
    {
        if (string.IsNullOrEmpty(token)) return false;
        var key = Secrets.HashToken(token);
        if (!_sessions.TryGetValue(key, out var session) || session.DeviceId != deviceId) return false;

        var now = time.GetUtcNow();
        if (now - session.LastUsed > IdleTimeout)
        {
            _sessions.TryRemove(key, out _);
            return false;
        }
        _sessions[key] = (deviceId, now);
        return true;
    }

    public void Close(string? token)
    {
        if (!string.IsNullOrEmpty(token)) _sessions.TryRemove(Secrets.HashToken(token), out _);
    }

    public void CloseAll() => _sessions.Clear();

    /// <summary>Gizli bilgiyi dener; beşinci yanlıştan sonra her denemede süresi katlanan bir bekleme uygular.</summary>
    public void Attempt(Func<bool> verify, string failureMessage)
    {
        lock (_attemptLock)
        {
            var now = time.GetUtcNow();
            if (now < _lockedUntil)
            {
                var seconds = (int)Math.Ceiling((_lockedUntil - now).TotalSeconds);
                throw new AppException(429, $"Çok fazla yanlış deneme. {seconds} saniye sonra tekrar deneyin.");
            }
            if (verify())
            {
                _failures = 0;
                return;
            }
            _failures++;
            if (_failures >= FreeAttempts)
            {
                var wait = TimeSpan.FromSeconds(30 * Math.Pow(2, Math.Min(_failures - FreeAttempts, 10)));
                _lockedUntil = now + (wait < MaxLock ? wait : MaxLock);
            }
        }
        throw AppException.BadRequest(failureMessage);
    }
}
