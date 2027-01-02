using MChub.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Services;

public sealed record AchievementDto(
    string Key,
    string Name,
    string Description,
    string? Small,
    bool Hidden,
    bool Unlocked,
    DateTimeOffset? UnlockedAt,
    int Progress,
    int Goal);

public sealed record GrowthSnapshot(
    int Level,
    int Experience,
    int InLevel,
    int Need,
    int LevelExp,
    bool TodayActive,
    bool TodayChat,
    bool TodayWorld,
    int ChatCount,
    int WorldMinutes,
    IReadOnlyList<AchievementDto> Achievements,
    int UnlockedCount,
    int TotalCount);

/// <summary>
/// v9.0 成长与玩法：经验来源、等级公式、成就系统。
/// 升级所需经验：y = 50x + 10（x ≤ 9）/ y = 100（x ≥ 9），x = 当前等级。
/// 经验来源（每日首次触发才发）：活跃天 +10~20；当日与好友互发 10 条消息 +10；
/// 当日打开世界累计 5 分钟 +10；成为 Support 一次性 +200。
/// </summary>
public static class GrowthService
{
    public const int ActiveMin = 10;
    public const int ActiveMax = 20;
    public const int ChatDaily = 10;
    public const int ChatNeed = 10;
    public const int WorldDaily = 10;
    public const int WorldNeedMinutes = 5;
    public const int SupportOneTime = 200;

    public static readonly string[] EventKeys = ["click", "overlay", "theme"];

    public static int NeedForLevel(int level) => level <= 9 ? 50 * level + 10 : 100;

    /// <summary>按累计经验换算等级与当前等级内进度。</summary>
    public static (int Level, int InLevel, int Need) Describe(int experience)
    {
        var level = 1;
        var remaining = Math.Max(0, experience);
        while (level < 9999 && remaining >= NeedForLevel(level))
        {
            remaining -= NeedForLevel(level);
            level++;
        }

        return (level, remaining, NeedForLevel(level));
    }

    public static string DayKey(DateTimeOffset now) => ChinaTime.ToDate(now).ToString("yyyy-MM-dd");

    private static async Task<bool> TryGrantAsync(AppDbContext db, User user, string kind, string dayKey, int amount, DateTimeOffset now)
    {
        if (amount <= 0)
        {
            return false;
        }

        if (await db.ExpGrants.AnyAsync(g => g.UserId == user.Id && g.Kind == kind && g.DayKey == dayKey))
        {
            return false;
        }

        db.ExpGrants.Add(new ExpGrant
        {
            UserId = user.Id,
            Kind = kind,
            DayKey = dayKey,
            Amount = amount,
            CreatedAt = now,
        });
        user.Experience = Math.Max(0, user.Experience + amount);
        user.Level = Describe(user.Experience).Level;
        return true;
    }

    /// <summary>活跃天：每日首次活动（登录 / 拉取 /api/me / /api/growth）随机 +10~20。</summary>
    public static async Task<int> ActiveAsync(AppDbContext db, User user, DateTimeOffset now)
    {
        var amount = Random.Shared.Next(ActiveMin, ActiveMax + 1);
        return await TryGrantAsync(db, user, "active", DayKey(now), amount, now) ? amount : 0;
    }

    private static async Task<List<Guid>> FriendIdsAsync(AppDbContext db, Guid userId)
    {
        var rows = await db.FriendRequests.AsNoTracking()
            .Where(f => f.Status == "accepted" && (f.FromUserId == userId || f.ToUserId == userId))
            .Select(f => new { f.FromUserId, f.ToUserId })
            .ToListAsync();
        return rows.Select(r => r.FromUserId == userId ? r.ToUserId : r.FromUserId).Distinct().ToList();
    }

