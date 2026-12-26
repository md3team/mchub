using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>隐藏分：本人可见的分数、上限、扣减、下一次处罚范围与规则说明。</summary>
public static class HiddenScoreEndpoints
{
    private const int BaseCap = 150;
    private const int RecoveryPerDay = 1;

    // 分数区间 → 处罚等级（150~100→E、100~75→D、75~50→C、50~20→B、20~0→A）
    private static readonly (int Min, int Max, string Level)[] Levels =
    {
        (100, 150, "E"), (75, 100, "D"), (50, 75, "C"), (20, 50, "B"), (0, 20, "A"),
    };

    // 处罚等级 → 处罚对应分数（E 1~50、D 10~50、C 20~50、B 50~100、A 100~150）
    private static readonly (string Level, int Min, int Max)[] Penalties =
    {
        ("E", 1, 50), ("D", 10, 50), ("C", 20, 50), ("B", 50, 100), ("A", 100, 150),
    };

    private static readonly string[] Notes =
    {
        "隐藏分只有本人可见，不会在好友列表或聊天中展示。",
        "初始隐藏分为 150 分，每日自动恢复 1 分，直到当前上限。",
        "上限 = 150 分减去同一 IP 注册账号数的扣减：超过 3 个扣 20、超过 5 个扣 30、超过 10 个扣 50，取命中的最高一档；没有 IP 记录的旧账号不扣。",
        "分数区间对应处罚等级：150~100→E、100~75→D、75~50→C、50~20→B、20~0→A。",
        "处罚对应分数：E 1~50、D 10~50、C 20~50、B 50~100、A 100~150；nextPenalty 为当前等级下一次违规对应的处罚范围。",
        "管理员可以在管理站中直接加/减分或设定目标分数，每次调整都会记录原因与时间；普通用户只能查看自己的分数与规则。",
    };

    public static void MapHiddenScoreEndpoints(this WebApplication app)
    {
        app.MapGet("/api/hidden-score", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var today = ChinaTime.Today;
            var ipCount = 0;
            if (!string.IsNullOrEmpty(user.RegisterIp))
            {
                ipCount = await db.Users.CountAsync(u => u.RegisterIp == user.RegisterIp);
            }

            var deductions = new List<object>();
            var deduction = 0;
            if (ipCount > 10)
            {
                deduction = 50;
                deductions.Add(new { reason = $"同一 IP 注册账号数超过 10 个（当前 {ipCount} 个）", amount = 50 });
            }
            else if (ipCount > 5)
            {
                deduction = 30;
                deductions.Add(new { reason = $"同一 IP 注册账号数超过 5 个（当前 {ipCount} 个）", amount = 30 });
            }
            else if (ipCount > 3)
            {
                deduction = 20;
                deductions.Add(new { reason = $"同一 IP 注册账号数超过 3 个（当前 {ipCount} 个）", amount = 20 });
            }

            var cap = Math.Max(BaseCap - deduction, 0);

            var record = await db.HiddenScores.FirstOrDefaultAsync(h => h.UserId == me);
            if (record is null)
            {
                record = new HiddenScore
                {
                    UserId = me,
                    Score = Math.Min(BaseCap, cap),
                    LastRecoveryDate = today,
                };
                db.HiddenScores.Add(record);
            }
            else if (record.LastRecoveryDate is null)
            {
                record.LastRecoveryDate = today;
            }
            else if (record.LastRecoveryDate.Value < today)
            {
                var days = today.DayNumber - record.LastRecoveryDate.Value.DayNumber;
                record.Score += days * RecoveryPerDay;
                record.LastRecoveryDate = today;
            }

            if (record.Score > cap)
            {
                record.Score = cap;
            }

            await db.SaveChangesAsync();

            var (level, min, max) = NextPenalty(record.Score);
            return Results.Ok(new
            {
                score = record.Score,
                cap,
                baseCap = BaseCap,
                recoveryPerDay = RecoveryPerDay,
                nextPenalty = new { level, min, max },
                deductions,
                rules = new
                {
                    levels = Levels.Select(l => new { min = l.Min, max = l.Max, penalty = l.Level }).ToList(),
                    penalties = Penalties.Select(p => new { level = p.Level, min = p.Min, max = p.Max }).ToList(),
                    notes = Notes,
                },
            });
        });
    }

    private static (string Level, int Min, int Max) NextPenalty(int score)
    {
        var level = score >= 100 ? "E" : score >= 75 ? "D" : score >= 50 ? "C" : score >= 20 ? "B" : "A";
        var penalty = Penalties.First(p => p.Level == level);
        return (penalty.Level, penalty.Min, penalty.Max);
    }
}
