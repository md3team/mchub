using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>标语：随机获取（按节日自动选择）与用户投稿（带服务端限流）。</summary>
public static class TermEndpoints
{
    private const int MaxTextElements = 20;
    private const int DailyLimit = 15;
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(96);
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    public static void MapTermEndpoints(this WebApplication app)
    {
        // GET /api/terms/random?category=auto|daily|festival|all
        // 契约外可选 date=YYYY-MM-DD：按指定日期取节日（便于校验农历与测试）。
        app.MapGet("/api/terms/random", async (string? category, string? date, string? includeReligion, AppDbContext db) =>
        {
            var mode = string.IsNullOrWhiteSpace(category) ? "auto" : category.Trim().ToLowerInvariant();
            if (mode is not ("auto" or "daily" or "festival" or "all"))
            {
                return Results.BadRequest(new { message = "category 参数无效，可选 auto、daily、festival、all。" });
            }

            DateOnly day;
            if (!string.IsNullOrWhiteSpace(date))
            {
                var parsed = LunarCalendar.ParseDate(date);
                if (parsed is null)
                {
                    return Results.BadRequest(new { message = "date 参数格式应为 yyyy-MM-dd。" });
                }

                day = parsed.Value;
            }
            else
            {
                day = ChinaTime.Today;
            }

            var festival = LunarCalendar.GetPrimaryFestival(day.Year, day.Month, day.Day);
            var terms = await db.Terms.Where(t => t.Active).ToListAsync();
            var withReligion = includeReligion is not null
                && (includeReligion.Equals("true", StringComparison.OrdinalIgnoreCase) || includeReligion == "1");
            if (!withReligion)
            {
                // v7.0：默认不显示宗教类标语（由客户端“显示宗教/民俗类标语”开关决定是否带 includeReligion=true）
                terms = terms.Where(t => !string.Equals(t.Tag, "religion", StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var dailyTerms = terms.Where(t => t.Category == "daily").ToList();
            var festivalTerms = terms.Where(t => t.Category == "festival").ToList();
            var todayFestivalTerms = festival is null
                ? new List<Term>()
                : festivalTerms.Where(t => string.Equals(t.FestivalName, festival, StringComparison.Ordinal)).ToList();

            List<Term> pool;
            switch (mode)
            {
                case "daily":
                    pool = dailyTerms;
                    break;
                case "festival":
                    // 今天是节日且有该节日的标语就用它；否则回退到节日标语库随机取一条。
                    pool = todayFestivalTerms.Count > 0 ? todayFestivalTerms : festivalTerms;
                    break;
                case "all":
                    pool = terms;
                    break;
                default: // auto
                    pool = todayFestivalTerms.Count > 0 ? todayFestivalTerms : dailyTerms;
                    break;
            }

            if (pool.Count == 0)
            {
                return Results.NotFound(new { message = "暂无可用标语。" });
            }

            var picked = WeightedPick(pool);
            return Results.Ok(new TermDto(
                picked.Id,
                picked.Text,
                picked.Category,
                picked.Category == "festival" ? picked.FestivalName : null,
                picked.Tag,
                picked.Weight,
                picked.Active));
        });

        // POST /api/terms/submissions（需登录）
        app.MapPost("/api/terms/submissions", async (TermSubmissionRequest request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var raw = request.Text ?? string.Empty;
            if (raw.Length > 2000)
            {
                return Results.BadRequest(new { message = "标语长度需在 1~20 字之间（纯空白无效）。" });
            }

            // 去空白：连续空白（含换行、全角空格）合并为一个空格，再去除首尾空白。
            var text = WhitespaceRegex.Replace(raw, " ").Trim();
            var count = new StringInfo(text).LengthInTextElements;
            if (count < 1 || count > MaxTextElements)
            {
                return Results.BadRequest(new { message = "标语长度需在 1~20 字之间（纯空白无效）。" });
            }

            var now = DateTimeOffset.UtcNow;
            // 注意：SQLite 不支持对 DateTimeOffset 做 ORDER BY（EF 会抛 NotSupportedException），
            // 所以先按用户取出再在内存里排序截断。单个用户的投稿量很小（有冷却与每日上限）。
            var recent = (await db.TermSubmissions
                    .Where(s => s.UserId == me)
                    .ToListAsync())
                .OrderByDescending(s => s.CreatedAt)
                .Take(40)
                .ToList();

            // 1) 96 分钟冷却：每次投稿后 96 分钟内不再允许。
            if (recent.Count > 0)
            {
                var elapsed = now - recent[0].CreatedAt;
                if (elapsed < Cooldown)
                {
                    var remaining = Cooldown - elapsed;
                    var seconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
                    return Results.Json(new
                    {
                        message = $"投稿冷却中：每 96 分钟可投稿一次，请在约 {Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} 分钟后再试。",
                        retryAfterSeconds = seconds,
                    }, statusCode: StatusCodes.Status429TooManyRequests);
                }
            }

            // 2) 每天最多 15 次（UTC+8 日界）。
            var today = ChinaTime.Today;
            var todayCount = recent.Count(s => ChinaTime.ToDate(s.CreatedAt) == today);
            if (todayCount >= DailyLimit)
            {
                var retryAfter = Math.Max(1, (int)Math.Ceiling((ChinaTime.StartOfNextDayUtc(today) - now).TotalSeconds));
                return Results.Json(new
                {
                    message = $"今日投稿次数已达上限（{DailyLimit} 次），请明天再来。",
                    retryAfterSeconds = retryAfter,
                }, statusCode: StatusCodes.Status429TooManyRequests);
            }

            // 3) 1 秒内最多 3 次。
            if (recent.Count(s => (now - s.CreatedAt).TotalSeconds < 1.0) >= 3)
            {
                return Results.Json(new
                {
                    message = "投稿过于频繁，请稍后再试。",
                    retryAfterSeconds = 1,
                }, statusCode: StatusCodes.Status429TooManyRequests);
            }

            var submission = new TermSubmission
            {
                UserId = me,
                Text = text,
                Status = "pending",
                Category = "daily",
            };
            db.TermSubmissions.Add(submission);
            await db.SaveChangesAsync();

            return Results.Created(
                $"/api/terms/submissions/{submission.Id}",
                new { id = submission.Id, status = submission.Status });
        });
    }

    private static Term WeightedPick(List<Term> pool)
    {
        var total = pool.Sum(t => Math.Max(t.Weight, 0));
        if (total <= 0)
        {
            return pool[Random.Shared.Next(pool.Count)];
        }

        var roll = Random.Shared.Next(total);
        foreach (var term in pool)
        {
            roll -= Math.Max(term.Weight, 0);
            if (roll < 0)
            {
                return term;
            }
        }

        return pool[^1];
    }
}
