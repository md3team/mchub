using System.Collections.Concurrent;

namespace MChub.Server.Services;

/// <summary>
/// 管理站登录限流：同一 IP 连续 10 次失败 → 锁定 15 分钟；成功登录后清零。
/// </summary>
public static class AdminLoginLimiter
{
    public const int MaxFailures = 10;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private sealed class Entry
    {
        public int Failures;
        public DateTimeOffset LockedUntil;
    }

    private static readonly ConcurrentDictionary<string, Entry> Map = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    public static bool IsLocked(string ip, out int retryAfterSeconds)
    {
        retryAfterSeconds = 0;
        lock (Gate)
        {
            if (!Map.TryGetValue(ip, out var entry) || entry.LockedUntil <= DateTimeOffset.UtcNow)
            {
                return false;
            }

            retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((entry.LockedUntil - DateTimeOffset.UtcNow).TotalSeconds));
            return true;
        }
    }

    public static void RecordFailure(string ip)
    {
        lock (Gate)
        {
            if (!Map.TryGetValue(ip, out var entry))
            {
                entry = new Entry();
                Map[ip] = entry;
            }

            var now = DateTimeOffset.UtcNow;
            if (entry.LockedUntil > now)
            {
                return;
            }

            entry.Failures++;
            if (entry.Failures >= MaxFailures)
            {
                entry.LockedUntil = now.Add(LockDuration);
                entry.Failures = 0;
            }
        }
    }

    public static void RecordSuccess(string ip)
    {
        lock (Gate)
        {
            Map.TryRemove(ip, out _);
        }
    }
}
