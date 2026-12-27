using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;

namespace MChub.Server.Services;

public sealed record OverseasOutcome(int Strikes, string? Notice);

/// <summary>v8.0 合规核心：A/B/C/D 处罚（含自动升级）、IP 封禁、境外 IP 三振、短时请求限流。</summary>
public static class Compliance
{
    public static readonly string[] LevelOrder = { "A", "B", "C", "D" };

    public static bool IsLevel(string? level) => level is "A" or "B" or "C" or "D";

    public static string LevelTitle(string level) => level switch
    {
        "A" => "A 类处罚（封号）",
        "B" => "B 类处罚（停用在线功能）",
        "C" => "C 类处罚（禁言）",
        _ => "D 类处罚（警告）",
    };

    public static string SourceLabel(string? source) => source switch
    {
        "admin" => "管理员处罚",
        "overseas" => "境外 IP 三振",
        "auto-b" => "自动升级（累计 2 次 B 类）",
        "auto-d" => "自动升级（累计 3 次 D 类）",
        "auto-punish" => "同 IP 关联账号自动封禁",
        "rate" => "短时请求过多（临时）",
        _ => source ?? string.Empty,
    };

    public static bool IsPunishmentActive(Punishment p, DateTimeOffset now)
        => p.RevokedAt is null && (p.Level != "C" || p.ExpiresAt is null || p.ExpiresAt > now);

    public static string Trim(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var t = text.Trim();
        return t.Length <= max ? t : t[..max];
    }

    /// <summary>写入一条处罚并联动账号状态、站内通知；随后检查自动升级（B×2→A、D×3→C）与同 IP 关联账号封禁。</summary>
    public static async Task<List<Punishment>> ApplyAsync(
        AppDbContext db,
        User target,
        string level,
        string reason,
        string? evidenceText,
        string? evidenceUrl,
        DateTimeOffset? expiresAt,
        string source,
        Guid? adminId,
        string? adminName,
        DateTimeOffset now)
    {
        var created = new List<Punishment>();
        var first = await CreateOneAsync(db, target, level, reason, evidenceText, evidenceUrl, expiresAt, source, adminId, adminName, now);
        created.Add(first);
        await db.SaveChangesAsync();

        if (level == "B")
        {
            var activeB = await db.Punishments.CountAsync(p => p.UserId == target.Id && p.Level == "B" && p.RevokedAt == null);
            var hasA = await db.Punishments.AnyAsync(p => p.UserId == target.Id && p.Level == "A" && p.RevokedAt == null);
            if (activeB >= 2 && !hasA)
            {
                var a = await CreateOneAsync(db, target, "A", $"累计 2 次 B 类处罚，自动升级为 A 类封号（最近原因：{Trim(reason, 160)}）", evidenceText, evidenceUrl, null, "auto-b", null, "系统", now);
                created.Add(a);
                await db.SaveChangesAsync();
                AuditSystem(db, "user.auto-ban", "user", target.Id.ToString(), target.Username, a.Reason);
            }
        }
        else if (level == "D")
        {
            var lastC = await db.Punishments.Where(p => p.UserId == target.Id && p.Level == "C" && p.RevokedAt == null).Select(p => p.CreatedAt).ToListAsync();
            DateTimeOffset? lastCTime = lastC.Count == 0 ? null : lastC.Max();
            var dCount = (await db.Punishments.Where(p => p.UserId == target.Id && p.Level == "D" && p.RevokedAt == null).Select(p => p.CreatedAt).ToListAsync())
                .Count(t => lastCTime is null || t > lastCTime.Value);
            if (dCount >= 3)
            {
                var c = await CreateOneAsync(db, target, "C", $"累计 3 次 D 类处罚，自动升级为 C 类禁言（1 天）（最近原因：{Trim(reason, 160)}）", evidenceText, evidenceUrl, now.AddDays(1), "auto-d", null, "系统", now);
                created.Add(c);
                await db.SaveChangesAsync();
                AuditSystem(db, "user.auto-mute", "user", target.Id.ToString(), target.Username, c.Reason);
            }
        }

        if (level is "A" or "B")
        {
            var ips = new[] { target.LastIp, target.RegisterIp }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct().ToList();
            foreach (var ip in ips)
            {
                await CheckIpBanAsync(db, ip, now);
            }
        }

        return created;
    }

