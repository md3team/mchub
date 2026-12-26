using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>v7.2 管理员管理站：隐藏分查看 / 加减分 / 设定分数 + 调整记录。</summary>
public static class AdminScoreEndpoints
{
    private const int BaseCap = 150;
    private const int RecoveryPerDay = 1;

    public static void MapAdminScoreEndpoints(this WebApplication app)
    {
        // GET /api/admin/scores?q=&page=&pageSize= —— 所有用户的隐藏分（从低到高）
        app.MapGet("/api/admin/scores", async (string? q, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var today = ChinaTime.Today;
            var users = await db.Users.AsNoTracking().ToListAsync();
            var scores = await db.HiddenScores.AsNoTracking().ToDictionaryAsync(h => h.UserId);
            var ipCounts = users.Where(u => !string.IsNullOrEmpty(u.RegisterIp))
                .GroupBy(u => u.RegisterIp!)
                .ToDictionary(g => g.Key, g => g.Count());
            var deltaSums = await db.HiddenScoreAdjustments.AsNoTracking()
                .GroupBy(a => a.UserId)
                .Select(g => new { g.Key, Sum = g.Sum(x => x.Delta) })
                .ToDictionaryAsync(x => x.Key, x => x.Sum);

            var keyword = (q ?? string.Empty).Trim();
            var rows = new List<AdminScoreItemDto>();
            foreach (var u in users)
            {
                if (keyword.Length > 0
                    && !u.Username.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    && !u.Email.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var (score, cap) = EffectiveScore(u, scores.GetValueOrDefault(u.Id), ipCounts, today, now);
                rows.Add(new AdminScoreItemDto(
                    u.Id, u.Username, u.Email, u.Level, AccountState.IsSupportActive(u, now),
                    score, cap, deltaSums.GetValueOrDefault(u.Id),
                    AccountState.IsBannedActive(u, now), AccountState.IsMutedActive(u, now), AccountState.IsDeleted(u)));
            }

            var ordered = rows.OrderBy(r => r.Score).ThenBy(r => r.Username).ToList();
            var total = ordered.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            return Results.Ok(new AdminScoreListResponse(total, pg, ps, ordered.Skip((pg - 1) * ps).Take(ps).ToList()));
        });

        // GET /api/admin/scores/{userId} —— 个人隐藏分与扣分明细、调整记录
        app.MapGet("/api/admin/scores/{userId:guid}", async (Guid userId, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var today = ChinaTime.Today;
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            var record = await db.HiddenScores.AsNoTracking().FirstOrDefaultAsync(h => h.UserId == userId);
            var ipCount = string.IsNullOrEmpty(user.RegisterIp) ? 0 : await db.Users.CountAsync(u => u.RegisterIp == user.RegisterIp);
            var deductions = BuildDeductions(ipCount, out var deduction);
            var cap = Math.Max(BaseCap - deduction, 0);
            var (score, _) = EffectiveScore(user, record, new Dictionary<string, int> { [user.RegisterIp ?? ""] = ipCount }, today, now);
            var deltaTotal = await db.HiddenScoreAdjustments.AsNoTracking().Where(a => a.UserId == userId).SumAsync(a => (int?)a.Delta) ?? 0;
            var adjustments = (await db.HiddenScoreAdjustments.AsNoTracking()
                    .Where(a => a.UserId == userId)
                    .ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new AdminScoreAdjustmentDto(a.Id, a.AdminName, a.Mode, a.OldScore, a.NewScore, a.Delta, a.Reason, a.CreatedAt))
                .ToList();
            var item = new AdminScoreItemDto(user.Id, user.Username, user.Email, user.Level, AccountState.IsSupportActive(user, now),
                score, cap, deltaTotal, AccountState.IsBannedActive(user, now), AccountState.IsMutedActive(user, now), AccountState.IsDeleted(user));
            return Results.Ok(new AdminScoreDetailResponse(item, BaseCap, RecoveryPerDay, record?.LastRecoveryDate?.ToString("yyyy-MM-dd"), deductions, adjustments));
        });

        // POST /api/admin/scores/{userId}/adjust —— 加分 / 减分（mode=delta）或直接设定分数（mode=set）
        app.MapPost("/api/admin/scores/{userId:guid}/adjust", async (Guid userId, AdminScoreAdjustRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length == 0)
            {
                return Results.BadRequest(new { message = "请填写调整原因。" });
            }

            if (reason.Length > 200)
            {
                reason = reason[..200];
            }

            var mode = (request.Mode ?? string.Empty).Trim().ToLowerInvariant();
            if (mode is not ("delta" or "set"))
            {
                return Results.BadRequest(new { message = "调整方式只能是 delta（加/减分）或 set（设定分数）。" });
            }

            if (request.Value is null)
            {
                return Results.BadRequest(new { message = "请填写调整数值。" });
            }

            var value = request.Value.Value;
            if (mode == "delta" && (value == 0 || value < -1000 || value > 1000))
            {
                return Results.BadRequest(new { message = "加/减分范围需在 -1000~1000 之间且不能为 0。" });
            }

            if (mode == "set" && (value < 0 || value > BaseCap))
            {
                return Results.BadRequest(new { message = $"设定分数需在 0~{BaseCap} 之间。" });
            }

            var now = DateTimeOffset.UtcNow;
            var today = ChinaTime.Today;
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null)
            {
                return Results.NotFound(new { message = "用户不存在。" });
            }

            var record = await db.HiddenScores.FirstOrDefaultAsync(h => h.UserId == userId);
            var ipCount = string.IsNullOrEmpty(user.RegisterIp) ? 0 : await db.Users.CountAsync(u => u.RegisterIp == user.RegisterIp);
            var cap = Math.Max(BaseCap - Math.Min(50, ipCount > 10 ? 50 : ipCount > 5 ? 30 : ipCount > 3 ? 20 : 0), 0);
            var current = EffectiveScoreOf(user, record, ipCount, today);

            if (record is null)
            {
                record = new HiddenScore { UserId = userId, Score = current, LastRecoveryDate = today };
                db.HiddenScores.Add(record);
            }
            else
            {
                record.Score = current;
                record.LastRecoveryDate = today;
            }

            var newScore = mode == "delta" ? Math.Clamp(current + value, 0, BaseCap) : value;
            var delta = newScore - current;
            var oldScore = current;
            record.Score = newScore;

            var adjustment = new HiddenScoreAdjustment
            {
                UserId = userId,
                AdminId = admin!.Id,
                AdminName = admin.Username,
                Mode = mode,
                OldScore = oldScore,
                NewScore = newScore,
                Delta = delta,
                Reason = reason,
                CreatedAt = now,
            };
            db.HiddenScoreAdjustments.Add(adjustment);
            AdminAudit.Add(db, admin, "score.adjust", "user", user.Id.ToString(), user.Username, reason,
                mode == "delta" ? $"{(value >= 0 ? "+" : "")}{value}（{oldScore}→{newScore}）" : $"设定为 {newScore}（原 {oldScore}）");
            await db.SaveChangesAsync();
            return Results.Ok(new
            {
                ok = true,
                score = newScore,
                cap,
                adjustment = new AdminScoreAdjustmentDto(adjustment.Id, adjustment.AdminName, adjustment.Mode, adjustment.OldScore, adjustment.NewScore, adjustment.Delta, adjustment.Reason, adjustment.CreatedAt),
            });
        });
    }

    private static (int Score, int Cap) EffectiveScore(User user, HiddenScore? record, Dictionary<string, int> ipCounts, DateOnly today, DateTimeOffset now)
    {
        var ipCount = string.IsNullOrEmpty(user.RegisterIp) ? 0 : ipCounts.GetValueOrDefault(user.RegisterIp);
        var deduction = ipCount > 10 ? 50 : ipCount > 5 ? 30 : ipCount > 3 ? 20 : 0;
        var cap = Math.Max(BaseCap - deduction, 0);
        var score = record?.Score ?? Math.Min(BaseCap, cap);
        if (record?.LastRecoveryDate is { } lr && lr < today)
        {
            score += (today.DayNumber - lr.DayNumber) * RecoveryPerDay;
        }

        return (Math.Clamp(score, 0, cap), cap);
    }

    private static int EffectiveScoreOf(User user, HiddenScore? record, int ipCount, DateOnly today)
    {
        var deduction = ipCount > 10 ? 50 : ipCount > 5 ? 30 : ipCount > 3 ? 20 : 0;
        var cap = Math.Max(BaseCap - deduction, 0);
        var score = record?.Score ?? Math.Min(BaseCap, cap);
        if (record?.LastRecoveryDate is { } lr && lr < today)
        {
            score += (today.DayNumber - lr.DayNumber) * RecoveryPerDay;
        }

        return Math.Clamp(score, 0, cap);
    }

    private static List<object> BuildDeductions(int ipCount, out int deduction)
    {
        var list = new List<object>();
        deduction = 0;
        if (ipCount > 10)
        {
            deduction = 50;
            list.Add(new { reason = $"同一 IP 注册账号数超过 10 个（当前 {ipCount} 个）", amount = 50 });
        }
        else if (ipCount > 5)
        {
            deduction = 30;
            list.Add(new { reason = $"同一 IP 注册账号数超过 5 个（当前 {ipCount} 个）", amount = 30 });
        }
        else if (ipCount > 3)
        {
            deduction = 20;
            list.Add(new { reason = $"同一 IP 注册账号数超过 3 个（当前 {ipCount} 个）", amount = 20 });
        }

        return list;
    }
}
