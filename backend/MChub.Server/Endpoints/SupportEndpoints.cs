using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>
/// v7.2 Support 兑换：POST /api/support/redeem。
/// 只认管理站在「Support 兑换码」里生成的新兑换码（一次性、可设兑换截止有效期与 Support 时长）；旧固定码已作废。
/// </summary>
public static class SupportEndpoints
{
    public static void MapSupportEndpoints(this WebApplication app)
    {
        app.MapPost("/api/support/redeem", async (SupportRedeemRequest request, HttpContext context, AppDbContext db) =>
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

            var codeText = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
            if (codeText.Length == 0)
            {
                return Results.BadRequest(new { message = "请输入兑换码。" });
            }

            var now = DateTimeOffset.UtcNow;
            var row = await db.SupportCodes.FirstOrDefaultAsync(c => c.Code == codeText);
            if (row is null)
            {
                return Results.BadRequest(new { message = "兑换码无效。" });
            }

            if (row.RevokedAt is not null)
            {
                return Results.BadRequest(new { message = "该兑换码已作废。" });
            }

            if (row.UsedAt is not null)
            {
                return Results.BadRequest(new { message = "该兑换码已被使用。" });
            }

            if (row.ExpiresAt is { } exp && exp <= now)
            {
                return Results.BadRequest(new { message = "该兑换码已过期。" });
            }

            SupportLifecycle.Normalize(user, now);
            row.UsedByUserId = user.Id;
            row.UsedAt = now;
            user.SupportExpiresAt = SupportLifecycle.ComputeExpiry(user, row.SupportDays, now);
            user.IsSupport = true;
            // v9.0：成为 Support 一次性 +200 经验，并解锁「Support 专属，我喜欢」成就
            await GrowthService.SupportAsync(db, user, now);
            await GrowthService.EvaluateAsync(db, user, now);
            await db.SaveChangesAsync();
            return Results.Ok(new { isSupport = true, supportExpiresAt = user.SupportExpiresAt });
        });
    }
}