    private static async Task<Punishment> CreateOneAsync(
        AppDbContext db, User target, string level, string reason, string? evidenceText, string? evidenceUrl,
        DateTimeOffset? expiresAt, string source, Guid? adminId, string? adminName, DateTimeOffset now)
    {
        var p = new Punishment
        {
            UserId = target.Id,
            Level = level,
            Reason = Trim(reason, 500),
            EvidenceText = string.IsNullOrWhiteSpace(evidenceText) ? null : Trim(evidenceText, 1000),
            EvidenceUrl = evidenceUrl,
            Source = source,
            AdminId = adminId,
            AdminName = adminName,
            CreatedAt = now,
            ExpiresAt = level == "C" ? expiresAt : null,
        };
        db.Punishments.Add(p);

        switch (level)
        {
            case "A":
                target.IsBanned = true;
                target.BannedUntil = null;
                target.BanReason = Trim("A 类处罚：" + reason, 120);
                target.TokenVersion++;
                target.OnlineRestricted = false;
                target.OnlineRestrictedAt = null;
                target.OnlineRestrictedReason = null;
                break;
            case "B":
                if (!target.IsBanned)
                {
                    target.OnlineRestricted = true;
                    target.OnlineRestrictedAt = now;
                    target.OnlineRestrictedReason = Trim(reason, 160);
                }
                break;
            case "C":
                target.IsMuted = true;
                target.MutedUntil = expiresAt;
                target.MuteReason = Trim(reason, 120);
                break;
        }

        db.AppNotifications.Add(new AppNotification
        {
            UserId = target.Id,
            Type = "punishment",
            Title = Trim("处罚通知：" + LevelTitle(level), 120),
            Body = BuildPunishBody(p, now),
            RelatedId = p.Id.ToString("N"),
            CreatedAt = now,
        });
        return p;
    }

    private static string BuildPunishBody(Punishment p, DateTimeOffset now)
    {
        var when = ChinaTime.Format(now, "yyyy-MM-dd HH:mm");
        switch (p.Level)
        {
            case "A":
                return $"你因「{p.Reason}」被处以 A 类处罚：封号（永久）。处罚时间：{when}（UTC+8）。如对处罚有异议，请通过站内邮箱联系 MD3 官方。";
            case "B":
                return $"你因「{p.Reason}」被处以 B 类处罚：停用在线功能（加好友除外）。累计 2 次 B 类处罚将自动升级为 A 类封号。处罚时间：{when}（UTC+8）。如对处罚有异议，请通过站内邮箱联系 MD3 官方。";
            case "C":
                return $"你因「{p.Reason}」被处以 C 类处罚：禁言（{(p.ExpiresAt is null ? "永久" : "至 " + ChinaTime.Format(p.ExpiresAt.Value, "yyyy-MM-dd HH:mm"))}）。禁言期间不能发送私聊、群聊、好友请求与贴吧发言。处罚时间：{when}（UTC+8）。";
            default:
                return $"你因「{p.Reason}」被处以 D 类处罚：警告。累计 3 次 D 类处罚将自动升级为 C 类禁言（默认 1 天）。处罚时间：{when}（UTC+8）。请遵守《MD3 MChub 社区规则》。";
        }
    }

