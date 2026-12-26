using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Endpoints;

namespace MChub.Server.Services;

/// <summary>账号状态判定（封禁 / 禁言 / 注销 / Support 有效期），v7.2 管理员管理站。</summary>
public static class AccountState
{
    public static bool IsDeleted(User u) => u.DeletedAt is not null;

    public static bool IsBannedActive(User u, DateTimeOffset now)
        => u.IsBanned && (u.BannedUntil is null || u.BannedUntil > now);

    public static bool IsMutedActive(User u, DateTimeOffset now)
        => u.IsMuted && (u.MutedUntil is null || u.MutedUntil > now);

    public static bool IsSupportActive(User u, DateTimeOffset now)
        => u.IsSupport && (u.SupportExpiresAt is null || u.SupportExpiresAt > now);

    /// <summary>把剩余时长格式化成“X 天 Y 小时 / Y 小时 Z 分钟 / Z 分钟”。</summary>
    public static string FormatRemaining(DateTimeOffset? until, DateTimeOffset now)
    {
        if (until is null)
        {
            return "永久";
        }

        var span = until.Value - now;
        if (span <= TimeSpan.Zero)
        {
            return "即将到期";
        }

        if (span.TotalDays >= 1)
        {
            var days = (int)Math.Floor(span.TotalDays);
            var hours = span.Hours;
            return hours > 0 ? $"{days} 天 {hours} 小时" : $"{days} 天";
        }

        if (span.TotalHours >= 1)
        {
            var hours = (int)Math.Floor(span.TotalHours);
            return span.Minutes > 0 ? $"{hours} 小时 {span.Minutes} 分钟" : $"{hours} 小时";
        }

        return $"{Math.Max(1, (int)Math.Ceiling(span.TotalMinutes))} 分钟";
    }
}

/// <summary>Support 有效期维护：到期自动失效（免费主题重新锁定）。</summary>
public static class SupportLifecycle
{
    /// <summary>到期后把 IsSupport 置为 false 并清空到期时间；返回是否有改动。</summary>
    public static bool Normalize(User user, DateTimeOffset now)
    {
        if (user.IsSupport && user.SupportExpiresAt is { } exp && exp <= now)
        {
            user.IsSupport = false;
            user.SupportExpiresAt = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 计算开通/续期后的到期时间。days 为空 = 永久。
    /// 原有永久 Support 或已过期时从现在起算；仍在有效期内则从原到期时间顺延。
    /// </summary>
    public static DateTimeOffset? ComputeExpiry(User user, int? days, DateTimeOffset now)
    {
        if (days is null)
        {
            return null;
        }

        var baseTime = user.IsSupport && user.SupportExpiresAt is { } cur && cur > now ? cur : now;
        return baseTime.AddDays(Math.Max(1, days.Value));
    }
}

/// <summary>管理员操作日志写入。</summary>
public static class AdminAudit
{
    public static void Add(
        AppDbContext db,
        User admin,
        string action,
        string targetType,
        string targetId,
        string targetName,
        string reason,
        string? detail = null)
    {
        db.AdminAuditLogs.Add(new AdminAuditLog
        {
            AdminId = admin.Id,
            AdminName = admin.Username,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            TargetName = targetName,
            Reason = reason.Trim(),
            Detail = detail,
            CreatedAt = DateTimeOffset.UtcNow,
        });
    }
}

public static class AdminGuard
{
    /// <summary>管理端点统一鉴权：未登录 401；非管理员 403。同时校验注销 / 封禁 / 令牌版本。</summary>
    public static async Task<(User? Admin, IResult? Error)> RequireAsync(HttpContext context, AppDbContext db)
    {
        if (context.GetUserId() is not { } me)
        {
            return (null, Results.Unauthorized());
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
        if (user is null || AccountState.IsDeleted(user))
        {
            return (null, Results.Unauthorized());
        }

        if (!AdminConfig.IsAdmin(user))
        {
            return (null, Results.Json(new { message = "仅管理员可访问该功能。" }, statusCode: 403));
        }

        return (user, null);
    }

    /// <summary>判断某个目标账号是否是受保护的管理员账号。</summary>
    public static bool IsProtectedAdmin(User target) => AdminConfig.IsAdmin(target);
}