    /// <summary>当日发给好友的私聊消息条数（用于「互发 10 条消息 +10」）。</summary>
    public static async Task<int> ChatCountTodayAsync(AppDbContext db, Guid userId, DateTimeOffset now)
    {
        var friends = await FriendIdsAsync(db, userId);
        if (friends.Count == 0)
        {
            return 0;
        }

        var today = ChinaTime.ToDate(now);
        var start = ChinaTime.StartOfDayUtc(today);
        var end = ChinaTime.StartOfNextDayUtc(today);
        // SQLite 的 EF 提供程序无法在 SQL 里比较 DateTimeOffset，也无法翻译 List<Guid>.Contains(列)：
        // 先按发送者取出（收件人 + 时间），再在内存里过滤好友与当日窗口。
        var rows = await db.ChatMessages.AsNoTracking()
            .Where(m => m.FromUserId == userId)
            .Select(m => new { m.ToUserId, m.SentAt })
            .ToListAsync();
        return rows.Count(r => friends.Contains(r.ToUserId) && r.SentAt >= start && r.SentAt < end);
    }

    /// <summary>发送私聊后调用：当日与好友互发满 10 条且当日未发过 → +10。</summary>
    public static async Task<int> ChatAsync(AppDbContext db, Guid userId, DateTimeOffset now)
    {
        var count = await ChatCountTodayAsync(db, userId, now);
        if (count < ChatNeed)
        {
            return 0;
        }

        if (await db.ExpGrants.AnyAsync(g => g.UserId == userId && g.Kind == "chat" && g.DayKey == DayKey(now)))
        {
            return 0;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return 0;
        }

        return await TryGrantAsync(db, user, "chat", DayKey(now), ChatDaily, now) ? ChatDaily : 0;
    }

    /// <summary>上报「打开世界」分钟数；当日累计满 5 分钟且未发过 → +10。</summary>
    public static async Task<(int TodayMinutes, int Granted)> WorldAsync(AppDbContext db, User user, int minutes, DateTimeOffset now)
    {
        var dayKey = DayKey(now);
        if (!string.Equals(user.WorldDateKey, dayKey, StringComparison.Ordinal))
        {
            user.WorldDateKey = dayKey;
            user.WorldMinutesToday = 0;
        }

        user.WorldMinutesToday = Math.Clamp(user.WorldMinutesToday + Math.Clamp(minutes, 1, 120), 0, 24 * 60);
        var granted = 0;
        if (user.WorldMinutesToday >= WorldNeedMinutes)
        {
            granted = await TryGrantAsync(db, user, "world", dayKey, WorldDaily, now) ? WorldDaily : 0;
        }

        return (user.WorldMinutesToday, granted);
    }

    /// <summary>成为 Support 时一次性 +200（每个用户只发一次）。</summary>
    public static async Task<int> SupportAsync(AppDbContext db, User user, DateTimeOffset now)
    {
        return await TryGrantAsync(db, user, "support", "once", SupportOneTime, now) ? SupportOneTime : 0;
    }

    // ---------------- 成就 ----------------

    public sealed record AchievementDef(string Key, string Name, string Description, string? Small, bool Hidden, int Goal, string Metric);

    /// <summary>手稿 18 项中保留的可实现项（去掉划掉的与处罚类 11–15，共 12 项；18 为隐藏成就）。</summary>
    public static readonly AchievementDef[] Defs =
    [
        new("hub_guardian", "Hub 守护者", "累积登录 30 天（MChub 在运行就算）", null, false, 30, "active_days"),
        new("rising_star", "渐入佳境", "Hub 等级达到 10 级", null, false, 10, "level"),
        new("friend_power", "高朋满座", "拥有 10 个好友", null, false, 10, "friends"),
        new("social_master", "社交达人", "与好友互发 100 条消息", "你的实力有我们认可了", false, 100, "chat_sent"),
        new("hub_helper", "Hub 协助者", "在 MChub 的 GitHub 反馈一个 issue 并被标记完成（提交 issue 链接，管理员审核后授予）", null, false, 1, "manual"),
        new("big_star", "大明星", "超过 200 条不同人的好友申请", "出名也有烦心", false, 200, "friend_requests"),
        new("idle_master", "俺可真闲", "在任意界面连点 100 下鼠标 / 任意键", null, false, 100, "click"),
        new("new_world", "新大陆", "打开游戏内叠加界面", null, false, 1, "overlay"),
        new("thanks", "感谢支持", "去爱发电打赏一下；累计启动 50 次游戏", null, false, 50, "launches"),
        new("poor_youth", "莫欺少年穷", "启动 300 次游戏 / 世界", null, false, 300, "launches"),
        new("support_fan", "Support 专属，我喜欢", "绑定 Support 支持者", null, false, 1, "support"),
        new("blue_boring", "蓝色，很枯燥吧", "隐藏成就：在设置里更换主题 / 调色 3 次", null, true, 3, "theme"),
    ];

