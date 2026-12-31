using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>
/// v9.2 邀请码注册：管理员生成 / 查看 / 作废注册邀请码。
/// 邀请码一次性使用，用户注册成功即失效。
/// </summary>
public static class AdminInviteEndpoints
{
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static void MapAdminInviteEndpoints(this WebApplication app)
    {
        // GET /api/admin/invite-codes?status=all|unused|used|revoked|expired&page=&pageSize=&q=
        app.MapGet("/api/admin/invite-codes", async (string? status, string? q, int? page, int? pageSize, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var now = DateTimeOffset.UtcNow;
            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username);
            IEnumerable<InviteCode> rows = (await db.InviteCodes.AsNoTracking().ToListAsync())
                .OrderByDescending(c => c.CreatedAt).ToList();
            var st = (status ?? "all").Trim().ToLowerInvariant();
            if (st is "unused" or "used" or "revoked" or "expired")
            {
                rows = rows.Where(c => StateOf(c, now) == st);
            }

            var kw = (q ?? string.Empty).Trim();
            if (kw.Length > 0)
            {
                rows = rows.Where(c => c.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) || c.Note.Contains(kw, StringComparison.OrdinalIgnoreCase));
            }

            var list = rows.ToList();
            var total = list.Count;
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var pg = Math.Max(1, page ?? 1);
            var items = list.Skip((pg - 1) * ps).Take(ps).Select(c => ToDto(c, names, now)).ToList();
            return Results.Ok(new AdminInviteCodeListResponse(total, pg, ps, items));
        });

        // POST /api/admin/invite-codes —— 批量生成邀请码
        app.MapPost("/api/admin/invite-codes", async (AdminInviteCodeGenerateRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var count = request.Count ?? 1;
            if (count < 1 || count > 50)
            {
                return Results.BadRequest(new { message = "一次最多生成 50 个邀请码。" });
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
            var expiresAt = request.ExpiresInDays is { } days ? now.AddDays(days) : (DateTimeOffset?)null;
            var existing = (await db.InviteCodes.AsNoTracking().Select(c => c.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var created = new List<InviteCode>();
            for (var i = 0; i < count; i++)
            {
                while (true)
                {
                    var code = $"MCHUB-INV-{Block(4)}-{Block(4)}";
                    if (!existing.Add(code))
                    {
                        continue;
                    }

                    var row = new InviteCode
                    {
                        Code = code,
                        Note = note,
                        ExpiresAt = expiresAt,
                        CreatedByAdminId = admin!.Id,
                        CreatedAt = now,
                    };
                    db.InviteCodes.Add(row);
                    created.Add(row);
                    break;
                }
            }

            AdminAudit.Add(db, admin!, "invite.generate", "invite-code", "-", $"邀请码 ×{count}",
                note.Length == 0 ? "生成邀请码" : note,
                $"兑换截止：{(request.ExpiresInDays is null ? "永久有效" : request.ExpiresInDays + " 天")}");
            await db.SaveChangesAsync();
            var names = new Dictionary<Guid, string> { [admin!.Id] = admin.Username };
            return Results.Ok(new AdminInviteCodeGenerateResponse(created.Select(c => ToDto(c, names, now)).ToList()));
        });

        // POST /api/admin/invite-codes/{id:guid}/revoke —— 作废
        app.MapPost("/api/admin/invite-codes/{id:guid}/revoke", async (Guid id, AdminActionReasonRequest request, HttpContext context, AppDbContext db) =>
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

            var row = await db.InviteCodes.FirstOrDefaultAsync(c => c.Id == id);
            if (row is null)
            {
                return Results.NotFound(new { message = "邀请码不存在。" });
            }

            if (row.RevokedAt is not null)
            {
                return Results.BadRequest(new { message = "该邀请码已经作废。" });
            }

            if (row.UsedAt is not null)
            {
                return Results.BadRequest(new { message = "该邀请码已被使用，无法作废。" });
            }

            row.RevokedAt = DateTimeOffset.UtcNow;
            AdminAudit.Add(db, admin!, "invite.revoke", "invite-code", row.Id.ToString(), row.Code, reason.Length > 200 ? reason[..200] : reason);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    private static string StateOf(InviteCode c, DateTimeOffset now)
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

    private static AdminInviteCodeDto ToDto(InviteCode c, Dictionary<Guid, string> names, DateTimeOffset now)
    {
        string? usedByName = null;
        if (c.UsedByUserId is { } uid)
        {
            usedByName = names.GetValueOrDefault(uid);
        }

        var createdByName = "管理员";
        if (c.CreatedByAdminId is { } cid && names.TryGetValue(cid, out var adminName))
        {
            createdByName = adminName;
        }

        return new AdminInviteCodeDto(
            c.Id, c.Code, c.Note,
            StateOf(c, now),
            c.ExpiresAt, c.UsedAt,
            c.UsedByUserId, usedByName,
            c.RevokedAt,
            c.CreatedAt,
            createdByName);
    }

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