    /// <summary>撤销一条处罚并重算账号状态（封禁/在线限制/禁言）。</summary>
    public static async Task RevokeAsync(AppDbContext db, Punishment p, User target, string reason, DateTimeOffset now)
    {
        p.RevokedAt = now;
        p.RevokeReason = Trim(reason, 500);
        await db.SaveChangesAsync();
        await RecomputeAsync(db, target, now);
        db.AppNotifications.Add(new AppNotification
        {
            UserId = target.Id,
            Type = "punishment",
            Title = "处罚已撤销",
            Body = $"管理员已撤销你的 {p.Level} 类处罚（{p.Reason}）。原因：{Trim(reason, 300)}。",
            RelatedId = p.Id.ToString("N"),
            CreatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>按当前未撤销的处罚记录重算用户的封禁 / 在线限制 / 禁言状态。</summary>
    public static async Task RecomputeAsync(AppDbContext db, User target, DateTimeOffset now)
    {
        var list = await db.Punishments.Where(p => p.UserId == target.Id && p.RevokedAt == null).ToListAsync();

        var a = list.Where(p => p.Level == "A").OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        if (a is null)
        {
            if (target.IsBanned)
            {
                target.IsBanned = false;
                target.BannedUntil = null;
                target.BanReason = null;
                target.TokenVersion++;
            }
        }
        else
        {
            target.IsBanned = true;
            target.BannedUntil = null;
            target.BanReason = Trim("A 类处罚：" + a.Reason, 120);
        }

        var b = list.Where(p => p.Level == "B").OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        if (b is null || target.IsBanned)
        {
            target.OnlineRestricted = false;
            target.OnlineRestrictedAt = null;
            target.OnlineRestrictedReason = null;
        }
        else
        {
            target.OnlineRestricted = true;
            target.OnlineRestrictedAt = b.CreatedAt;
            target.OnlineRestrictedReason = Trim(b.Reason, 160);
        }

        var c = list.Where(p => p.Level == "C" && (p.ExpiresAt == null || p.ExpiresAt > now)).OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        if (c is null)
        {
            target.IsMuted = false;
            target.MutedUntil = null;
            target.MuteReason = null;
        }
        else
        {
            target.IsMuted = true;
            target.MutedUntil = c.ExpiresAt;
            target.MuteReason = Trim(c.Reason, 120);
        }
    }

    // ---------- IP 封禁 ----------

    public static async Task<IpBan?> FindActiveIpBanAsync(AppDbContext db, string? ip, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(ip) || GeoIp.IsInternal(ip)) return null;
        var key = ip.Trim();
        var list = await db.IpBans.Where(b => b.Ip == key && b.LiftedAt == null).ToListAsync();
        return list.Where(b => b.IsPermanent || (b.ExpiresAt is not null && b.ExpiresAt > now)).OrderByDescending(b => b.CreatedAt).FirstOrDefault();
    }

    public static string DescribeIpBan(IpBan ban, DateTimeOffset now)
    {
        var until = ban.IsPermanent || ban.ExpiresAt is null
            ? "永久"
            : "至 " + ChinaTime.Format(ban.ExpiresAt.Value, "yyyy-MM-dd HH:mm") + "（UTC+8，剩余 " + AccountState.FormatRemaining(ban.ExpiresAt, now) + "）";
        var reason = string.IsNullOrWhiteSpace(ban.Reason) ? "违反 MChub 社区规则" : ban.Reason;
        return $"你当前的 IP 已被限制访问 MChub 在线服务（{until}）：{reason}。如有异议请通过站内邮箱联系 MD3 官方。";
    }

    /// <summary>Ban-IP 条件一：同 IP 登录过的账号累计 2 个 A 类或 3 个 B 类处罚 → 永久封禁该 IP。</summary>
    public static async Task<bool> CheckIpBanAsync(AppDbContext db, string ip, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(ip) || GeoIp.IsInternal(ip)) return false;
        var key = ip.Trim();
        var userIds = await db.Users.Where(u => u.LastIp == key || u.RegisterIp == key).Select(u => u.Id).ToListAsync();
        if (userIds.Count == 0) return false;
        var puns = await db.Punishments.Where(p => userIds.Contains(p.UserId) && p.RevokedAt == null && (p.Level == "A" || p.Level == "B")).Select(p => new { p.Level, p.Source }).ToListAsync();
        var aCount = puns.Count(p => p.Level == "A");
        var bCount = puns.Count(p => p.Level == "B");
        if (aCount < 2 && bCount < 3) return false;

        var exists = (await db.IpBans.Where(b => b.Ip == key && b.LiftedAt == null).ToListAsync())
            .Any(b => b.IsPermanent || (b.ExpiresAt is not null && b.ExpiresAt > now));
        if (exists) return true;

        db.IpBans.Add(new IpBan
        {
            Ip = key,
            Reason = $"该 IP 登录过的账号累计处罚达到条件（A 类 {aCount} 次、B 类 {bCount} 次），自动封禁该 IP。",
            Source = "auto-punish",
            IsPermanent = true,
            CreatedAt = now,
            CreatedByName = "系统",
        });
        AuditSystem(db, "ip.auto-ban", "ip", key, key, $"同 IP 关联账号累计 A 类 {aCount} 次、B 类 {bCount} 次，自动永久封禁。");
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>境外 IP 三振：第 1 次警告；第 2 次停用在线功能；第 3 次 A 类封号并封 IP。每 IP 12 小时内最多计 1 次。</summary>
    public static async Task<OverseasOutcome> HandleOverseasAsync(AppDbContext db, User user, string? ip, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(ip) || !GeoIp.IsOverseas(ip)) return new OverseasOutcome(0, null);
        var key = ip.Trim();
        var strike = await db.OverseasStrikes.FirstOrDefaultAsync(s => s.Ip == key);
        if (strike is null)
        {
            strike = new OverseasStrike { Ip = key, Strikes = 0, FirstAt = now };
            db.OverseasStrikes.Add(strike);
        }

        var counted = strike.LastCountedAt is null || now - strike.LastCountedAt.Value >= TimeSpan.FromHours(12);
        strike.LastAt = now;
        strike.LastUserId = user.Id;
        if (counted)
        {
            strike.Strikes += 1;
            strike.LastCountedAt = now;
        }
        await db.SaveChangesAsync();

        var n = strike.Strikes;
        if (!counted)
        {
            return new OverseasOutcome(n, null);
        }

        var region = GeoIp.Search(key);
        var regionText = string.IsNullOrWhiteSpace(region) ? "境外" : region.Split('|')[0];

        if (n == 1)
        {
            db.AppNotifications.Add(new AppNotification
            {
                UserId = user.Id,
                Type = "warning",
                Title = "境外 IP 访问警告",
                Body = $"检测到你的登录 IP（{key}，归属：{regionText}）位于境外或使用了代理/加速器。依据《MD3 MChub 社区规则》，第 1 次发现将予以警告；第 2 次发现将停用在线功能（加好友除外）；第 3 次发现将按 A 类违规封号并封禁该 IP。请使用中国大陆网络环境访问 MChub。",
                CreatedAt = now,
            });
            AuditSystem(db, "overseas.warn", "ip", key, user.Username, $"境外 IP 首次发现（{regionText}），已警告用户 {user.Username}。");
            await db.SaveChangesAsync();
            return new OverseasOutcome(1, "境外 IP 访问警告");
        }

        if (n == 2)
        {
            var alreadyB = await db.Punishments.AnyAsync(p => p.UserId == user.Id && p.Level == "B" && p.Source == "overseas" && p.RevokedAt == null);
            if (!alreadyB && !user.IsBanned)
            {
                await ApplyAsync(db, user, "B", $"境外 IP 访问（第二次发现，IP {key}，归属 {regionText}）", null, null, null, "overseas", null, "系统", now);
                AuditSystem(db, "overseas.restrict", "user", user.Id.ToString(), user.Username, $"境外 IP 第二次发现（{key}），停用在线功能。");
                await db.SaveChangesAsync();
            }
            return new OverseasOutcome(2, "停用在线功能");
        }

        // n >= 3：A 类封号 + 封 IP
        if (!user.IsBanned)
        {
            await ApplyAsync(db, user, "A", $"境外 IP 访问（第三次发现，IP {key}，归属 {regionText}）", null, null, null, "overseas", null, "系统", now);
        }
        var banExists = (await db.IpBans.Where(b => b.Ip == key && b.LiftedAt == null).ToListAsync()).Any(b => b.IsPermanent || (b.ExpiresAt is not null && b.ExpiresAt > now));
        if (!banExists)
        {
            db.IpBans.Add(new IpBan
            {
                Ip = key,
                Reason = $"境外 IP 访问达到三次（{regionText}），自动封禁该 IP。",
                Source = "overseas",
                IsPermanent = true,
                CreatedAt = now,
                CreatedByName = "系统",
            });
            AuditSystem(db, "ip.overseas-ban", "ip", key, key, $"境外 IP 第三次发现（{regionText}），封号并封禁 IP。");
        }
        await db.SaveChangesAsync();
        return new OverseasOutcome(3, "A 类封号并封禁 IP");
    }

    // ---------- 系统审计（自动动作） ----------

    public static void AuditSystem(AppDbContext db, string action, string targetType, string targetId, string targetName, string reason, string? detail = null)
    {
        db.AdminAuditLogs.Add(new AdminAuditLog
        {
            AdminId = Guid.Empty,
            AdminName = "系统",
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            TargetName = Trim(targetName, 64),
            Reason = Trim(reason, 200),
            Detail = detail,
            CreatedAt = DateTimeOffset.UtcNow,
        });
    }
}

/// <summary>短时请求限流：同一 IP 60 秒内超过阈值 → 该 IP 临时封禁 15 分钟（用于 Ban-IP 条件二）。</summary>
public static class IpRateLimiter
{
        // v9.0：放宽到 600 次/分钟（10 次/秒）。200 太紧：经验/成就循环上报（如 300 次启动成就）会误伤正常用户，
        // 仍能拦住短时高频刷接口（超过后临时封 IP 15 分钟）。
        public const int LimitPerMinute = 600;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);
    private static readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> Hits = new();

