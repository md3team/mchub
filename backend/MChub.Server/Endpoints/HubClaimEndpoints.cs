using MChub.Server.Data;
using MChub.Server.Services;
using Microsoft.EntityFrameworkCore;

namespace MChub.Server.Endpoints;

public sealed record HubClaimRequest(string? IssueUrl, string? Note);
public sealed record HubReviewRequest(string? Action, string? Note);

/// <summary>v9.3（A04）「Hub 协助者」：用户提交 MChub GitHub issue 链接 → 管理员审核 → 授予成就。</summary>
public static class HubClaimEndpoints
{
    public static void MapHubClaimEndpoints(this WebApplication app)
    {
        // 当前用户最近一次申请状态
        app.MapGet("/api/growth/hub-claim", async (HttpContext context, AppDbContext db) =>
        {
            if (context.GetUserId() is not { } me)
            {
                return Results.Unauthorized();
            }

            var rows = await db.HubClaims.AsNoTracking().Where(c => c.UserId == me).ToListAsync();
            var claim = rows.OrderByDescending(c => c.CreatedAt).FirstOrDefault();
            return Results.Ok(new
            {
                claim = claim is null
                    ? null
                    : new { claim.Id, claim.IssueUrl, claim.Note, claim.Status, claim.CreatedAt, claim.ReviewedAt, claim.ReviewNote },
            });
        });

        // 提交 / 重新提交申请（被驳回后可再次提交）
        app.MapPost("/api/growth/hub-claim", async (HubClaimRequest request, HttpContext context, AppDbContext db) =>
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

            var url = (request.IssueUrl ?? string.Empty).Trim();
            if (url.Length < 12 || url.Length > 300 || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || (uri.Scheme != "https" && uri.Scheme != "http")
                || !uri.Host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase)
                || !uri.AbsolutePath.Contains("/issues/", StringComparison.Ordinal))
            {
                return Results.BadRequest(new { error = "请填写正确的 GitHub issue 链接（https://github.com/md3team/mchub/issues/…）。" });
            }

            var note = (request.Note ?? string.Empty).Trim();
            if (note.Length > 200)
            {
                note = note[..200];
            }

            var mine = await db.HubClaims.Where(c => c.UserId == me).ToListAsync();
            var existing = mine.OrderByDescending(c => c.CreatedAt).FirstOrDefault();
            if (existing is not null && existing.Status == "approved")
            {
                return Results.Conflict(new { error = "你已经获得了「Hub 协助者」成就。" });
            }

            if (existing is not null && existing.Status == "pending")
            {
                return Results.Conflict(new { error = "你已有一条申请正在审核中，请等待管理员处理。" });
            }

            var claim = new HubClaim
            {
                UserId = me,
                IssueUrl = url,
                Note = note,
                Status = "pending",
                CreatedAt = DateTimeOffset.UtcNow,
            };
            db.HubClaims.Add(claim);
            await db.SaveChangesAsync();
            return Results.Ok(new
            {
                ok = true,
                claim = new { claim.Id, claim.IssueUrl, claim.Note, claim.Status, claim.CreatedAt },
            });
        });

        // 管理站：申请列表
        app.MapGet("/api/admin/hub-claims", async (HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var rows = (await db.HubClaims.AsNoTracking().ToListAsync()).OrderByDescending(c => c.CreatedAt).ToList();
            var userIds = rows.Select(c => c.UserId).Distinct().ToList();
            var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
            var adminIds = rows.Where(c => c.ReviewedByAdminId is not null).Select(c => c.ReviewedByAdminId!.Value).Distinct().ToList();
            var admins = await db.Users.AsNoTracking().Where(u => adminIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);

            return Results.Ok(new
            {
                items = rows.Select(c =>
                {
                    users.TryGetValue(c.UserId, out var u);
                    var reviewer = c.ReviewedByAdminId is { } rid && admins.TryGetValue(rid, out var a) ? a.Username : null;
                    return new
                    {
                        c.Id,
                        c.UserId,
                        Username = u?.Username ?? string.Empty,
                        Nickname = u?.Nickname ?? string.Empty,
                        Uid = u?.Uid ?? 0,
                        c.IssueUrl,
                        c.Note,
                        c.Status,
                        c.CreatedAt,
                        c.ReviewedAt,
                        c.ReviewNote,
                        ReviewerName = reviewer,
                    };
                }).ToList(),
            });
        });

        // 管理站：审核（approve → 授予成就；reject → 通知用户可重新提交）
        app.MapPost("/api/admin/hub-claims/{id:guid}/review", async (Guid id, HubReviewRequest request, HttpContext context, AppDbContext db) =>
        {
            var (admin, error) = await AdminGuard.RequireAsync(context, db);
            if (error is not null)
            {
                return error;
            }

            var claim = await db.HubClaims.FirstOrDefaultAsync(c => c.Id == id);
            if (claim is null)
            {
                return Results.NotFound(new { error = "申请不存在。" });
            }

            if (claim.Status != "pending")
            {
                return Results.Conflict(new { error = "该申请已处理。" });
            }

            var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
            if (action != "approve" && action != "reject")
            {
                return Results.BadRequest(new { error = "action 只能为 approve 或 reject。" });
            }

            var note = (request.Note ?? string.Empty).Trim();
            if (note.Length > 200)
            {
                note = note[..200];
            }

            var now = DateTimeOffset.UtcNow;
            claim.ReviewedAt = now;
            claim.ReviewedByAdminId = admin!.Id;
            claim.ReviewNote = note;

            if (action == "approve")
            {
                claim.Status = "approved";
                AdminAudit.Add(db, admin, "hub-claim.approve", "hub_claim", claim.Id.ToString(), claim.IssueUrl,
                    string.IsNullOrEmpty(note) ? "通过 Hub 协助者申请" : note, null);
                var target = await db.Users.FirstOrDefaultAsync(u => u.Id == claim.UserId);
                if (target is not null)
                {
                    await GrowthService.GrantManualAsync(db, target, "hub_helper", now);
                }
            }
            else
            {
                claim.Status = "rejected";
                AdminAudit.Add(db, admin, "hub-claim.reject", "hub_claim", claim.Id.ToString(), claim.IssueUrl,
                    string.IsNullOrEmpty(note) ? "驳回 Hub 协助者申请" : note, null);
                db.AppNotifications.Add(new AppNotification
                {
                    UserId = claim.UserId,
                    Type = "achievement",
                    Title = "「Hub 协助者」申请未通过",
                    Body = string.IsNullOrEmpty(note)
                        ? "你的「Hub 协助者」申请未通过审核，请确认提交的是 MChub GitHub 上已被标记完成的 issue 链接后再试。"
                        : $"你的「Hub 协助者」申请未通过审核：{note}",
                    RelatedId = "hub_helper",
                    CreatedAt = now,
                });
            }

            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, status = claim.Status });
        });
    }
}
