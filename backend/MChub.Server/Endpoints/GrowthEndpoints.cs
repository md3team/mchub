using MChub.Server.Data;
using MChub.Server.Services;
using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Endpoints;

public sealed record GrowthEventRequest(string? Key, int? Count);
public sealed record GrowthWorldRequest(int? Minutes);

/// <summary>v9.0 成长与玩法：等级/经验查询、成就事件、游戏启动与世界时长上报。</summary>
public static class GrowthEndpoints
{
    public static void MapGrowthEndpoints(this WebApplication app)
    {
        app.MapGet("/api/growth", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null || AccountState.IsDeleted(user) || AccountState.IsBannedActive(user, DateTimeOffset.UtcNow))
            {
                return Results.Unauthorized();
            }

            var snapshot = await GrowthService.SnapshotAsync(db, user, DateTimeOffset.UtcNow);
            return Results.Ok(snapshot);
        });

        app.MapPost("/api/growth/event", async (GrowthEventRequest request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var key = (request.Key ?? string.Empty).Trim().ToLowerInvariant();
            if (!GrowthService.EventKeys.Contains(key))
            {
                return Results.BadRequest(new { error = "未知的成就事件类型。" });
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var now = DateTimeOffset.UtcNow;
            var count = await GrowthService.RecordEventAsync(db, user, key, Math.Clamp(request.Count ?? 1, 1, 100), now);
            // 先落库再评估：否则同一请求里 EvaluateAsync 读不到刚累计的事件次数（100 连点要等下一次事件才解锁）
            await db.SaveChangesAsync();
            var unlocked = await GrowthService.EvaluateAsync(db, user, now);
            await db.SaveChangesAsync();
            return Results.Ok(new
            {
                ok = true,
                key,
                count,
                unlocked = unlocked.Select(a => new { a.Key, a.Name, a.Description, a.Small, a.Hidden }).ToList(),
            });
        });

        app.MapPost("/api/growth/launch", async (HttpContext context, AppDbContext db) =>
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

            var now = DateTimeOffset.UtcNow;
            user.GameLaunches = Math.Clamp(user.GameLaunches + 1, 0, 1_000_000);
            var unlocked = await GrowthService.EvaluateAsync(db, user, now);
            await db.SaveChangesAsync();
            return Results.Ok(new
            {
                ok = true,
                launches = user.GameLaunches,
                unlocked = unlocked.Select(a => new { a.Key, a.Name, a.Description, a.Small, a.Hidden }).ToList(),
            });
        });

        app.MapPost("/api/growth/world", async (GrowthWorldRequest request, HttpContext context, AppDbContext db) =>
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

            var now = DateTimeOffset.UtcNow;
            var (minutes, granted) = await GrowthService.WorldAsync(db, user, request.Minutes ?? 1, now);
            var unlocked = await GrowthService.EvaluateAsync(db, user, now);
            await db.SaveChangesAsync();
            return Results.Ok(new
            {
                ok = true,
                worldMinutes = minutes,
                granted,
                unlocked = unlocked.Select(a => new { a.Key, a.Name, a.Description, a.Small, a.Hidden }).ToList(),
            });
        });
    }
}
