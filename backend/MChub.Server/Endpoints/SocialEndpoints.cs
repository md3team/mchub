using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

public static class SocialEndpoints
{
    public static void MapSocialEndpoints(this WebApplication app)
    {
        app.MapGet("/api/friends", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var links = await db.FriendRequests
                .Where(f => f.Status == "accepted" && (f.FromUserId == me || f.ToUserId == me))
                .ToListAsync();
            var ids = links.Select(f => f.FromUserId == me ? f.ToUserId : f.FromUserId).Distinct().ToList();
            var users = await db.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
            var settings = await db.FriendSettings
                .Where(s => s.UserId == me && ids.Contains(s.FriendUserId))
                .ToDictionaryAsync(s => s.FriendUserId);
            var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
            var now = DateTimeOffset.UtcNow;
            return Results.Ok(users
                .Select(u =>
                {
                    settings.TryGetValue(u.Id, out var setting);
                    return new FriendDto(
                        u.Id,
                        u.Username,
                        u.Level,
                        u.LastSeenAt > cutoff,
                        setting?.Remark ?? string.Empty,
                        setting?.Tag ?? "normal",
                        u.Uid,
                        Display(u),
                        OnlineStatusOf(u, now),
                        u.LastSeenAt);
                })
                .ToList());
        });

        app.MapGet("/api/friends/requests", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var requests = (await db.FriendRequests
                    .Where(f => f.ToUserId == me && f.Status == "pending")
                    .ToListAsync())
                .OrderByDescending(f => f.CreatedAt)
                .ToList();
            var fromIds = requests.Select(r => r.FromUserId).ToList();
            var users = await db.Users.Where(u => fromIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
            return Results.Ok(requests
                .Select(r => new FriendRequestDto(
                    r.Id,
                    r.FromUserId,
                    users.TryGetValue(r.FromUserId, out var user) ? user.Username : "未知用户",
                    r.CreatedAt,
                    users.TryGetValue(r.FromUserId, out var u2) ? Display(u2) : "未知用户",
                    users.TryGetValue(r.FromUserId, out var u3) ? u3.Uid : 0,
                    users.TryGetValue(r.FromUserId, out var u4) ? (string.IsNullOrEmpty(u4.AvatarUrl) ? null : u4.AvatarUrl) : null))
                .ToList());
        });

