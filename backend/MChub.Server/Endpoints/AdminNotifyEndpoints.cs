using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>
/// v7.2 管理员管理站：Support 兑换码生成 / 作废，系统公告，以及客户端的站内通知接口。
/// </summary>
public static class AdminNotifyEndpoints
{
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static void MapAdminNotifyEndpoints(this WebApplication app)
    {
        MapSupportCodes(app);
        MapAnnouncements(app);
        MapNotifications(app);
    }

    // ---------------------------------------------------------------- Support 兑换码

    private static void MapSupportCodes(WebApplication app)
    {
        // GET /api/admin/support-codes?status=all|unused|used|revoked|expired&page=&pageSize=
        app.MapGet("/api/admin/support-codes", async (string? status, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username);
            IEnumerable<SupportCode> rows = (await db.SupportCodes.AsNoTracking().ToListAsync()).OrderByDescending(c => c.CreatedAt).ToList();
            var st = (status ?? "all").Trim().ToLowerInvariant();
            if (st is "unused" or "used" or "revoked" or "expired")
            {
                rows = rows.Where(c => StateOf(c, now) == st);
            }

            var list = rows.ToList();
            var total = list.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = list.Skip((pg - 1) * ps).Take(ps).Select(c => ToDto(c, names, now)).ToList();
            return Results.Ok(new AdminSupportCodeListResponse(total, pg, ps, items));
        });

        // POST /api/admin/support-codes —— 批量生成兑换码
        app.MapPost("/api/admin/support-codes", async (AdminSupportCodeGenerateRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var count = request.Count ?? 1;
            if (count < 1 || count > 50)
            {
                return Results.BadRequest(new { message = "一次最多生成 50 个兑换码。" });
            }

            if (request.SupportDays is { } days && (days < 1 || days > 3650))
            {
                return Results.BadRequest(new { message = "Support 时长需在 1~3650 天之间（不填为永久）。" });
            }

            if (request.ExpiresInDays is { } exp && (exp < 1 || exp > 3650))
            {
                return Results.BadRequest(new { message = "兑换截止有效期需在 1~3650 天之间（不填为永久有效）。" });
            }

            var note = (request.Note ?? string.Empty).Trim();
            if (note.Length > 100)
            {
                note = note[..100];
            }

            var now = DateTimeOffset.UtcNow;
            var expiresAt = request.ExpiresInDays is { } d ? now.AddDays(d) : (DateTimeOffset?)null;
            var created = new List<SupportCode>();
            var existing = await db.SupportCodes.AsNoTracking().Select(c => c.Code).ToHashSetAsync(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < count; i++)
            {
                string code;
                do
                {
                    code = "MCHUB-" + Block(4) + "-" + Block(4) + "-" + Block(4);
                }
                while (existing.Contains(code));

                existing.Add(code);
                var row = new SupportCode
                {
                    Code = code,
                    Note = note.Length == 0 ? null : note,
                    SupportDays = request.SupportDays,
                    ExpiresAt = expiresAt,
                    CreatedByAdminId = admin!.Id,
                    CreatedAt = now,
                };
                created.Add(row);
                db.SupportCodes.Add(row);
            }

            AdminAudit.Add(db, admin!, "support-code.generate", "support-code", "-", $"兑换码 ×{count}",
                note.Length == 0 ? "生成兑换码" : note,
                $"Support：{(request.SupportDays is null ? "永久" : request.SupportDays + " 天")}；兑换截止：{(request.ExpiresInDays is null ? "永久有效" : request.ExpiresInDays + " 天")}");
            await db.SaveChangesAsync();
            var names = new Dictionary<Guid, string> { [admin!.Id] = admin.Username };
            return Results.Ok(new AdminSupportCodeGenerateResponse(created.Select(c => ToDto(c, names, now)).ToList()));
        });

        // POST /api/admin/support-codes/{id}/revoke —— 作废
        app.MapPost("/api/admin/support-codes/{id:guid}/revoke", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length == 0)
            {
                return Results.BadRequest(new { message = "请填写作废原因。" });
            }

            var code = await db.SupportCodes.FirstOrDefaultAsync(c => c.Id == id);
            if (code is null)
            {
                return Results.NotFound(new { message = "兑换码不存在。" });
            }

            if (code.RevokedAt is not null)
            {
                return Results.BadRequest(new { message = "该兑换码已经作废。" });
            }