    /// <summary>计算各成就的进度并解锁达标项；返回本次新解锁的成就（已保存由调用方负责）。</summary>
    public static async Task<List<AchievementDto>> EvaluateAsync(AppDbContext db, User user, DateTimeOffset now)
    {
        var unlocked = await db.UserAchievements.AsNoTracking()
            .Where(a => a.UserId == user.Id)
            .ToDictionaryAsync(a => a.Key, a => a.UnlockedAt);

        var metrics = new Dictionary<string, int>();
        var newOnes = new List<AchievementDto>();

        foreach (var def in Defs)
        {
            if (unlocked.ContainsKey(def.Key))
            {
                continue;
            }

            if (def.Metric == "manual")
            {
                // 管理员/人工授予类成就（如 hub_helper），不参与自动评估。
                continue;
            }

            if (!metrics.TryGetValue(def.Metric, out var value))
            {
                value = await MetricAsync(db, user, def.Metric, now);
                metrics[def.Metric] = value;
            }

            if (value < def.Goal)
            {
                continue;
            }

            var nowUnlock = DateTimeOffset.UtcNow;
            db.UserAchievements.Add(new UserAchievement { UserId = user.Id, Key = def.Key, UnlockedAt = nowUnlock });
            unlocked[def.Key] = nowUnlock;
            var small = def.Small is null ? string.Empty : $" {def.Small}";
            db.AppNotifications.Add(new AppNotification
            {
                UserId = user.Id,
                Type = "achievement",
                Title = $"成就解锁：{def.Name}",
                Body = def.Hidden
                    ? $"你解锁了隐藏成就「{def.Name}」。"
                    : $"你解锁了成就「{def.Name}」——{def.Description}。{small}",
                RelatedId = def.Key,
                CreatedAt = nowUnlock,
            });
            newOnes.Add(ToDto(def, unlocked[def.Key], value));
        }

        return newOnes;
    }

    /// <summary>人工授予类成就（如 hub_helper）：直接写入解锁记录并发送站内通知；已解锁返回 false。</summary>
    public static async Task<bool> GrantManualAsync(AppDbContext db, User user, string key, DateTimeOffset now)
    {
        var def = Defs.FirstOrDefault(d => d.Key == key);
        if (def is null)
        {
            return false;
        }

        var exists = await db.UserAchievements.AsNoTracking().AnyAsync(a => a.UserId == user.Id && a.Key == key);
        if (exists)
        {
            return false;
        }

        db.UserAchievements.Add(new UserAchievement { UserId = user.Id, Key = key, UnlockedAt = now });
        db.AppNotifications.Add(new AppNotification
        {
            UserId = user.Id,
            Type = "achievement",
            Title = $"成就解锁：{def.Name}",
            Body = $"你解锁了成就「{def.Name}」——{def.Description}。",
            RelatedId = def.Key,
            CreatedAt = now,
        });
        return true;
    }