    /// <summary>记录一次请求；返回 true 表示已超过阈值。</summary>
    public static bool Hit(string ip, DateTimeOffset now)
    {
        var q = Hits.GetOrAdd(ip, _ => new Queue<DateTimeOffset>());
        lock (q)
        {
            while (q.Count > 0 && now - q.Peek() > Window) q.Dequeue();
            q.Enqueue(now);
            return q.Count > LimitPerMinute;
        }
    }

    /// <summary>限流触发后调用：若该 IP 没有被永久封禁，则写入 15 分钟临时封禁。</summary>
    public static async Task<bool> ApplyTempBanAsync(AppDbContext db, string ip, DateTimeOffset now)
    {
        var list = await db.IpBans.Where(b => b.Ip == ip && b.LiftedAt == null).ToListAsync();
        if (list.Any(b => b.IsPermanent || (b.ExpiresAt is not null && b.ExpiresAt > now))) return false;
        db.IpBans.Add(new IpBan
        {
            Ip = ip,
            Reason = "短时请求次数过多，临时限制访问 15 分钟。",
            Source = "rate",
            IsPermanent = false,
            ExpiresAt = now.AddMinutes(15),
            CreatedAt = now,
            CreatedByName = "系统",
        });
        Compliance.AuditSystem(db, "ip.rate-ban", "ip", ip, ip, "同一 IP 60 秒内请求次数超过阈值，临时封禁 15 分钟。");
        await db.SaveChangesAsync();
        return true;
    }

    public static void Reset(string ip)
    {
        Hits.TryRemove(ip, out _);
    }
}
