using MChub.Server.Data;

namespace MChub.Server.Services;

/// <summary>
/// 每日登录经验（v7.0）：每个自然日（UTC+8）首次登录自动到账；普通 +10，Support +15（10 + 5）。
/// 仅发放经验，不做升级公式 / 进度条。
/// </summary>
public static class DailyExp
{
    public const int NormalExp = 10;
    public const int SupportExtra = 5;

    /// <summary>返回本次是否发放了经验；当日已发放则返回 false。</summary>
    public static bool Grant(AppDbContext db, User user)
    {
        var key = ChinaTime.Today.ToString("yyyy-MM-dd");
        if (string.Equals(user.LastExpGrantDate, key, StringComparison.Ordinal))
        {
            return false;
        }

        var add = NormalExp + (user.IsSupport ? SupportExtra : 0);
        user.Experience += add;
        user.LastExpGrantDate = key;
        user.LastSeenAt = DateTimeOffset.UtcNow;
        return true;
    }
}