            code.RevokedAt = DateTimeOffset.UtcNow;
            AdminAudit.Add(db, admin!, "support-code.revoke", "support-code", code.Id.ToString(), code.Code, reason.Length > 200 ? reason[..200] : reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------------------------------------------------------- 系统公告

    private static void MapAnnouncements(WebApplication app)
    {
        // GET /api/admin/announcements —— 管理站列表
        app.MapGet("/api/admin/announcements", async (HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var items = (await db.Announcements.AsNoTracking().ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new AdminAnnouncementDto(a.Id, a.Title, a.Body, a.CreatedByName, a.CreatedAt))
                .ToList();
            return Results.Ok(new AdminAnnouncementListResponse(items));
        });

        // POST /api/admin/announcements —— 发布系统公告（广播：所有客户端「邮箱」页可见）
        app.MapPost("/api/admin/announcements", async (AdminAnnouncementCreateRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var title = (request.Title ?? string.Empty).Trim();
            var body = (request.Body ?? string.Empty).Trim();
            if (title.Length is < 1 or > 80)
            {
                return Results.BadRequest(new { message = "公告标题需在 1~80 字之间。" });
            }

            if (body.Length is < 1 or > 2000)
            {
                return Results.BadRequest(new { message = "公告正文需在 1~2000 字之间。" });
            }

            var now = DateTimeOffset.UtcNow;
            var row = new Announcement
            {
                Title = title,
                Body = body,
                CreatedByAdminId = admin!.Id,
                CreatedByName = admin.Username,
                CreatedAt = now,
            };
            db.Announcements.Add(row);
            AdminAudit.Add(db, admin, "announcement.create", "announcement", row.Id.ToString(), title, "发布系统公告");
            await db.SaveChangesAsync();
            return Results.Ok(new AdminAnnouncementDto(row.Id, row.Title, row.Body, row.CreatedByName, row.CreatedAt));
        });

        // DELETE /api/admin/announcements/{id}
        app.MapDelete("/api/admin/announcements/{id:guid}", async (Guid id, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var row = await db.Announcements.FirstOrDefaultAsync(a => a.Id == id);
            if (row is null)
            {
                return Results.NotFound(new { message = "公告不存在。" });
            }

            db.Announcements.Remove(row);
            AdminAudit.Add(db, admin!, "announcement.delete", "announcement", row.Id.ToString(), row.Title, "删除系统公告");
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------------------------------------------------------- 客户端通知

    private static void MapNotifications(WebApplication app)
    {
        // GET /api/notifications —— 我的站内通知（最新 100 条 + 未读数）
        app.MapGet("/api/notifications", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == me);
            if (user is null || AccountState.IsDeleted(user))
            {
                return Results.Unauthorized();
            }

            var rows = (await db.AppNotifications.AsNoTracking()
                    .Where(n => n.UserId == me)
                    .ToListAsync())
                .OrderByDescending(n => n.CreatedAt)
                .Take(100)
                .ToList();
            var unread = await db.AppNotifications.CountAsync(n => n.UserId == me && n.ReadAt == null);
            var items = rows.Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.RelatedId, n.CreatedAt, n.ReadAt)).ToList();
            return Results.Ok(new NotificationListResponse(items, unread));
        });

        // POST /api/notifications/read —— 标记已读（Ids 为空表示全部）
        app.MapPost("/api/notifications/read", async (NotificationReadRequest request, HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var now = DateTimeOffset.UtcNow;
            var query = db.AppNotifications.Where(n => n.UserId == me && n.ReadAt == null);
            if (request.Ids is { Count: > 0 } ids)
            {
                query = query.Where(n => ids.Contains(n.Id));
            }

            var rows = await query.ToListAsync();
            foreach (var row in rows)
            {
                row.ReadAt = now;
            }

            await db.SaveChangesAsync();
            var unread = await db.AppNotifications.CountAsync(n => n.UserId == me && n.ReadAt == null);
            return Results.Ok(new { ok = true, unread });
        });

        // GET /api/announcements —— 系统公告（所有客户端「邮箱」页可见）
        app.MapGet("/api/announcements", async (AppDbContext db) =>
        {
            var items = (await db.Announcements.AsNoTracking().ToListAsync())
                .OrderByDescending(a => a.CreatedAt)
                .Take(50)
                .Select(a => new AdminAnnouncementDto(a.Id, a.Title, a.Body, a.CreatedByName, a.CreatedAt))
                .ToList();
            return Results.Ok(new AdminAnnouncementListResponse(items));
        });
    }

    private static string StateOf(SupportCode c, DateTimeOffset now)
    {
        if (c.RevokedAt is not null)
        {
            return "revoked";
        }

        if (c.UsedAt is not null)
        {
            return "used";
        }

        if (c.ExpiresAt is { } exp && exp <= now)
        {
            return "expired";
        }

        return "unused";
    }

    private static AdminSupportCodeDto ToDto(SupportCode c, Dictionary<Guid, string> names, DateTimeOffset now)
        => new(
            c.Id, c.Code, c.Note, c.SupportDays, c.ExpiresAt,
            c.UsedByUserId,
            c.UsedByUserId is { } uid ? names.GetValueOrDefault(uid) : null,
            c.UsedAt, c.RevokedAt,
            names.GetValueOrDefault(c.CreatedByAdminId, "管理员"),
            c.CreatedAt,
            StateOf(c, now));

    private static string Block(int length)
    {
        var bytes = RandomNumberGenerator.GetBytes(length);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = CodeAlphabet[bytes[i] % CodeAlphabet.Length];
        }

        return new string(chars);
    }
}
