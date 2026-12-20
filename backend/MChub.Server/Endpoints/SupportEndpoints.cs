using Microsoft.EntityFrameworkCore;
using MChub.Server.Data;
using MChub.Server.Services;

namespace MChub.Server.Endpoints;

/// <summary>Support 兑换：POST /api/support/redeem。</summary>
public static class SupportEndpoints
{
    public static void MapSupportEndpoints(this WebApplication app)
    {
        var support = SupportConfig.Read(app.Configuration);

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

            var code = (request.Code ?? string.Empty).Trim();
            if (code.Length == 0)
            {
                return Results.BadRequest(new { message = "请输入兑换码。" });
            }

            if (!support.Codes.Contains(code, StringComparer.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = "兑换码无效。" });
            }

            if (!user.IsSupport)
            {
                user.IsSupport = true;
                await db.SaveChangesAsync();
            }

            return Results.Ok(new { isSupport = true });
        });
    }
}