        app.MapPost("/api/friends/requests", async (FriendRequestCreate request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var meUser = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (meUser is null)
            {
                return Results.Unauthorized();
            }

            var nowMute = DateTimeOffset.UtcNow;
            if (AccountState.IsMutedActive(meUser, nowMute))
            {
                var remain = AccountState.FormatRemaining(meUser.MutedUntil, nowMute);
                return Results.Json(new { error = $"你已被禁言（剩余 {remain}），暂时不能发送好友请求。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            // v8.0：支持按 UID（纯数字或 uid:123）、系统用户名或昵称查找
            var key = (request.Username ?? string.Empty).Trim();
            if (key.StartsWith("uid:", StringComparison.OrdinalIgnoreCase))
            {
                key = key[4..].Trim();
            }

            if (key.StartsWith('#'))
            {
                key = key[1..].Trim();
            }

            User? target;
            if (int.TryParse(key, out var uidKey))
            {
                target = await db.Users.FirstOrDefaultAsync(u => u.Uid == uidKey && u.DeletedAt == null && !u.IsSystem);
            }
            else
            {
                var lower = key.ToLowerInvariant();
                target = await db.Users.FirstOrDefaultAsync(u =>
                    u.DeletedAt == null && !u.IsSystem
                    && (u.Username.ToLower() == lower || (u.Nickname != null && u.Nickname.ToLower() == lower)));
            }

            if (target is null)
            {
                return Results.NotFound(new { error = "没有找到该用户。可输入 UID、用户名或昵称。" });
            }

            if (target.Id == me)
            {
                return Results.BadRequest(new { error = "不能添加自己为好友。" });
            }

            var exists = await db.FriendRequests.AnyAsync(f =>
                ((f.FromUserId == me && f.ToUserId == target.Id) || (f.FromUserId == target.Id && f.ToUserId == me))
                && (f.Status == "pending" || f.Status == "accepted"));
            if (exists)
            {
                return Results.Conflict(new { error = "好友请求已存在或已是好友。" });
            }

            var friendRequest = new FriendRequest { FromUserId = me, ToUserId = target.Id };
            db.FriendRequests.Add(friendRequest);
            await db.SaveChangesAsync();
            // v9.0：收到好友申请 → 评估对方「大明星」成就
            await GrowthService.EvaluateAsync(db, target, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            return Results.Created($"/api/friends/requests/{friendRequest.Id}", new { friendRequest.Id });
        });

        app.MapPost("/api/friends/requests/{id:guid}/accept", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var request = await db.FriendRequests.FirstOrDefaultAsync(f => f.Id == id && f.ToUserId == me);
            if (request is null)
            {
                return Results.NotFound(new { error = "好友请求不存在。" });
            }

            if (request.Status != "pending")
            {
                return Results.BadRequest(new { error = "该请求已被处理。" });
            }

            request.Status = "accepted";
            var nowAccept = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            var pair = await db.Users.Where(u => u.Id == request.FromUserId || u.Id == request.ToUserId).ToListAsync();
            foreach (var pairUser in pair)
            {
                await GrowthService.EvaluateAsync(db, pairUser, nowAccept);
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "accepted" });
        });

        app.MapDelete("/api/friends/{userId:guid}", async (Guid userId, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var links = await db.FriendRequests
                .Where(f => f.Status == "accepted"
                    && ((f.FromUserId == me && f.ToUserId == userId) || (f.FromUserId == userId && f.ToUserId == me)))
                .ToListAsync();
            if (links.Count == 0)
            {
                return Results.NotFound(new { error = "好友关系不存在。" });
            }

            db.FriendRequests.RemoveRange(links);
            var settings = await db.FriendSettings
                .Where(s => (s.UserId == me && s.FriendUserId == userId) || (s.UserId == userId && s.FriendUserId == me))
                .ToListAsync();
            db.FriendSettings.RemoveRange(settings);
            await db.SaveChangesAsync();
            return Results.Ok(new { status = "removed" });
        });

        // PUT /api/friends/{friendId}/tag：设置好友备注与标签（tag: normal|mute|special，remark ≤20 字）
        app.MapPut("/api/friends/{friendId:guid}/tag", async (
            Guid friendId,
            FriendTagUpdate request,
            HttpContext context,
            AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            if (friendId == me)
            {
                return Results.BadRequest(new { message = "不能给自己设置好友标签。" });
            }

            if (!await AreFriendsAsync(db, me, friendId))
            {
                return Results.NotFound(new { message = "好友关系不存在。" });
            }

            var tag = request.Tag?.Trim().ToLowerInvariant();
            if (tag is not null and not ("normal" or "mute" or "special"))
            {
                return Results.BadRequest(new { message = "标签只能是 normal、mute 或 special。" });
            }

            string? remark = null;
            if (request.Remark is not null)
            {
                remark = request.Remark.Trim();
                if (new System.Globalization.StringInfo(remark).LengthInTextElements > 20)
                {
                    return Results.BadRequest(new { message = "备注最多 20 个字。" });
                }
            }

            var setting = await db.FriendSettings
                .FirstOrDefaultAsync(s => s.UserId == me && s.FriendUserId == friendId);
            if (setting is null)
            {
                setting = new FriendSetting { UserId = me, FriendUserId = friendId, Remark = string.Empty, Tag = "normal" };
                db.FriendSettings.Add(setting);
            }

            if (tag is not null)
            {
                setting.Tag = tag;
            }

            if (remark is not null)
            {
                setting.Remark = remark;
            }

            await db.SaveChangesAsync();

            var friend = await db.Users.FirstOrDefaultAsync(u => u.Id == friendId);
            var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
            var nowTs = DateTimeOffset.UtcNow;
            return Results.Ok(new FriendDto(
                friendId,
                friend?.Username ?? string.Empty,
                friend?.Level ?? 0,
                friend?.LastSeenAt > cutoff,
                setting.Remark,
                setting.Tag,
                friend?.Uid ?? 0,
                friend is null ? string.Empty : Display(friend),
                friend is null ? "" : OnlineStatusOf(friend, nowTs),
                friend?.LastSeenAt));
        });

        // POST /api/friends/bulk-delete：批量删除双向 accepted 好友关系（含 FriendSetting）
        app.MapPost("/api/friends/bulk-delete", async (
            BulkDeleteRequest request,
            HttpContext context,
            AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var targets = (request.UserIds ?? new List<Guid>())
                .Where(id => id != Guid.Empty && id != me)
                .Distinct()
                .ToList();
            if (targets.Count == 0)
            {
                return Results.Ok(new { removed = 0 });
            }

            var links = await db.FriendRequests
                .Where(f => f.Status == "accepted"
                    && ((f.FromUserId == me && targets.Contains(f.ToUserId))
                        || (f.ToUserId == me && targets.Contains(f.FromUserId))))
                .ToListAsync();
            var removedIds = links
                .Select(f => f.FromUserId == me ? f.ToUserId : f.FromUserId)
                .Distinct()
                .ToList();

            db.FriendRequests.RemoveRange(links);
            var settings = await db.FriendSettings
                .Where(s => (s.UserId == me && targets.Contains(s.FriendUserId))
                    || (targets.Contains(s.UserId) && s.FriendUserId == me))
                .ToListAsync();
            db.FriendSettings.RemoveRange(settings);
            await db.SaveChangesAsync();

            return Results.Ok(new { removed = removedIds.Count });
        });

        app.MapGet("/api/messages/{otherUserId:guid}", async (
            Guid otherUserId,
            int? limit,
            DateTimeOffset? before,
            HttpContext context,
            AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            if (!await AreFriendsAsync(db, me, otherUserId))
            {
                return Results.Json(new { error = "对方不是你的好友。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            var take = Math.Clamp(limit ?? 50, 1, 200);
            var query = db.ChatMessages.Where(m =>
                (m.FromUserId == me && m.ToUserId == otherUserId)
                || (m.FromUserId == otherUserId && m.ToUserId == me));

            var messages = (await query.ToListAsync())
                .Where(m => before is null || m.SentAt < before)
                .OrderByDescending(m => m.SentAt)
                .Take(take)
                .ToList();
            messages.Reverse();

            await db.ChatMessages
                .Where(m => m.FromUserId == otherUserId && m.ToUserId == me && m.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, DateTimeOffset.UtcNow));

            return Results.Ok(messages
                .Select(m => new MessageDto(m.Id, m.FromUserId, m.Text, m.SentAt, m.ReadAt))
                .ToList());
        });

        app.MapPost("/api/messages/{otherUserId:guid}", async (
            Guid otherUserId,
            MessageCreate request,
            HttpContext context,
            AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var sender = await db.Users.FirstOrDefaultAsync(u => u.Id == me);
            if (sender is null)
            {
                return Results.Unauthorized();
            }

            var nowMute = DateTimeOffset.UtcNow;
            if (AccountState.IsMutedActive(sender, nowMute))
            {
                var remain = AccountState.FormatRemaining(sender.MutedUntil, nowMute);
                return Results.Json(new { error = $"你已被禁言（剩余 {remain}），暂时不能发送消息。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (sender.OnlineRestricted)
            {
                return Results.Json(new { error = "你的在线功能已被停用（添加好友不受影响），暂时不能发送消息。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (otherUserId == me)
            {
                return Results.BadRequest(new { error = "不能给自己发消息。" });
            }

            if (!await AreFriendsAsync(db, me, otherUserId))
            {
                return Results.Json(new { error = "对方不是你的好友。" }, statusCode: StatusCodes.Status403Forbidden);
            }

            var text = (request.Text ?? string.Empty).Trim();
            if (text.Length is < 1 or > 2000)
            {
                return Results.BadRequest(new { error = "消息长度需在 1-2000 字符之间。" });
            }

            var message = new ChatMessage { FromUserId = me, ToUserId = otherUserId, Text = text };
            db.ChatMessages.Add(message);
            var now = DateTimeOffset.UtcNow;
            var users = await db.Users.Where(u => u.Id == me || u.Id == otherUserId).ToListAsync();
            foreach (var user in users)
            {
                user.LastSeenAt = now;
            }

            await db.SaveChangesAsync();
            // v9.0：当日与好友互发满 10 条消息 → +10 经验；并评估「社交达人」等成就
            await GrowthService.ChatAsync(db, me, now);
            await GrowthService.EvaluateAsync(db, sender, now);
            await db.SaveChangesAsync();
            return Results.Created(
                $"/api/messages/{otherUserId}",
                new MessageDto(message.Id, message.FromUserId, message.Text, message.SentAt, message.ReadAt));
        });

        app.MapPost("/api/reports", async (ReportCreate request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var category = (request.Category ?? string.Empty).Trim();
            var description = (request.Description ?? string.Empty).Trim();
            if (category.Length is < 2 or > 32 || description.Length is < 5 or > 1000)
            {
                return Results.BadRequest(new { error = "举报类别需 2-32 字符，描述需 5-1000 字符。" });
            }

            var report = new Report
            {
                ReporterId = me,
                TargetUserId = request.TargetUserId,
                Category = category,
                Description = description,
            };
            db.Reports.Add(report);
            await db.SaveChangesAsync();
            return Results.Created("/api/reports", new { report.Id, status = report.Status });
        });
    }

    private static async Task<bool> AreFriendsAsync(AppDbContext db, Guid a, Guid b)
        => await db.FriendRequests.AnyAsync(f => f.Status == "accepted"
            && ((f.FromUserId == a && f.ToUserId == b) || (f.FromUserId == b && f.ToUserId == a)));

    internal static string Display(User u) => string.IsNullOrEmpty(u.Nickname) ? u.Username : u.Nickname;

    /// <summary>v8.0：在线状态六态（在线 / 离线 / 单人游戏 / 多人游戏 / 局域网 / 小游戏）。</summary>
    internal static string OnlineStatusOf(User u, DateTimeOffset now)
    {
        var status = (u.OnlineStatus ?? string.Empty).Trim().ToLowerInvariant();
        if (status is "single" or "multi" or "lan" or "minigame")
        {
            // 30 分钟内有心跳才算“正在游戏中”
            if (u.LastSeenAt is { } seen && now - seen <= TimeSpan.FromMinutes(30))
            {
                return status;
            }
        }

        return u.LastSeenAt is { } last && now - last <= TimeSpan.FromMinutes(5) ? "online" : "offline";
    }
}