    private static async Task<int> MetricAsync(AppDbContext db, User user, string metric, DateTimeOffset now)
    {
        switch (metric)
        {
            case "active_days":
                return await db.ExpGrants.AsNoTracking()
                    .Where(g => g.UserId == user.Id && g.Kind == "active")
                    .Select(g => g.DayKey)
                    .Distinct()
                    .CountAsync();
            case "level":
                return Describe(user.Experience).Level;
            case "friends":
                return (await FriendIdsAsync(db, user.Id)).Count;
            case "chat_sent":
                return await db.ChatMessages.AsNoTracking().CountAsync(m => m.FromUserId == user.Id);
            case "friend_requests":
                return await db.FriendRequests.AsNoTracking()
                    .Where(f => f.ToUserId == user.Id)
                    .Select(f => f.FromUserId)
                    .Distinct()
                    .CountAsync();
            case "launches":
                return user.GameLaunches;
            case "support":
                return AccountState.IsSupportActive(user, now) || user.IsSupport ? 1 : 0;
            case "click":
            case "overlay":
            case "theme":
                return await db.AchievementEvents.AsNoTracking()
                    .Where(e => e.UserId == user.Id && e.Key == metric)
                    .Select(e => e.Count)
                    .FirstOrDefaultAsync();
            default:
                return 0;
        }
    }

    private static AchievementDto ToDto(AchievementDef def, DateTimeOffset? unlockedAt, int progress)
        => new(def.Key, def.Name, def.Description, def.Small, def.Hidden, unlockedAt is not null, unlockedAt, Math.Min(progress, def.Goal), def.Goal);

    /// <summary>记录 click / overlay / theme 事件次数并评估成就（调用方 SaveChangesAsync）。</summary>
    public static async Task<int> RecordEventAsync(AppDbContext db, User user, string key, int delta, DateTimeOffset now)
    {
        var ev = await db.AchievementEvents.FirstOrDefaultAsync(e => e.UserId == user.Id && e.Key == key);
        if (ev is null)
        {
            ev = new AchievementEvent { UserId = user.Id, Key = key, Count = 0, UpdatedAt = now };
            db.AchievementEvents.Add(ev);
        }

        ev.Count = Math.Clamp(ev.Count + Math.Clamp(delta, 1, 1000), 0, 1_000_000);
        ev.UpdatedAt = now;
        return ev.Count;
    }

    /// <summary>生成成长快照（会顺带发放「活跃天」经验并评估成就）。</summary>
    public static async Task<GrowthSnapshot> SnapshotAsync(AppDbContext db, User user, DateTimeOffset now)
    {
        var dayKey = DayKey(now);
        await ActiveAsync(db, user, now);
        await EvaluateAsync(db, user, now);
        await db.SaveChangesAsync();

        var (level, inLevel, need) = Describe(user.Experience);
        if (user.Level != level)
        {
            user.Level = level;
            await db.SaveChangesAsync();
        }

        var active = await db.ExpGrants.AsNoTracking().AnyAsync(g => g.UserId == user.Id && g.Kind == "active" && g.DayKey == dayKey);
        var chat = await db.ExpGrants.AsNoTracking().AnyAsync(g => g.UserId == user.Id && g.Kind == "chat" && g.DayKey == dayKey);
        var world = await db.ExpGrants.AsNoTracking().AnyAsync(g => g.UserId == user.Id && g.Kind == "world" && g.DayKey == dayKey);
        var chatCount = await ChatCountTodayAsync(db, user.Id, now);
        var worldMinutes = string.Equals(user.WorldDateKey, dayKey, StringComparison.Ordinal) ? user.WorldMinutesToday : 0;

        var unlocked = await db.UserAchievements.AsNoTracking()
            .Where(a => a.UserId == user.Id)
            .ToDictionaryAsync(a => a.Key, a => a.UnlockedAt);

        var list = new List<AchievementDto>();
        var metrics = new Dictionary<string, int>();
        foreach (var def in Defs)
        {
            if (!metrics.TryGetValue(def.Metric, out var value))
            {
                value = await MetricAsync(db, user, def.Metric, now);
                metrics[def.Metric] = value;
            }

            unlocked.TryGetValue(def.Key, out var at);
            list.Add(ToDto(def, unlocked.ContainsKey(def.Key) ? at : null, value));
        }

        return new GrowthSnapshot(
            level,
            user.Experience,
            inLevel,
            need,
            need,
            active,
            chat,
            world,
            chatCount,
            worldMinutes,
            list,
            list.Count(a => a.Unlocked),
            Defs.Length);
    }

}
